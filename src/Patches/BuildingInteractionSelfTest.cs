using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using HarmonyLib;
using KingdomThreeIslands.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingdomThreeIslands.Patches;

// Read-only building interaction self test. Never calls Pay.
internal static class BuildingInteractionSelfTest
{
    private const float FirstRunDelaySeconds = 30f;
    private const float ScanIntervalSeconds = 2f;

    private static int _sceneHandle = int.MinValue;
    private static float _sceneEnteredAt;
    private static float _nextScanAt;
    private static int _lastPayableCount = -1;
    private static int _stableScans;
    private static bool _hasRun;
    private static bool _loggedVtableDiagnostics;

    internal static void Tick()
    {
        if (!RuntimeServices.IsInGameplay)
        {
            ResetForScene(int.MinValue);
            return;
        }

        var sceneHandle = SceneManager.GetActiveScene().handle;
        if (sceneHandle != _sceneHandle) ResetForScene(sceneHandle);
        if (Input.GetKeyDown(KeyCode.F8)) Run("manual");

        if (_hasRun || Time.realtimeSinceStartup < _nextScanAt) return;
        _nextScanAt = Time.realtimeSinceStartup + ScanIntervalSeconds;
        if (Time.realtimeSinceStartup - _sceneEnteredAt < FirstRunDelaySeconds) return;
        if (AbilityPatches.FindPlayerOne() is null) return;

        var payables = FindPayables();
        if (payables.Length != _lastPayableCount)
        {
            _lastPayableCount = payables.Length;
            _stableScans = 0;
            return;
        }
        if (++_stableScans < 2) return;
        Run("automatic");
    }

    private static ProbeResult ProbePlayer(Payable payable, Player? player, string label, int row, ProbeSummary summary)
    {
        if (player is null)
        {
            RuntimeServices.Log?.LogInfo($"[InteractionSelfTest] row={row} player={label} unavailable");
            return new ProbeResult(false, false, false);
        }

        var playerTransform = player.transform;
        var originalPosition = playerTransform.position;
        var targetPosition = new Vector3(payable.transform.position.x + 0.05f, originalPosition.y, originalPosition.z);
        var distance = Vector2.Distance(
            new Vector2(originalPosition.x, originalPosition.y),
            new Vector2(payable.transform.position.x, payable.transform.position.y));
        var movedForProbe = false;
        var currentSelect = false;
        var nearSelect = false;
        var locked = false;
        var canPay = false;
        var price = 0;
        var reason = default(LockIndicator.LockReason);
        var failure = string.Empty;

        try
        {
            currentSelect = payable.CanSelect(player);
            if (distance > 0.2f)
            {
                playerTransform.position = targetPosition;
                movedForProbe = true;
            }

            nearSelect = payable.CanSelect(player);
            locked = payable.IsLocked(player, out reason);
            canPay = payable.CanPay(player);
            price = payable.GetPlayerPrice(player);
        }
        catch (Exception exception)
        {
            failure = DescribeException(exception);
            summary.Exceptions++;
            RuntimeServices.Log?.LogError(
                $"[InteractionSelfTest] defect row={row} player={label} kind=probe-exception detail={failure}");
        }
        finally
        {
            if (movedForProbe) playerTransform.position = originalPosition;
        }

        if (label == "P1")
        {
            if (nearSelect) summary.P1Selectable++;
            if (canPay) summary.P1Payable++;
        }
        else
        {
            if (nearSelect) summary.P2Selectable++;
            if (canPay) summary.P2Payable++;
        }

        RuntimeServices.Log?.LogInfo(
            $"[InteractionSelfTest] row={row} player={label} id={player.playerId} model={player.model} " +
            $"crown={SafeBool(() => player.hasCrown)} distance={distance:0.###} nearProbe={movedForProbe} currentSelect={currentSelect} " +
            $"nearSelect={nearSelect} locked={locked} reason={(int)reason}:{reason} canPay={canPay} " +
            $"price={price} coins={SafeCoins(player)} selectedP1={payable.selectedByP1} selectedP2={payable.selectedByP2} " +
            $"failure={(string.IsNullOrEmpty(failure) ? "none" : failure)}");

        return new ProbeResult(true, nearSelect, canPay);
    }

