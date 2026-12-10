using System;
using System.Collections.Generic;
using System.Linq;
using KingdomThreeIslands.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using ItemType = ItemOfPower.ItemType;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// Opt-in behaviour probe for the sandbox buildings. Selection and CanPay gates are covered
/// by BuildingInteractionSelfTest; this probe performs one deterministic native completion
/// per player/building and then checks the type-specific effect (hermit, catapult, shield,
/// upgrade, item, ruler, shop stock, ...). It never relies on the asynchronous coin flight,
/// because the animated path is not reliable when the harness fills wallets numerically.
/// </summary>
internal static class SandboxPaySelfTest
{
    private const float FirstRunDelaySeconds = 35f;
    private const float BeginSettleSeconds = 0.15f;
    private const float SettleSeconds = 1.2f;
    private const float TestTimeoutSeconds = 18f;

    private static readonly HashSet<string> LoggedSkips = new();
    private static readonly Queue<TestTarget> Queue = new();
    private static int _sceneHandle = int.MinValue;
    private static float _nextRunAt;
    private static bool _running;
    private static bool _autoRunStarted;
    private static TestTarget? _current;
    private static Player? _player;
    private static Vector3 _restorePosition;
    private static Snapshot? _snapshot;
    private static int _price;
    private static int _paid;
    private static int _coinsBefore;
    private static int _gemsBefore;
    private static float _testStartedAt;
    private static float _stageAt;
    private static Stage _stage;
    private static string _skipReason = string.Empty;
    private static int _passCount;
    private static int _failCount;
    private static int _skipCount;
    private static GameObject? _upgradeResult;
    private static PayableUpgrade? _upgradeSource;
    private static GameObject? _upgradeSourceObject;
    private static bool _upgradeEventFired;
    private static string _upgradeResultName = string.Empty;
    private static int _upgradeResultLevel = -1;
    private static readonly System.Action<GameObject> UpgradeHandler = CaptureUpgrade;

    private enum Stage { Idle, Ready, AfterFirst, AfterSecond }

    private readonly record struct TestTarget(Payable Payable, Player Player, string Label, string NativeType, int Order);

    private sealed class Snapshot
    {
        internal int Coins;
        internal int Gems;
        internal bool CanPay;
        internal string Hermit = string.Empty;
        internal string StatueStatus = string.Empty;
        internal int StatueCoinPrice;
        internal int ShopItems;
        internal string WorkshopCatapult = "none";
        internal string CatapultQueues = string.Empty;
        internal int BarrelCount;
        internal HashSet<int> BarrelIds = new();
        internal string ShieldStatus = string.Empty;
        internal int ParentLevel;
        internal string NextPrefab = "none";
        internal string SourceName = string.Empty;
        internal MonarchType RulerModel;
        internal int RulerIndex;
        internal ItemType EquippedItem;
        internal ItemType SelectedItem;
        internal int ChestGems;
        internal int GemPickupCount;
        internal HashSet<int> GemPickupIds = new();
    }

    internal static bool IsRunning => _running;

    internal static void Tick()
    {
        if (!RuntimeServices.IsInGameplay || !ClassicBlockInjector.IsSandboxIsland(0))
        {
            Reset(int.MinValue);
            return;
        }

        var scene = SceneManager.GetActiveScene().handle;
        if (scene != _sceneHandle)
        {
            Reset(scene);
            _nextRunAt = Time.realtimeSinceStartup + FirstRunDelaySeconds;
        }

        if (Input.GetKeyDown(KeyCode.F9))
            Start("manual");
        else if (!_running && !_autoRunStarted && RuntimeServices.Config?.SandboxPaySelfTest.Value == true &&
                 Time.realtimeSinceStartup >= _nextRunAt)
        {
            _autoRunStarted = true;
            Start("automatic");
        }

        if (!_running || Time.realtimeSinceStartup < _stageAt) return;
        Step();
    }