    private static string DescribeStructure(Payable payable, ProbeSummary summary)
    {
        try
        {
            var active = payable.gameObject.activeInHierarchy;
            var parts = new List<string>();
            parts.Add(DescribePayableFlags(payable));
            if (payable is PayableSidedShop sided)
                parts.Add($"sided={sided.side}/{sided.shopType}/{sided.SidedShopType}");

            if (payable is PayableShop shop)
            {
                var prefab = shop.itemPrefab;
                var prefabAlive = InteropAccessor.IsAlive(prefab);
                var items = shop._items;
                var itemLength = items?.Length ?? 0;
                var nullItems = 0;
                if (items is not null)
                    for (var i = 0; i < items.Length; i++)
                        if (!InteropAccessor.IsAlive(items[i])) nullItems++;
                var itemCount = SafeItemCount(shop);
                var pool = DescribePool(prefabAlive ? prefab!.gameObject : null);
                parts.Add($"prefab={(prefabAlive ? prefab!.gameObject.name : "null")} pool={pool}");
                parts.Add($"items={itemCount}/{itemLength} nullItems={nullItems}");
                if (active && (!prefabAlive || pool != "ok"))
                {
                    summary.StructureDefects++;
                    RuntimeServices.Log?.LogError(
                        $"[InteractionSelfTest] defect type={InteropAccessor.GetNativeTypeName(payable)} " +
                        $"name={payable.gameObject.name} kind=shop-structure prefabAlive={prefabAlive} " +
                        $"pool={pool} items={itemCount}/{itemLength} nullItems={nullItems}");
                }
            }

            if (payable is ChangeItemOfPowerShop itemShop)
            {
                var selected = SafeSelectedItem(itemShop);
                parts.Add($"itemIndex={itemShop.currentItemIndex} selected={selected} " +
                    $"choices={SafeCount(itemShop._allItemsOfPower)} shown={SafeLength(itemShop.ItemsToShow)} " +
                    $"swapPool={DescribePool(itemShop.swapItemEffect)}");
            }

            if (payable is ChangeRulerShop rulerShop)
            {
                var rulerCount = SafeCount(rulerShop.allRulerModels);
                var portraitCount = SafeCount(rulerShop.allRulerPortraits);
                var ruler = rulerCount > 0 && rulerShop.currentPortraitIndex >= 0 &&
                    rulerShop.currentPortraitIndex < rulerCount
                    ? rulerShop.allRulerModels[rulerShop.currentPortraitIndex].ToString()
                    : "out-of-range";
                parts.Add($"rulerIndex={rulerShop.currentPortraitIndex} rulers={rulerCount} " +
                    $"portraits={portraitCount} selected={ruler} swapPool={DescribePool(rulerShop.swapRulerEffect)}");
                if (active && (rulerCount == 0 || portraitCount == 0))
                {
                    summary.StructureDefects++;
                    RuntimeServices.Log?.LogError(
                        $"[InteractionSelfTest] defect type=ChangeRulerShop name={rulerShop.gameObject.name} " +
                        $"kind=empty-ruler-choices rulers={rulerCount} portraits={portraitCount}");
                }
            }

            if (payable is UnlockNewRulerStatue statue)
            {
                var archer = SafeAssignedArcher(statue);
                parts.Add($"ruler={statue.rulerToUnlock} status={statue.status} unlockPrice={statue.unlockPrice} " +
                    $"purchasePrice={statue.purchasePrice} archerReach={statue.CanArcherReachTheCage} " +
                    $"assignedArcher={(InteropAccessor.IsAlive(archer) ? DescribeArcher(archer!) : "null")} " +
                    $"swapPool={DescribePool(statue.swapRulerEffect)} playerPool={DescribePool(statue.swapRulerEffectPlayer)}");
            }

            var reward = payable.GetComponentInParent<ItemOfPowerReward>();
            if (InteropAccessor.IsAlive(reward))
                parts.Add($"reward={reward._rewardType} collected={reward._collected}");

            var castle = payable.GetComponentInParent<Castle>();
            if (InteropAccessor.IsAlive(castle))
                parts.Add($"castleLevel={(int)castle.level} optionalShop={castle.optionalShopType} shields={SafeCount(castle._shields)}");

            var wall = payable.GetComponentInParent<Wall>();
            if (InteropAccessor.IsAlive(wall))
                parts.Add($"wallLevel={wall.level} era={wall.wallEraLevel} intact={wall.isIntact} fullyRepaired={wall.fullyRepaired}");

            var tower = payable.GetComponentInParent<Tower>();
            if (InteropAccessor.IsAlive(tower))
                parts.Add($"towerLevel={tower.level}");

            if (payable is PayableUpgrade upgrade)
                parts.Add($"next={(InteropAccessor.IsAlive(upgrade.nextPrefab) ? upgrade.nextPrefab.name : "null")} " +
                    $"stone={upgrade.requiresStoneTech} iron={upgrade.requiresIronTech} blocked={upgrade.blockPaymentUpgrade} " +
                    $"cooldown={upgrade.cooldown:0.##}");

            if (payable is Statue deity)
                parts.Add($"deity={deity.deity} status={deity.deityStatus} coinPrice={deity.coinPrice}");

            if (payable is Cabin cabin)
                parts.Add($"cabin={cabin.hermitType} hermitPrefab={(InteropAccessor.IsAlive(cabin.hermitPrefab) ? cabin.hermitPrefab.Type.ToString() : "null")}");

            var farmhouse = payable.GetComponentInParent<Farmhouse>();
            if (InteropAccessor.IsAlive(farmhouse))
                parts.Add($"farmLevel={farmhouse.level} stable={farmhouse.isStable} farmlands={SafeCount(farmhouse.farmlands)} " +
                    $"shopPool={DescribePool(farmhouse._payableShop?.itemPrefab?.gameObject)}");

            if (payable is SteedSpawn spawn)
                parts.Add($"steeds={SafeLength(spawn.steeds)} pool={SafeCount(spawn.steedPool)} " +
                    $"spawned={spawn.HasSpawned} spawning={spawn.isSpawning}");

            if (payable is Hermit hermit)
                parts.Add($"hermit={hermit.Type}");

            if (!active) parts.Add("template=true");
            return string.Join(" ", parts);
        }
        catch (Exception exception)
        {
            summary.Exceptions++;
            RuntimeServices.Log?.LogError(
                $"[InteractionSelfTest] defect type={InteropAccessor.GetNativeTypeName(payable)} " +
                $"name={payable.gameObject.name} kind=structure-exception detail={DescribeException(exception)}");
            return "structure=exception";
        }
    }

    private static string DescribePayGates(Payable payable, Player? player)
    {
        var parts = new List<string>();
        try
        {
            var manager = Managers.Inst?.payables;
            if (InteropAccessor.IsAlive(manager))
            {
                parts.Add($"managerCanPay={SafeBool(() => manager!.CanPay(payable))}");
                parts.Add($"blockAll={ReadFieldText(manager!, "blockAllPayables")}");
                var tag = ReadFieldText(manager!, "exclusivePayableTag");
                parts.Add($"exclusiveTag={(string.IsNullOrEmpty(tag) || tag == "null" ? "-" : tag)}");
            }
            parts.Add($"forceBlock={payable.forceBlockPayment}");
            if (player is not null)
            {
                parts.Add($"crown={SafeBool(() => player.hasCrown)} petrified={SafeBool(() => player.IsPetrified)} " +
                    $"gliding={SafeBool(() => player.isGliding)}");
                var steed = player.steed;
                if (InteropAccessor.IsAlive(steed))
                    parts.Add($"steedBlock={SafeBool(() => steed!.ShouldBlockPlayerPayment())}");
            }
            var nativeType = InteropAccessor.GetNativeTypeName(payable);
            if (nativeType is nameof(Cabin) && payable.TryCast<Cabin>() is { } cabin)
            {
                var status = "unavailable";
                try
                {
                    status = CampaignSaveData.current?.GetHermitStatus(cabin.hermitType).position.ToString() ?? "null";
                }
                catch (Exception exception)
                {
                    status = "error:" + exception.GetType().Name;
                }
                parts.Add($"cabinCanPay={SafeBool(() => cabin.canPay)} cabinClientCanPay={cabin.clientsideCanPay} " +
                    $"cabinType={cabin.hermitType} hermitSave={status} worldAuth={NetworkBigBoss.HasWorldAuth}");
            }
            else if (nativeType is nameof(PayableWorkshop) && payable.TryCast<PayableWorkshop>() is { } workshop)
            {
                var catapult = workshop._catapult;
                var catapultText = InteropAccessor.IsAlive(catapult)
                    ? $"{catapult!.gameObject.name}:active={catapult.gameObject.activeInHierarchy}:" +
                      $"scene={(catapult.gameObject.scene.IsValid() ? catapult.gameObject.scene.name : "prefab")}"
                    : "null";
                var barrel = workshop.barrelCounterpart;
                var barrelText = InteropAccessor.IsAlive(barrel)
                    ? $"set active={barrel!._catapultActive} sinceBuilt={Time.timeSinceLevelLoad - barrel._timeCatapultBuilt:0.0} " +
                      $"prefab={SafeBool(() => InteropAccessor.IsAlive(barrel.rollableBarrelPrefab))}"
                    : "null";
                parts.Add($"catapult={catapultText} barrel={barrelText} " +
                    $"catapultPool={DescribePool(workshop.catapultPrefab?.gameObject)} " +
                    $"preBuiltPool={DescribePool(workshop.preBuiltCatapultPrefab?.gameObject)} side={workshop.side}");
            }
            else if (nativeType is nameof(PayableShield) && payable.TryCast<PayableShield>() is { } shield)
            {
                parts.Add($"shieldStatus={shield._status} castleConstructing={SafeBool(() => shield.castleConstructing)} " +
                    $"side={shield.side} shieldPool={DescribePool(shield.shieldPrefab?.gameObject)}");
            }
            else if (nativeType is nameof(UnlockNewRulerStatue) && payable.TryCast<UnlockNewRulerStatue>() is { } statue)
            {
                parts.Add($"statueRuler={statue.rulerToUnlock} statueStatus={statue.status} " +
                    $"archerReach={SafeBool(() => statue.CanArcherReachTheCage)} " +
                    $"animators={SafeBool(() => InteropAccessor.IsAlive(statue.cageAnimator))}/" +
                    $"{SafeBool(() => InteropAccessor.IsAlive(statue.cageBackgroundAnimator))}/" +
                    $"{SafeBool(() => InteropAccessor.IsAlive(statue.rulerAnimator))}");
            }
            else if (nativeType is nameof(SteedSpawn) && payable.TryCast<SteedSpawn>() is { } spawn)
            {
                parts.Add($"spawned={SafeBool(() => spawn.HasSpawned)} spawning={SafeBool(() => spawn.isSpawning)} " +
                    $"pool={SafeCount(spawn.steedPool)}");
            }
        }
        catch (Exception exception)
        {
            parts.Add($"gateError={DescribeException(exception)}");
        }
        return string.Join(" ", parts);
    }