    private static void Start(string trigger)
    {
        if (_running || _sceneHandle == int.MinValue) return;
        Queue.Clear();
        LoggedSkips.Clear();
        _passCount = 0;
        _failCount = 0;
        _skipCount = 0;

        var playerOne = AbilityPatches.FindPlayerOne();
        if (!InteropAccessor.IsAlive(playerOne) || !playerOne!.gameObject.activeInHierarchy)
        {
            RuntimeServices.Log?.LogInfo("[PaySelfTest] waiting for player one");
            return;
        }

        var playerTwo = AbilityPatches.FindPlayerTwo();
        var targets = new List<TestTarget>();
        CollectTargets(playerOne!, 0, "P1", targets);
        if (InteropAccessor.IsAlive(playerTwo) && playerTwo!.gameObject.activeInHierarchy)
            CollectTargets(playerTwo!, 1000, "P2", targets);

        targets = AssignExclusiveGroups(targets);
        targets.Sort((left, right) => left.Order.CompareTo(right.Order));
        foreach (var target in targets) Queue.Enqueue(target);
        _running = true;
        _current = null;
        _stage = Stage.Idle;
        _stageAt = 0f;
        RuntimeServices.Log?.LogInfo($"[PaySelfTest] start trigger={trigger} targets={Queue.Count}");
        if (Queue.Count == 0)
        {
            _running = false;
            RuntimeServices.Log?.LogInfo("[PaySelfTest] summary pass=0 fail=0 skip=0 verdict=SKIP");
        }

        void CollectTargets(Player player, int orderOffset, string playerLabel, List<TestTarget> output)
        {
            GiveCurrency(player, CurrencyType.Coins, 400);
            GiveCurrency(player, CurrencyType.Gems, 200);
            var seen = new HashSet<string>();
            foreach (var payable in UnityEngine.Object.FindObjectsOfType<Payable>(true))
            {
                if (!InteropAccessor.IsAlive(payable) || !payable.gameObject.activeInHierarchy) continue;
                var type = InteropAccessor.GetNativeTypeName(payable);
                if (!IsBehaviourType(type)) continue;
                if (type == nameof(PayableUpgrade) &&
                    (payable.TryCast<PayableUpgrade>() is not { } upgrade ||
                     !SandboxUpgradeLockPatch.HasUsableUpgrade(upgrade)))
                {
                    if (LoggedSkips.Add("no-upgrade:" + payable.gameObject.name))
                        RuntimeServices.Log?.LogInfo(
                            $"[PaySelfTest] skip type=PayableUpgrade name={payable.gameObject.name} reason=NoUpgrade");
                    continue;
                }

                if (!ShouldQueue(payable, type)) continue;
                var key = GroupKey(payable, type);
                if (string.IsNullOrEmpty(key) || !seen.Add(key)) continue;
                var labelKey = type == nameof(PayableUpgrade) ? UpgradeLabel(payable) : key;
                output.Add(new TestTarget(payable, player, $"{playerLabel}:{type}:{labelKey}", type,
                    orderOffset + Order(type, key)));
            }
        }
    }
    private static bool IsBehaviourType(string type) => type is
        nameof(Cabin) or nameof(Statue) or nameof(PayableShop) or nameof(PayableSidedShop) or
        nameof(Wharf) or nameof(PayableGemChest) or nameof(PayableGemGuard) or
        nameof(ChangeRulerShop) or nameof(ChangeItemOfPowerShop) or
        nameof(PayableWorkshopBarrel) or nameof(PayableWorkshop) or nameof(PayableShield) or
        nameof(PayableUpgrade);

    private static bool ShouldQueue(Payable payable, string type)
    {
        try
        {
            switch (type)
            {
                case nameof(Cabin):
                    var cabin = payable.TryCast<Cabin>();
                    var save = CampaignSaveData.current;
                    if (cabin is null || !InteropAccessor.IsAlive(save)) return false;
                    var position = save!.GetHermitStatus(cabin.hermitType).position;
                    return position is Hermit.HermitPosition.GemLocked or Hermit.HermitPosition.CoinLocked;
                case nameof(Statue):
                    var statue = payable.TryCast<Statue>();
                    return statue is not null && SafeText(() => statue!.deityStatus.ToString()) != "Activated";
                case nameof(PayableShield):
                    var shield = payable.TryCast<PayableShield>();
                    return shield is not null && SafeText(() => shield!._status.ToString()) is "Broken" or "Empty";
                case nameof(PayableShop):
                    var shop = payable.TryCast<PayableShop>();
                    return shop is not null && SafeInt(() => shop!.maxItems) > 0 &&
                        SafeInt(() => shop!.GetItemCount()) < SafeInt(() => shop!.maxItems);
                case nameof(ChangeItemOfPowerShop):
                    return true;
                case nameof(ChangeRulerShop):
                    var rulerShop = payable.TryCast<ChangeRulerShop>();
                    return rulerShop is not null && SafeInt(() => rulerShop!.allRulerModels.Count) > 1;
                default:
                    return true;
            }
        }
        catch (Exception exception)
        {
            if (LoggedSkips.Add("queue:" + payable.gameObject.name))
                RuntimeServices.Log?.LogWarning(
                    $"[PaySelfTest] skip name={payable.gameObject.name} reason=queue-error:{exception.GetType().Name}:{exception.Message}");
            return false;
        }
    }

    private static string GroupKey(Payable payable, string type)
    {
        try
        {
            switch (type)
            {
                case nameof(Cabin):
                    var cabin = payable.TryCast<Cabin>();
                    return cabin is null ? "Cabin" : "Cabin:" + cabin.hermitType;
                case nameof(Statue):
                    var statue = payable.TryCast<Statue>();
                    return "Statue:" + (statue is null ? "?" : statue.deity.ToString());
                case nameof(PayableShop):
                    var shop = payable.TryCast<PayableShop>();
                    var prefab = shop?.itemPrefab;
                    return "Shop:" + (InteropAccessor.IsAlive(prefab) ? prefab!.gameObject.name : payable.gameObject.name);
                case nameof(PayableSidedShop):
                    return "Sided:" + payable.gameObject.name;
                case nameof(PayableWorkshop):
                    var workshop = payable.TryCast<PayableWorkshop>();
                    return "Workshop:" + (workshop is null ? "?" : workshop.side.ToString());
                case nameof(PayableWorkshopBarrel):
                    var barrel = payable.TryCast<PayableWorkshopBarrel>();
                    return "Barrel:" + (barrel is null ? "?" : barrel.side.ToString());
                case nameof(PayableShield):
                    var shield = payable.TryCast<PayableShield>();
                    return "Shield:" + (shield is null ? "?" : shield.side.ToString());
                case nameof(PayableUpgrade):
                    var upgradeName = payable.gameObject.name;
                    var upgradeFamily = "Other";
                    if (upgradeName.StartsWith("Wall", StringComparison.Ordinal)) upgradeFamily = "Wall";
                    else if (upgradeName.StartsWith("Tower", StringComparison.Ordinal)) upgradeFamily = "Tower";
                    else if (upgradeName.StartsWith("Farmhouse", StringComparison.Ordinal)) upgradeFamily = "Farmhouse";
                    else if (upgradeName.StartsWith("Castle", StringComparison.Ordinal)) upgradeFamily = "Castle";
                    else if (upgradeName.StartsWith("Lighthouse", StringComparison.Ordinal)) upgradeFamily = "Lighthouse";
                    return upgradeFamily + ":" + payable.GetInstanceID();
                default:
                    return type;
            }
        }
        catch (Exception)
        {
            return type + ":" + payable.gameObject.name;
        }
    }

    private static int Order(string type, string key) => type switch
    {
        nameof(Cabin) => 0,
        nameof(PayableShop) => 1,
        nameof(PayableSidedShop) => 2,
        nameof(Wharf) => 3,
        nameof(Statue) => 4,
        nameof(PayableGemChest) => 5,
        nameof(PayableGemGuard) => 6,
        nameof(ChangeRulerShop) => 7,
        nameof(ChangeItemOfPowerShop) => 8,
        nameof(PayableWorkshopBarrel) => 9,
        nameof(PayableWorkshop) => 10,
        nameof(PayableShield) => 11,
        nameof(PayableUpgrade) => key switch
        {
            var value when value.StartsWith("Farmhouse", StringComparison.Ordinal) => 20,
            var value when value.StartsWith("Wall", StringComparison.Ordinal) => 21,
            var value when value.StartsWith("Tower", StringComparison.Ordinal) => 22,
            var value when value.StartsWith("Castle", StringComparison.Ordinal) => 23,
            var value when value.StartsWith("Lighthouse", StringComparison.Ordinal) => 24,
            _ => 25
        },
        _ => 30
    };

    /// <summary>
    /// Cabin, statue, shield, wharf and building upgrades are one-shot. Hermit and deity
    /// unlocks are global, and an upgrade destroys the building it was attached to, so the
    /// same instance must never be tested by both players. Assign each exclusive family to a
    /// single payer, alternating between P1 and P2 so both real payment paths stay covered.
    /// </summary>
    private static List<TestTarget> AssignExclusiveGroups(List<TestTarget> targets)
    {
        var exclusive = new List<TestTarget>();
        var result = new List<TestTarget>(targets.Count);
        foreach (var target in targets)
        {
            if (IsExclusive(target.NativeType)) exclusive.Add(target);
            else result.Add(target);
        }

        var familyIndex = 0;
        foreach (var family in exclusive.GroupBy(target => target.NativeType + "|" + GroupKey(target.Payable, target.NativeType)))
        {
            var instances = family.GroupBy(target => target.Payable.GetInstanceID())
                .Select(group => group.ToList())
                .ToList();
            // One purchase unlocks the hermit/deity for every cabin/statue of that family.
            if (IsGlobalOneShot(family.Key) && instances.Count > 1) instances = instances.Take(1).ToList();

            foreach (var instance in instances)
            {
                var preferPlayerTwo = (familyIndex++ % 2) == 0;
                var chosen = instance.FirstOrDefault(target => preferPlayerTwo
                    ? target.Label.StartsWith("P2:", StringComparison.Ordinal)
                    : target.Label.StartsWith("P1:", StringComparison.Ordinal));
                if (!InteropAccessor.IsAlive(chosen.Payable)) chosen = instance[0];
                result.Add(chosen);
            }
        }
        return result;
    }

    private static bool IsExclusive(string type) => type is nameof(Cabin) or nameof(Statue) or
        nameof(PayableShield) or nameof(Wharf) or nameof(PayableUpgrade) or nameof(PayableWorkshopBarrel);

    private static bool IsGlobalOneShot(string familyKey) =>
        familyKey.StartsWith(nameof(Cabin) + "|", StringComparison.Ordinal) ||
        familyKey.StartsWith(nameof(Statue) + "|", StringComparison.Ordinal) ||
        familyKey.StartsWith(nameof(Wharf) + "|", StringComparison.Ordinal);

    private static string UpgradeLabel(Payable payable)
    {
        var name = payable.gameObject.name;
        var suffix = "Other";
        if (name.StartsWith("Wall", StringComparison.Ordinal)) suffix = "Wall";
        else if (name.StartsWith("Tower", StringComparison.Ordinal)) suffix = "Tower";
        else if (name.StartsWith("Farmhouse", StringComparison.Ordinal)) suffix = "Farmhouse";
        else if (name.StartsWith("Castle", StringComparison.Ordinal)) suffix = "Castle";
        else if (name.StartsWith("Lighthouse", StringComparison.Ordinal)) suffix = "Lighthouse";
        return $"{suffix}#{payable.GetInstanceID()}";
    }