    private static bool SafeBool(Func<bool> probe)
    {
        try { return probe(); }
        catch { return false; }
    }

    private static string ReadFieldText(object target, string field)
    {
        try
        {
            var value = Traverse.Create(target).Field(field).GetValue();
            return value?.ToString() ?? "null";
        }
        catch
        {
            return "?";
        }
    }

    private static void ResetForScene(int sceneHandle)
    {
        _sceneHandle = sceneHandle;
        _sceneEnteredAt = Time.realtimeSinceStartup;
        _nextScanAt = Time.realtimeSinceStartup + ScanIntervalSeconds;
        _lastPayableCount = -1;
        _stableScans = 0;
        _hasRun = false;
    }

    private static Payable[] FindPayables()
    {
        try
        {
            return UnityEngine.Object.FindObjectsOfType<Payable>(true)
                .Where(InteropAccessor.IsAlive)
                .GroupBy(payable => payable.GetInstanceID())
                .Select(group => group.First())
                .OrderBy(payable => payable.transform.position.x)
                .ThenBy(payable => InteropAccessor.GetNativeTypeName(payable), StringComparer.Ordinal)
                .ToArray();
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogError($"[InteractionSelfTest] enumeration failed: {DescribeException(exception)}");
            return Array.Empty<Payable>();
        }
    }

    private static void Run(string trigger)
    {
        _hasRun = true;
        LogPayableVtableDiagnostics();
        var payables = FindPayables();
        var playerOne = AbilityPatches.FindPlayerOne();
        var playerTwo = AbilityPatches.FindPlayerTwo();
        var typeCounts = payables
            .GroupBy(InteropAccessor.GetNativeTypeName)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Key}={group.Count()}");
        var summary = new ProbeSummary();

        RuntimeServices.Log?.LogInfo(
            $"[InteractionSelfTest] start trigger={trigger} scene={_sceneHandle} payables={payables.Length} " +
            $"p1={DescribePlayer(playerOne)} p2={DescribePlayer(playerTwo)} types=[{string.Join(";", typeCounts)}]");

        for (var index = 0; index < payables.Length; index++)
        {
            var payable = payables[index];
            if (!InteropAccessor.IsAlive(payable)) continue;
            var row = index + 1;
            var structure = DescribeStructure(payable, summary);
            RuntimeServices.Log?.LogInfo(
                $"[InteractionSelfTest] row={row} type={InteropAccessor.GetNativeTypeName(payable)} " +
                $"name={payable.gameObject.name} id={payable.GetInstanceID()} x={payable.transform.position.x:0.###} " +
                $"y={payable.transform.position.y:0.###} activeSelf={payable.gameObject.activeSelf} " +
                $"activeInHierarchy={payable.gameObject.activeInHierarchy} {structure}");

            var p1 = ProbePlayer(payable, playerOne, "P1", row, summary);
            var p2 = ProbePlayer(payable, playerTwo, "P2", row, summary);
            if (payable.gameObject.activeInHierarchy)
            {
                summary.ActivePayables++;
                if (p1.Available && !p1.NearSelect)
                {
                    summary.P1ActiveUnselectable++;
                    RuntimeServices.Log?.LogInfo(
                        $"[InteractionSelfTest] near-miss row={row} type={InteropAccessor.GetNativeTypeName(payable)} " +
                        $"name={payable.gameObject.name} gates=[{DescribePayGates(payable, playerOne)}] " +
                        $"nearby=[{DescribeNearby(payable, playerOne)}]");
                }
            }
            if (p1.Available && p2.Available && p1.NearSelect != p2.NearSelect)
            {
                summary.P2SelectMismatch++;
                RuntimeServices.Log?.LogError(
                    $"[InteractionSelfTest] defect row={row} type={InteropAccessor.GetNativeTypeName(payable)} " +
                    $"name={payable.gameObject.name} kind=p2-select-mismatch p1={p1.NearSelect} p2={p2.NearSelect}");
            }
        }