    private static void Step()    {
        if (_current is not { } target)
        {
            if (Queue.Count == 0)
            {
                _running = false;
                var verdict = _failCount == 0 ? "PASS" : "FAIL";
                RuntimeServices.Log?.LogInfo(
                    $"[PaySelfTest] summary pass={_passCount} fail={_failCount} skip={_skipCount} verdict={verdict}");
                RuntimeServices.Log?.LogInfo("[PaySelfTest] done");
                return;
            }
            Begin(Queue.Dequeue());
            return;
        }

        try
        {
            if (Time.realtimeSinceStartup - _testStartedAt > TestTimeoutSeconds)
            {
                Finish("timeout", forceFail: true);
                return;
            }

            switch (_stage)
            {
                case Stage.Ready:
                    if (!SafeBool(() => target.Payable.CanSelect(target.Player)))
                    {
                        _skipReason = "not-selectable";
                        Finish("skip", forceFail: false);
                        return;
                    }
                    if (!SafeBool(() => target.Payable.CanPay(target.Player)))
                    {
                        _skipReason = "canPay=false";
                        Finish("skip", forceFail: false);
                        return;
                    }
                    if (!PayOnce(target)) return;
                    _stage = Stage.AfterFirst;
                    _stageAt = Time.realtimeSinceStartup + SettleSecondsFor(target.NativeType);
                    break;
                case Stage.AfterFirst:
                    if (NeedsStatueSecondStage(target))
                    {
                        if (!PayOnce(target)) return;
                        _stage = Stage.AfterSecond;
                        _stageAt = Time.realtimeSinceStartup + SettleSecondsFor(target.NativeType);
                    }
                    else
                    {
                        Finish("assessed", forceFail: false);
                    }
                    break;
                case Stage.AfterSecond:
                    Finish("assessed", forceFail: false);
                    break;
            }
        }
        catch (Exception exception)
        {
            Finish("exception:" + exception.GetType().Name + ":" + exception.Message, forceFail: true);
        }
    }

    private static bool NeedsStatueSecondStage(TestTarget target)
    {
        if (target.NativeType != nameof(Statue) || _snapshot is not { } snapshot) return false;
        if (snapshot.StatueStatus != "GemLocked") return false;
        var statue = target.Payable.TryCast<Statue>();
        if (statue is null) return false;
        return SafeText(() => statue.deityStatus.ToString()) == "CoinLocked" &&
            SafeBool(() => target.Payable.CanPay(target.Player));
    }

    private static float SettleSecondsFor(string type) => type switch
    {
        nameof(PayableGemGuard) => 3f,
        nameof(PayableWorkshopBarrel) => 3f,
        nameof(PayableUpgrade) => 1.8f,
        _ => SettleSeconds
    };

    private static bool PayOnce(TestTarget target)
    {
        var payable = target.Payable;
        var player = target.Player;
        var price = SafeInt(() => payable.GetPlayerPrice(player));
        var currency = SafeCurrency(() => payable.Currency);
        if (price <= 0 || currency is not (CurrencyType.Coins or CurrencyType.Gems))
        {
            _skipReason = $"price={price} currency={currency}";
            Finish("skip", forceFail: false);
            return false;
        }

        EnsureWallet(player, currency, price + 20);
        var wallet = player.wallet;
        if (!InteropAccessor.IsAlive(wallet) || wallet!.GetCurrency(currency) < price)
        {
            _skipReason = $"wallet={SafeInt(() => wallet!.GetCurrency(currency))} price={price}";
            Finish("skip", forceFail: false);
            return false;
        }

        wallet.RemoveCurrency(currency, price);
        _paid += price;
        _price = price;
        try { player._payState = Player.PayState.None; } catch (Exception) { }
        try { payable.interactingPlayer = player; } catch (Exception) { }
        try { player.SelectPayable(payable); } catch (Exception) { }
        try
        {
            payable.TransactionComplete();
        }
        catch (Exception exception)
        {
            Finish($"pay-exception:{exception.GetType().Name}:{exception.Message}", forceFail: true);
            return false;
        }
        return true;
    }

    private static void ResetUpgradeCapture()
    {
        _upgradeResult = null;
        _upgradeSource = null;
        _upgradeSourceObject = null;
        _upgradeEventFired = false;
        _upgradeResultName = string.Empty;
        _upgradeResultLevel = -1;
    }

    /// <summary>
    /// PayableUpgrade.Pay() instantiates the replacement prefab and then invokes this callback.
    /// Capturing it proves a real upgrade even though the source component is destroyed.
    /// </summary>
    private static void CaptureUpgrade(GameObject newObject)
    {
        _upgradeResult = newObject;
        _upgradeEventFired = true;
        _upgradeResultName = SafeText(() => newObject.name);
        _upgradeResultLevel = ParentLevel(newObject);
        RuntimeServices.Log?.LogInfo(
            $"[PaySelfTest] upgrade event name={_upgradeResultName} level={_upgradeResultLevel}");
    }