        var verdict = playerTwo is null
            ? "INCOMPLETE"
            : summary.P2SelectMismatch + summary.StructureDefects + summary.Exceptions == 0 ? "PASS" : "FAIL";
        RuntimeServices.Log?.LogInfo(
            $"[InteractionSelfTest] summary trigger={trigger} rows={payables.Length} " +
            $"active={summary.ActivePayables} p1ActiveUnselectable={summary.P1ActiveUnselectable} " +
            $"p1Selectable={summary.P1Selectable} p1Payable={summary.P1Payable} " +
            $"p2Selectable={summary.P2Selectable} p2Payable={summary.P2Payable} " +
            $"p2SelectMismatch={summary.P2SelectMismatch} structureDefects={summary.StructureDefects} " +
            $"exceptions={summary.Exceptions} verdict={verdict}");
    }

    private static string DescribePayableFlags(Payable payable)
    {
        try
        {
            return $"price={payable.Price} moveable={payable.IsMoveable} forceBlock={payable.forceBlockPayment} " +
                $"payDistance={payable.playerPayDistance:0.###}";
        }
        catch (Exception exception)
        {
            return "flags=error:" + exception.GetType().Name;
        }
    }

    private static Archer? SafeAssignedArcher(UnlockNewRulerStatue statue)
    {
        try { return statue.assignedArcher; }
        catch (Exception) { return null; }
    }

    private static string DescribeArcher(Archer archer)
    {
        try
        {
            return $"{archer.gameObject.name}:available={archer.isAvailable}:x={archer.transform.position.x:0.###}";
        }
        catch (Exception exception)
        {
            return "error:" + exception.GetType().Name;
        }
    }

    private static string DescribeNearby(Payable target, Player? player)
    {
        if (player is null) return "p1-missing";
        try
        {
            var x = target.transform.position.x;
            return string.Join(";", FindPayables()
                .Where(item => InteropAccessor.IsAlive(item) && item.gameObject.activeInHierarchy && item != target)
                .Select(item => new { Item = item, X = item.transform.position.x })
                .Where(item => Math.Abs(item.X - x) <= 4f)
                .OrderBy(item => Math.Abs(item.X - x))
                .Take(6)
                .Select(item =>
                    $"{InteropAccessor.GetNativeTypeName(item.Item)}/{item.Item.gameObject.name}@" +
                    $"{item.X:0.###}:sel={SafeCanSelect(item.Item, player)}:pay={SafeCanPay(item.Item, player)}"));
        }
        catch (Exception exception)
        {
            return "error:" + exception.GetType().Name;
        }
    }

    private static bool SafeCanSelect(Payable payable, Player player)
    {
        try { return payable.CanSelect(player); }
        catch (Exception) { return false; }
    }

    private static bool SafeCanPay(Payable payable, Player player)
    {
        try { return payable.CanPay(player); }
        catch (Exception) { return false; }
    }

    private static void LogPayableVtableDiagnostics()
    {
        if (_loggedVtableDiagnostics) return;
        _loggedVtableDiagnostics = true;
        try
        {
            var klass = IL2CPP.GetIl2CppClass("Assembly-CSharp.dll", string.Empty, "Payable");
            if (klass == IntPtr.Zero)
            {
                RuntimeServices.Log?.LogWarning("[InteractionSelfTest] vtable Payable class not found");
                return;
            }

            var methods = new Dictionary<IntPtr, string>();
            var iterator = IntPtr.Zero;
            IntPtr method;
            while ((method = IL2CPP.il2cpp_class_get_methods(klass, ref iterator)) != IntPtr.Zero)
            {
                var namePointer = Marshal.ReadIntPtr(method, 0x18);
                var name = Marshal.PtrToStringUTF8(namePointer) ?? "?";
                var slot = (ushort)Marshal.ReadInt16(method, 0x50);
                methods[Marshal.ReadIntPtr(method, 0)] = $"{name}#slot={slot}";
                var virtualPointer = Marshal.ReadIntPtr(method, 0x08);
                if (virtualPointer != IntPtr.Zero) methods[virtualPointer] = $"{name}#slot={slot}/virtual";
            }

            for (var slot = 0; slot <= 24; slot++)
            {
                var pointer = Marshal.ReadIntPtr(klass, 0x138 + slot * 0x10);
                methods.TryGetValue(pointer, out var methodName);
                var interesting = slot is 11 or 12 || methodName?.Contains("CanSelect") == true ||
                    methodName?.Contains("CanPay") == true || methodName?.Contains("IsLocked") == true;
                if (interesting)
                    RuntimeServices.Log?.LogInfo(
                        $"[InteractionSelfTest] vtable Payable slot={slot} method={methodName ?? "unknown"} " +
                        $"ptr=0x{pointer.ToInt64():X}");
            }
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[InteractionSelfTest] vtable diagnostics failed: {DescribeException(exception)}");
        }
    }

    private static string DescribePool(GameObject? prefab)
    {
        if (!InteropAccessor.IsAlive(prefab)) return "prefab-null";
        try
        {
            return InteropAccessor.IsAlive(Pool.GetPoolFromPrefabAsset(prefab)) ? "ok" : "missing";
        }
        catch (Exception exception)
        {
            return "error:" + exception.GetType().Name;
        }
    }

    private static int SafeItemCount(PayableShop shop)
    {
        try { return shop.GetItemCount(); }
        catch (Exception) { return -1; }
    }

    private static ItemOfPower.ItemType SafeSelectedItem(ChangeItemOfPowerShop shop)
    {
        try
        {
            var items = shop._allItemsOfPower;
            var index = shop.currentItemIndex;
            return items is not null && index >= 0 && index < items.Count ? items[index] : ItemOfPower.ItemType.None;
        }
        catch (Exception)
        {
            return ItemOfPower.ItemType.None;
        }
    }

    private static int SafeCoins(Player player)
    {
        try { return player.coins; }
        catch (Exception) { return -1; }
    }

    private static int SafeCount<T>(Il2CppSystem.Collections.Generic.List<T>? values)
    {
        try { return values?.Count ?? 0; }
        catch (Exception) { return -1; }
    }

    private static int SafeLength<T>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<T>? values)
        where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
    {
        try { return values?.Length ?? 0; }
        catch (Exception) { return -1; }
    }

    private static string DescribePlayer(Player? player) =>
        player is null
            ? "missing"
            : $"id={player.playerId} model={player.model} x={player.transform.position.x:0.###} coins={SafeCoins(player)}";

    private static string DescribeException(Exception exception) =>
        $"{exception.GetType().Name}:{exception.Message.Replace('\n', ' ').Replace('\r', ' ')}";

    private readonly record struct ProbeResult(bool Available, bool NearSelect, bool CanPay);

    private sealed class ProbeSummary
    {
        internal int ActivePayables;
        internal int P1ActiveUnselectable;
        internal int P1Selectable;
        internal int P1Payable;
        internal int P2Selectable;
        internal int P2Payable;
        internal int P2SelectMismatch;
        internal int StructureDefects;
        internal int Exceptions;
    }
}