    private static void SubscribeUpgrade(Payable payable)
    {
        if (payable.TryCast<PayableUpgrade>() is not { } upgrade) return;
        try
        {
            PayableUpgrade.PayableUpgradeEvent handler = UpgradeHandler;
            upgrade.OnPayableUpgraded = upgrade.OnPayableUpgraded + handler;
            _upgradeSource = upgrade;
            _upgradeSourceObject = payable.gameObject;
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[PaySelfTest] upgrade subscribe failed name={payable.gameObject.name} " +
                $"reason={exception.GetType().Name}:{exception.Message}");
        }
    }

    private static void UnsubscribeUpgrade()
    {
        if (!InteropAccessor.IsAlive(_upgradeSource)) return;
        try
        {
            PayableUpgrade.PayableUpgradeEvent handler = UpgradeHandler;
            _upgradeSource!.OnPayableUpgraded = _upgradeSource.OnPayableUpgraded - handler;
        }
        catch (Exception)
        {
        }
        _upgradeSource = null;
        _upgradeSourceObject = null;
    }

    private static void Begin(TestTarget target)
    {
        _current = target;
        _player = target.Player;
        _paid = 0;
        _price = 0;
        _skipReason = string.Empty;
        _testStartedAt = Time.realtimeSinceStartup;
        _restorePosition = target.Player.transform.position;
        _coinsBefore = SafeCoins(target.Player, CurrencyType.Coins);
        _gemsBefore = SafeCoins(target.Player, CurrencyType.Gems);
        PreparePayload(target.Payable);
        ResetUpgradeCapture();
        if (target.NativeType == nameof(PayableUpgrade)) SubscribeUpgrade(target.Payable);
        _snapshot = Capture(target);

        try
        {
            var position = target.Player.transform.position;
            target.Player.transform.position = new Vector3(target.Payable.transform.position.x + 0.05f,
                position.y, position.z);
            target.Player.SelectPayable(target.Payable);
            target.Payable.interactingPlayer = target.Player;
            target.Player._payState = Player.PayState.None;
            _stage = Stage.Ready;
            _stageAt = Time.realtimeSinceStartup + BeginSettleSeconds;
            RuntimeServices.Log?.LogInfo(
                $"[PaySelfTest] begin {target.Label} name={target.Payable.gameObject.name} " +
                $"selected={target.Payable.selectedByP1}/{target.Payable.selectedByP2} " +
                $"playerSelected={InteropAccessor.SameNativeObject(target.Player.selectedPayable, target.Payable)} " +
                $"canSelect={SafeBool(() => target.Payable.CanSelect(target.Player))} " +
                $"canPay={SafeBool(() => target.Payable.CanPay(target.Player))} " +
                $"barrelState={DescribeWorkshopBarrel(target.Payable)} " +
                $"{DescribeSnapshot(_snapshot)}");
        }
        catch (Exception exception)
        {
            Finish("begin-exception:" + exception.GetType().Name + ":" + exception.Message, forceFail: true);
        }
    }

    private static void PreparePayload(Payable payable)
    {
        if (payable.TryCast<PayableWorkshop>() is not { } workshop) return;
        try
        {
            var catapult = workshop.catapult;
            if (!InteropAccessor.IsAlive(catapult)) return;
            var name = catapult!.gameObject.name;
            UnityEngine.Object.Destroy(catapult.gameObject);
            workshop.OnCatapultDestroyed();
            workshop._catapult = null;
            RuntimeServices.Log?.LogInfo(
                $"[PaySelfTest] workshop cleared existing catapult={name} canPay={SafeBool(() => workshop.CanPay(_player!))}");
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[PaySelfTest] workshop clear failed reason={exception.GetType().Name}:{exception.Message}");
        }
    }

    private static void Finish(string reason, bool forceFail)
    {
        if (_current is not { } target) return;
        var passed = false;
        var detail = string.Empty;
        try
        {
            if (!forceFail && reason != "skip") (passed, detail) = Assess(target);
            if (reason == "skip") detail = _skipReason;
        }
        catch (Exception exception)
        {
            detail = "assess-exception:" + exception.GetType().Name + ":" + exception.Message;
            passed = false;
        }

        var skip = reason == "skip";
        if (skip) _skipCount++;
        else if (passed) _passCount++;
        else _failCount++;

        UnsubscribeUpgrade();
        try
        {
            var coins = SafeCoins(target.Player, CurrencyType.Coins);
            var gems = SafeCoins(target.Player, CurrencyType.Gems);
            var after = Capture(target);
            RuntimeServices.Log?.LogInfo(
                $"[PaySelfTest] result {target.Label} reason={reason} paid={_paid} price={_price} " +
                $"coins={_coinsBefore}->{coins} gems={_gemsBefore}->{gems} " +
                $"canPay={SafeBool(() => target.Payable.CanPay(target.Player))} " +
                $"verdict={(skip ? "SKIP" : passed ? "PASS" : "FAIL")} " +
                $"{DescribeTransition(_snapshot, after)} detail={detail}");
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[PaySelfTest] result-log failed {target.Label} reason={exception.GetType().Name}:{exception.Message}");
        }
        finally
        {
            try { target.Player.DeselectPayable(); } catch (Exception) { }
            try { target.Player.transform.position = _restorePosition; } catch (Exception) { }
            _current = null;
            _player = null;
            _snapshot = null;
            _stage = Stage.Idle;
            _stageAt = Time.realtimeSinceStartup + 0.3f;
        }
    }
    private static (bool Pass, string Detail) Assess(TestTarget target)
    {
        var before = _snapshot ?? Capture(target);
        var payable = target.Payable;
        var player = target.Player;
        switch (target.NativeType)
        {
            case nameof(Cabin):
                var cabin = payable.TryCast<Cabin>();
                var save = CampaignSaveData.current;
                if (cabin is null || !InteropAccessor.IsAlive(save)) return (false, "cabin/save missing");
                var hermit = save!.GetHermitStatus(cabin.hermitType).position.ToString();
                var pass = hermit != before.Hermit && !hermit.Contains("Locked", StringComparison.Ordinal);
                return (pass, $"hermit {before.Hermit}->{hermit}");

            case nameof(Statue):
                var statue = payable.TryCast<Statue>();
                if (statue is null) return (false, "statue missing");
                var status = SafeText(() => statue.deityStatus.ToString());
                return (status == "Activated", $"statue {before.StatueStatus}->{status} coinPrice={before.StatueCoinPrice}");

            case nameof(PayableShop):
            case nameof(PayableSidedShop):
                var shop = payable.TryCast<PayableShop>();
                if (shop is null) return (false, "shop missing");
                var items = SafeInt(() => shop.GetItemCount());
                return (items > before.ShopItems, $"items {before.ShopItems}->{items}/{SafeInt(() => shop.maxItems)}");

            case nameof(PayableWorkshop):
                var workshop = payable.TryCast<PayableWorkshop>();
                if (workshop is null) return (false, "workshop missing");
                var catapult = workshop.catapult;
                var hasCatapult = InteropAccessor.IsAlive(catapult);
                return (hasCatapult, $"catapult {before.WorkshopCatapult}->{(hasCatapult ? catapult!.gameObject.name : "none")}");

            case nameof(PayableWorkshopBarrel):
                var barrelIds = BarrelIds();
                var spawned = barrelIds.Count(id => !before.BarrelIds.Contains(id));
                var queues = CatapultQueueSignature();
                var queued = !string.Equals(queues, before.CatapultQueues, StringComparison.Ordinal);
                return (spawned > 0 || queued,
                    $"barrels {before.BarrelCount}->{barrelIds.Count} new={spawned} " +
                    $"catapultQueues {before.CatapultQueues}->{queues}");

            case nameof(PayableShield):
                var shield = payable.TryCast<PayableShield>();
                if (shield is null) return (false, "shield missing");
                var shieldStatus = SafeText(() => shield._status.ToString());
                return (shieldStatus != before.ShieldStatus && shieldStatus != "Broken",
                    $"shield {before.ShieldStatus}->{shieldStatus}");

            case nameof(PayableUpgrade):
                if (_upgradeEventFired)
                {
                    var differentObject = !InteropAccessor.SameNativeObject(_upgradeResult, _upgradeSourceObject);
                    var advancedLevel = _upgradeResultLevel > before.ParentLevel;
                    var changedName = !string.Equals(_upgradeResultName, before.SourceName, StringComparison.Ordinal);
                    return (differentObject && (advancedLevel || changedName),
                        $"upgraded {before.SourceName}->{_upgradeResultName} level {before.ParentLevel}->{_upgradeResultLevel} " +
                        $"next={before.NextPrefab} event={_upgradeEventFired}");
                }
                if (!InteropAccessor.IsAlive(payable))
                    return (false, $"source-destroyed-without-upgrade-event level {before.ParentLevel} next={before.NextPrefab}");
                var level = ParentLevel(payable);
                var next = NextPrefabName(payable);
                var advanced = level > before.ParentLevel || (next != "none" && next != before.NextPrefab);
                return (advanced, $"no-event level {before.ParentLevel}->{level} next {before.NextPrefab}->{next}");

            case nameof(ChangeRulerShop):
                var rulerShop = payable.TryCast<ChangeRulerShop>();
                var model = player.model;
                var index = rulerShop is null ? -1 : SafeInt(() => rulerShop.currentPortraitIndex);
                return (model != before.RulerModel || index != before.RulerIndex,
                    $"ruler {before.RulerModel}->{model} index {before.RulerIndex}->{index}");

            case nameof(ChangeItemOfPowerShop):
                var equipped = SafeItem(() => player.equippedItemOfPower);
                return (equipped != before.EquippedItem && equipped != ItemType.None,
                    $"artifact {before.EquippedItem}->{equipped} selected={before.SelectedItem}");

            case nameof(PayableGemChest):
                var chest = FindChest();
                var gemsStored = chest is null ? -1 : SafeInt(() => chest.gemsStored);
                return (gemsStored != before.ChestGems, $"chestGems {before.ChestGems}->{gemsStored}");

            case nameof(PayableGemGuard):
                var guardChest = FindChest();
                var guardGems = guardChest is null ? -1 : SafeInt(() => guardChest.gemsStored);
                var walletGems = SafeCoins(player, CurrencyType.Gems);
                var gemPickups = CurrentGemPickupIds();
                var newGemPickups = gemPickups.Count(id => !before.GemPickupIds.Contains(id));
                return (guardGems != before.ChestGems || walletGems > before.Gems || newGemPickups > 0,
                    $"chestGems {before.ChestGems}->{guardGems} walletGems {before.Gems}->{walletGems} " +
                    $"pickups {before.GemPickupCount}->{gemPickups.Count} new={newGemPickups}");

            case nameof(Wharf):
                var canPay = SafeBool(() => payable.CanPay(player));
                return (!canPay, $"canPay {before.CanPay}->{canPay}");

            default:
                return (false, "no assessment");
        }
    }
    private static Snapshot Capture(TestTarget target)
    {
        var payable = target.Payable;
        var player = target.Player;
        var gemIds = CurrentGemPickupIds();
        var snapshot = new Snapshot
        {
            Coins = SafeCoins(player, CurrencyType.Coins),
            Gems = SafeCoins(player, CurrencyType.Gems),
            CanPay = SafeBool(() => payable.CanPay(player)),
            WorkshopCatapult = "none",
            ParentLevel = ParentLevel(payable),
            NextPrefab = NextPrefabName(payable),
            SourceName = InteropAccessor.IsAlive(payable) ? payable.gameObject.name : "?",
            RulerModel = player.model,
            EquippedItem = SafeItem(() => player.equippedItemOfPower),
            BarrelCount = CountBarrels(),
            BarrelIds = BarrelIds(),
            GemPickupCount = gemIds.Count,
            GemPickupIds = gemIds,
            CatapultQueues = CatapultQueueSignature()
        };

        try
        {
            if (payable.TryCast<Cabin>() is { } cabin && InteropAccessor.IsAlive(CampaignSaveData.current))
                snapshot.Hermit = CampaignSaveData.current!.GetHermitStatus(cabin.hermitType).position.ToString();
            if (payable.TryCast<Statue>() is { } statue)
            {
                snapshot.StatueStatus = SafeText(() => statue.deityStatus.ToString());
                snapshot.StatueCoinPrice = SafeInt(() => statue.coinPrice);
            }
            if (payable.TryCast<PayableShop>() is { } shop)
                snapshot.ShopItems = SafeInt(() => shop.GetItemCount());
            if (payable.TryCast<PayableWorkshop>() is { } workshop)
            {
                var catapult = workshop.catapult;
                snapshot.WorkshopCatapult = InteropAccessor.IsAlive(catapult) ? catapult!.gameObject.name : "none";
            }
            if (payable.TryCast<PayableShield>() is { } shield)
                snapshot.ShieldStatus = SafeText(() => shield._status.ToString());
            if (payable.TryCast<ChangeRulerShop>() is { } rulerShop)
                snapshot.RulerIndex = SafeInt(() => rulerShop.currentPortraitIndex);
            if (payable.TryCast<ChangeItemOfPowerShop>() is { } itemShop)
                snapshot.SelectedItem = SelectedShopItem(itemShop);
            snapshot.ChestGems = FindChest() is { } chest ? SafeInt(() => chest.gemsStored) : -1;
        }
        catch (Exception exception)
        {
            snapshot.NextPrefab += " capture-error=" + exception.GetType().Name;
        }
        return snapshot;
    }

    private static string DescribeSnapshot(Snapshot snapshot) =>
        $"coins={snapshot.Coins} gems={snapshot.Gems} canPay={snapshot.CanPay} " +
        $"hermit={snapshot.Hermit} statue={snapshot.StatueStatus}/{snapshot.StatueCoinPrice} " +
        $"items={snapshot.ShopItems} catapult={snapshot.WorkshopCatapult} barrels={snapshot.BarrelCount} " +
        $"shield={snapshot.ShieldStatus} level={snapshot.ParentLevel} next={snapshot.NextPrefab} " +
        $"ruler={snapshot.RulerModel}/{snapshot.RulerIndex} item={snapshot.EquippedItem} " +
        $"selectedItem={snapshot.SelectedItem} chestGems={snapshot.ChestGems}";

    private static string DescribeWorkshopBarrel(Payable payable)
    {
        if (payable.TryCast<PayableWorkshopBarrel>() is not { } barrel) return "none";
        try
        {
            var counterpart = barrel.catapultCounterpart;
            var catapult = InteropAccessor.IsAlive(counterpart) ? counterpart!.catapult : null;
            return $"side={barrel.side} active={barrel._activeBarrels?.Count ?? -1} " +
                $"catapultActive={barrel._catapultActive} builtAt={barrel._timeCatapultBuilt:0.###} " +
                $"counterpart={(InteropAccessor.IsAlive(counterpart) ? counterpart!.gameObject.name : "none")} " +
                $"counterpartCatapult={(InteropAccessor.IsAlive(catapult) ? catapult!.gameObject.name : "none")} " +
                $"prefab={(InteropAccessor.IsAlive(barrel.rollableBarrelPrefab) ? barrel.rollableBarrelPrefab!.gameObject.name : "none")}";
        }
        catch (Exception exception)
        {
            return "error:" + exception.GetType().Name;
        }
    }

    private static string DescribeTransition(Snapshot? before, Snapshot after)
    {
        if (before is null) return "after=" + DescribeSnapshot(after);
        return $"before=[{DescribeSnapshot(before)}] after=[{DescribeSnapshot(after)}]";
    }

    private static int ParentLevel(Payable payable) =>
        ParentLevel(InteropAccessor.IsAlive(payable) ? payable.gameObject : null);

    private static int ParentLevel(GameObject? root)
    {
        if (!InteropAccessor.IsAlive(root)) return -1;
        try
        {
            if (root!.GetComponent<Wall>() is { } wall) return (int)wall.level;
            if (root.GetComponent<Tower>() is { } tower) return (int)tower.level;
            if (root.GetComponent<Farmhouse>() is { } farmhouse) return (int)farmhouse.level;
            if (root.GetComponent<Castle>() is { } castle) return (int)castle.level;
            if (root.GetComponentInChildren<Wall>(true) is { } childWall) return (int)childWall.level;
            if (root.GetComponentInChildren<Tower>(true) is { } childTower) return (int)childTower.level;
            if (root.GetComponentInChildren<Farmhouse>(true) is { } childFarmhouse) return (int)childFarmhouse.level;
            if (root.GetComponentInChildren<Castle>(true) is { } childCastle) return (int)childCastle.level;
        }
        catch (Exception) { }
        return -1;
    }

    private static string NextPrefabName(Payable payable)
    {
        try
        {
            if (payable.TryCast<PayableUpgrade>() is { } upgrade)
                return InteropAccessor.IsAlive(upgrade.nextPrefab) ? upgrade.nextPrefab.name : "none";
        }
        catch (Exception) { }
        return "none";
    }

    private static int CountBarrels() => BarrelIds().Count;

    private static string CatapultQueueSignature()
    {
        try
        {
            var parts = new List<string>();
            foreach (var catapult in UnityEngine.Object.FindObjectsOfType<Catapult>(true))
            {
                if (!InteropAccessor.IsAlive(catapult)) continue;
                var queued = 0;
                var index = -1;
                try
                {
                    queued = catapult!.queuedOilBarrels;
                    index = catapult._oilQueueIndex;
                }
                catch (Exception)
                {
                }
                parts.Add($"{catapult!.GetInstanceID()}:{queued}:{index}");
            }
            parts.Sort(StringComparer.Ordinal);
            return string.Join(";", parts);
        }
        catch (Exception)
        {
            return "unavailable";
        }
    }

    private static HashSet<int> BarrelIds()
    {
        var ids = new HashSet<int>();
        try
        {
            foreach (var barrel in UnityEngine.Object.FindObjectsOfType<RollableOilBarrel>(true))
                if (InteropAccessor.IsAlive(barrel)) ids.Add(barrel.GetInstanceID());
        }
        catch (Exception)
        {
        }
        return ids;
    }

    private static HashSet<int> CurrentGemPickupIds()
    {
        var ids = new HashSet<int>();
        try
        {
            foreach (var pickup in UnityEngine.Object.FindObjectsOfType<DroppableCurrency>(true))
            {
                if (!InteropAccessor.IsAlive(pickup) || pickup!.CurrencyType != CurrencyType.Gems) continue;
                ids.Add(pickup.GetInstanceID());
            }
        }
        catch (Exception)
        {
        }
        return ids;
    }

    private static PayableGemChest? FindChest()
    {
        try { return UnityEngine.Object.FindObjectsOfType<PayableGemChest>(true).FirstOrDefault(InteropAccessor.IsAlive); }
        catch (Exception) { return null; }
    }

    private static ItemType SelectedShopItem(ChangeItemOfPowerShop shop)
    {
        try
        {
            var items = shop._allItemsOfPower;
            var index = shop.currentItemIndex;
            return items is not null && index >= 0 && index < items.Count ? items[index] : ItemType.None;
        }
        catch (Exception) { return ItemType.None; }
    }

    private static void EnsureWallet(Player player, CurrencyType currency, int target)
    {
        try
        {
            var wallet = player.wallet;
            if (!InteropAccessor.IsAlive(wallet)) return;
            var held = wallet!.GetCurrency(currency);
            if (held < target) wallet.AddCurrency(currency, target - held);
        }
        catch (Exception) { }
    }

    private static void GiveCurrency(Player player, CurrencyType type, int amount)
    {
        try
        {
            var wallet = player.wallet;
            if (InteropAccessor.IsAlive(wallet)) wallet!.AddCurrency(type, amount);
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("PaySelfTest.GiveCurrency",
                $"Could not add {type} ({exception.GetType().Name}).");
        }
    }

    private static int SafeCoins(Player player, CurrencyType type)
    {
        try
        {
            var wallet = player.wallet;
            return InteropAccessor.IsAlive(wallet) ? wallet!.GetCurrency(type) : 0;
        }
        catch (Exception) { return 0; }
    }

    private static bool SafeBool(Func<bool> probe) => SafeTry(probe, false);
    private static int SafeInt(Func<int> probe) => SafeTry(probe, 0);
    private static string SafeText(Func<string> probe) => SafeTry(probe, "?");
    private static CurrencyType SafeCurrency(Func<CurrencyType> probe) => SafeTry(probe, CurrencyType.Coins);
    private static ItemType SafeItem(Func<ItemType> probe) => SafeTry(probe, ItemType.None);

    private static T SafeTry<T>(Func<T> probe, T fallback)
    {
        try { return probe(); } catch (Exception) { return fallback; }
    }

    private static void Reset(int scene)
    {
        _sceneHandle = scene;
        _running = false;
        _autoRunStarted = false;
        _current = null;
        _player = null;
        _snapshot = null;
        _stage = Stage.Idle;
        _stageAt = 0f;
        Queue.Clear();
        LoggedSkips.Clear();
    }
}
