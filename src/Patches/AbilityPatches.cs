using HarmonyLib;
using KingdomThreeIslands.Models;
using KingdomThreeIslands.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Assets.Scripts.Rulers;

namespace KingdomThreeIslands.Patches;

/// <summary>灏嗘湰鍦扮帺瀹剁殑瑙掕壊銆佸潗楠戝拰绁炲櫒鑳藉姏缁戝畾鍒颁笁涓揩鎹锋Ы銆?/summary>
[HarmonyPatch]
internal static class AbilityPatches
{
    private static readonly HashSet<string> LoggedCooldownRecoveries = new();
    private static readonly Dictionary<int, float> AbilityActivatedAt = new();
    private const float StartupWatchdogSeconds = 3.5f;
    private static Player? _cachedPlayerOne;
    private static Player? _cachedPlayerTwo;
    private static int _playerSceneHandle = -1;
    private static int _splitscreenSceneHandle = -1;
    private static bool _splitscreen;
    private static int _abilityTickScene = -1;
    private static float _nextAbilityTickAt;
    private static string _lastAbilityProbe = string.Empty;

    internal static bool IsCoopTransitioning { get; private set; }
    internal static bool IsSplitscreen => _splitscreen && _splitscreenSceneHandle == SceneManager.GetActiveScene().handle;
    internal static int CoopRevision { get; private set; }

    [HarmonyPatch(typeof(Game), nameof(Game.P2StateChanged), typeof(bool))]
    private static class P2StateChangedPatch
    {
        private static void Prefix(out bool __state)
        {
            __state = IsCoopTransitioning;
            IsCoopTransitioning = true;
        }

        private static void Finalizer(bool __0, bool __state)
        {
            IsCoopTransitioning = __state;
            if (__state) return;
            _cachedPlayerOne = null;
            _splitscreen = __0;
            CoopRevision++;
            try
            {
                _splitscreenSceneHandle = SceneManager.GetActiveScene().handle;
                RefreshPlayerCaches();
                if (!__0) _cachedPlayerTwo = null;
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Game.P2StateChanged", $"Could not refresh local player caches ({exception.GetType().Name}).");
            }
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.SetupAsPlayer), typeof(int))]
    private static class SetupAsPlayerPatch
    {
        private static void Postfix(Player __instance, int __0)
        {
            try
            {
                RefreshPlayerCaches();
                if (__0 == 0)
                {
                    _cachedPlayerOne = __instance;
                    if (InteropAccessor.SameNativeObject(_cachedPlayerTwo, __instance)) _cachedPlayerTwo = null;
                }
                else if (__0 == 1)
                {
                    _cachedPlayerTwo = __instance;
                    if (InteropAccessor.SameNativeObject(_cachedPlayerOne, __instance)) _cachedPlayerOne = null;
                }
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("Player.SetupAsPlayer", $"Could not track the local player ({exception.GetType().Name}).");
            }
        }
    }

    [HarmonyPatch(typeof(RulerAbility), nameof(RulerAbility.Activate))]
    private static class RulerActivateDiagnosticsPatch
    {
        private static void Postfix(RulerAbility __instance)
        {
            try
            {
                var player = ResolveRulerPlayer(__instance);
                if (!IsManagedLocalPlayer(player)) return;
                AbilityActivatedAt[__instance.GetInstanceID()] = Time.realtimeSinceStartup;
                RuntimeServices.Log?.LogInfo(
                    $"[AbilitySelfTest] activated player={(IsPlayerOne(player) ? "P1" : "P2")} " +
                    $"model={player!.model} ability={InteropAccessor.GetNativeTypeName(__instance)} " +
                    $"remaining={Math.Max(0f, __instance.nextActivationTime - Time.timeSinceLevelLoad):0.###} " +
                    $"cdAnimOver={__instance.isCooldownAnimationOver}");
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("RulerAbility.Activate.Diagnostic",
                    $"Could not probe the activated ruler ability ({exception.GetType().Name}).");
            }
        }

        /// <summary>
        /// A freshly switched rider can own an animator that is already disabled. Activate
        /// has normally written the cooldown deadline before triggering the animation, so an
        /// exception here used to leave the ability permanently non-activatable. Repair the
        /// deadline and clear the animation state instead of letting the lockout persist.
        /// </summary>
        private static Exception? Finalizer(RulerAbility __instance, Exception? __exception)
        {
            if (__exception is null) return null;
            try
            {
                var player = ResolveRulerPlayer(__instance);
                RuntimeServices.Log?.LogWarning(
                    $"[AbilitySelfTest] activate failed ability={InteropAccessor.GetNativeTypeName(__instance)} " +
                    $"player={(IsPlayerOne(player) ? "P1" : IsPlayerTwo(player) ? "P2" : "?")} " +
                    $"reason={__exception.GetType().Name}:{__exception.Message}");
                try { __instance.CancelRulerAbility(); } catch (Exception) { }
                __instance.nextActivationTime = 0f;
                __instance.abilityCooldownRoutine = null;
                __instance.isCooldownAnimationOver = true;
            }
            catch (Exception)
            {
            }
            return null;
        }
    }

    /// <summary>瑕嗙洊鑳藉姏鐢熷懡鍛ㄦ湡銆侀獞涔樺垏鎹㈠拰绁炲櫒瑁呭璺緞銆?/summary>
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        var awake = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "Awake");
        var enable = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "OnEnable");
        var disable = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "OnDisable");
        if (awake is not null) yield return awake;
        if (enable is not null) yield return enable;
        if (disable is not null) yield return disable;
        var miriamEnable = RulerPatches.FindOptionalTarget(typeof(MiriamRulerAbility), "OnEnable");
        var gebelEnable = RulerPatches.FindOptionalTarget(typeof(GebelRulerAbility), "OnEnable");
        if (miriamEnable is not null) yield return miriamEnable;
        if (gebelEnable is not null) yield return gebelEnable;
        var miriamStart = RulerPatches.FindOptionalTarget(typeof(MiriamRulerAbility), "Start");
        var zangetsuStart = RulerPatches.FindOptionalTarget(typeof(ZangetsuRulerAbility), "Start");
        var alfredStart = RulerPatches.FindOptionalTarget(typeof(AlfredRulerAbility), "Start");
        if (miriamStart is not null) yield return miriamStart;
        if (zangetsuStart is not null) yield return zangetsuStart;
        if (alfredStart is not null) yield return alfredStart;
        var steedEnable = RulerPatches.FindOptionalTarget(typeof(SteedAbility), "Awake");
        var steedDisable = RulerPatches.FindOptionalTarget(typeof(SteedAbility), "OnDisable");
        var steedMode = RulerPatches.FindOptionalTarget(typeof(SteedAbility), "OnSetSteedMode", typeof(SteedMode), typeof(Player));
        var setItem = RulerPatches.FindOptionalTarget(typeof(Rulers.ItemBasedRulerAbility), "SetItem", typeof(ItemOfPower.ItemType));
        var setItemLocal = RulerPatches.FindOptionalTarget(typeof(Rulers.ItemBasedRulerAbility),
            nameof(Rulers.ItemBasedRulerAbility.SetRulerItemLocal), typeof(ItemOfPower.ItemType));
        var setItemForLoader = RulerPatches.FindOptionalTarget(typeof(Rulers.ItemBasedRulerAbility),
            nameof(Rulers.ItemBasedRulerAbility.SetRulerItemForLoaderPlayer), typeof(ItemOfPower.ItemType), typeof(Color));
        if (steedEnable is not null) yield return steedEnable;
        if (steedDisable is not null) yield return steedDisable;
        if (steedMode is not null) yield return steedMode;
        if (setItem is not null) yield return setItem;
        if (setItemLocal is not null) yield return setItemLocal;
        if (setItemForLoader is not null) yield return setItemForLoader;
    }

    /// <summary>鎸夌敓鍛藉懆鏈熺粦瀹氭垨绉婚櫎瑙掕壊鑳藉姏銆?/summary>
    private static void Postfix(System.Reflection.MethodBase __originalMethod, Component __instance)
    {
        if (IsCoopTransitioning) return;
        try
        {
            BindLifecycleAbility(__originalMethod, __instance);
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("Ability." + __originalMethod.Name, $"Could not update the ability slot ({exception.GetType().Name}).");
        }
    }

    /// <summary>
    /// 绁炲櫒绛夎法鐣岃兘鍔涙病鏈夎嚜甯︾伀鎶婃寕鐐癸紝鍘熺敓 SetupRulerTorch 浼氱┖寮曠敤骞朵腑鏂?OnEnable銆?
    /// 杩欓噷鏀圭粦鐜╁褰撳墠鍧愰獞鐨勭伀鎶婏紱鎵句笉鍒扮伀鎶婃椂鎵嶈烦杩囧垵濮嬪寲锛岄伩鍏嶅崱姝汇€?
    /// </summary>
    [HarmonyPatch(typeof(RulerAbility), "SetupRulerTorch", new[] { typeof(GameObject) })]
    private static class RulerTorchGuardPatch
    {
        [ThreadStatic] private static bool _reroutingTorch;

        private static bool Prefix(RulerAbility __instance, GameObject __0)
        {
            if (InteropAccessor.IsAlive(__0) || _reroutingTorch) return true;

            try
            {
                var owner = ResolveRulerPlayer(__instance);
                var rider = InteropAccessor.IsAlive(owner) ? owner!._activeRider : null;
                var steed = InteropAccessor.IsAlive(owner) ? owner!.steed : null;
                var steedRider = InteropAccessor.IsAlive(steed) ? steed!.activeRider : null;
                var fallback = FindTorch(rider) ?? FindTorch(steedRider);
                var abilityName = InteropAccessor.GetNativeTypeName(__instance);
                var model = InteropAccessor.IsAlive(owner) ? owner!.model.ToString() : "none";
                var riderName = InteropAccessor.IsAlive(rider) ? rider!.gameObject.name : "none";
                if (InteropAccessor.IsAlive(fallback))
                {
                    _reroutingTorch = true;
                    try
                    {
                        __instance.SetupRulerTorch(fallback!);
                    }
                    finally
                    {
                        _reroutingTorch = false;
                    }
                    RuntimeServices.Log?.LogInfo(
                        $"[AbilityPatches] torch rerouted ability={abilityName} model={model} " +
                        $"rider={riderName} torch={fallback!.name}");
                    return false;
                }
                RuntimeServices.Interop?.WarnOnce("RulerAbility.SetupRulerTorch.Null",
                    $"torch unavailable; skipped native setup. ability={abilityName} model={model} " +
                    $"activeRider={riderName} riderTorch=none");
            }
            catch (Exception exception)
            {
                RuntimeServices.Interop?.WarnOnce("RulerAbility.SetupRulerTorch.Null",
                    $"torch unavailable or setup failed; skipped native setup ({exception.GetType().Name}).");
            }
            return false;

            static GameObject? FindTorch(Rider? candidate) =>
                InteropAccessor.IsAlive(candidate) && InteropAccessor.IsAlive(candidate!.torch) ? candidate.torch : null;
        }
    }

    private static void BindLifecycleAbility(System.Reflection.MethodBase method, Component __instance)
    {
        if (!InteropAccessor.IsAlive(__instance)) return;
        if (__instance.TryCast<RulerAbility>() is { } ruler)
        {
            if (method.Name == "OnDisable")
            {
                if (ResolveRulerPlayer(ruler) is { } owner && InteropAccessor.IsAlive(owner) && owner.playerId == 1) return;
                RuntimeServices.Abilities?.Unregister(AbilitySlotType.CharacterQ, ruler);
                RuntimeServices.Abilities?.Unregister(AbilitySlotType.ArtifactE, ruler);
                return;
            }
            var player = ResolveRulerPlayer(ruler);
            var isPlayerOne = IsPlayerOne(player);
            if (method.Name == "OnEnable" && (isPlayerOne || IsPlayerTwo(player)))
                RecoverStuckRulerCooldown(ruler, onEnable: true);
            if (isPlayerOne && (method.Name != "OnEnable" || method.DeclaringType == typeof(RulerAbility)))
                BindRuler(ruler);
        }
        else if (__instance.TryCast<SteedAbility>() is { } steed)
        {
            if (method.Name == "OnDisable") RuntimeServices.Abilities?.Unregister(AbilitySlotType.SteedW, steed);
            else BindSteed(steed);
        }
    }

    internal static void BindRuler(RulerAbility ability)
    {
        if (IsCoopTransitioning || !InteropAccessor.IsAlive(ability)) return;
        var itemAbility = ability.TryCast<Rulers.ItemBasedRulerAbility>();
        var player = ResolveRulerPlayer(ability);
        if (!IsPlayerOne(player)) return;
        var slots = RuntimeServices.Abilities;
        var interop = RuntimeServices.Interop;
        if (slots is null || interop is null) return;
        if (itemAbility is not null)
        {
            var itemType = itemAbility.CurrentItemType;
            if (!InteropAccessor.IsAlive(itemAbility.CurrentItem) || itemType == ItemOfPower.ItemType.None)
            {
                slots.Unregister(AbilitySlotType.ArtifactE, ability);
                return;
            }

            slots.Register(new GameAbilitySlotHandler(AbilitySlotType.ArtifactE, itemAbility,
                InteropAccessor.GetNativeTypeName(itemAbility), itemAbility.cooldown, itemAbility.nextActivationTime,
                () => CanUseRuler(itemAbility) && itemAbility.CanActivate(), itemAbility.Activate, interop,
                displayName: ArtifactRosterModel.ResolveDisplayName(itemType),
                isActive: () => CanUseRuler(itemAbility) && (itemAbility._channelingStarted || itemAbility.CanCancel()),
                canCancel: () => CanUseRuler(itemAbility) && itemAbility.CanCancel(), cancel: itemAbility.CancelRulerAbility));
            if (CampaignPatches.IsClassicBiomeActive()) RuntimeServices.Campaign?.Artifacts.SetActive(itemType);
            return;
        }

        var nativeName = InteropAccessor.GetNativeTypeName(ability);
        if ((nativeName is nameof(MiriamRulerAbility) or nameof(GebelRulerAbility) or nameof(ZangetsuRulerAbility)) &&
            !InteropAccessor.IsAlive(ability.player)) return;
        var model = player!.model;
        if (CampaignPatches.IsClassicBiomeActive() && RulerRosterModel.Contains(model) &&
            (!ability.isActiveAndEnabled || nativeName != model + "RulerAbility")) return;
        if (ability.TryCast<MiriamRulerAbility>() is { } miriam && CampaignPatches.IsClassicBiomeActive())
            ClassicVfxPoolHelper.EnsurePool(miriam.icePillar);
        if (!RulerPatches.IsApplyingRuler)
            RuntimeServices.Campaign?.Rulers.TrySyncFromMonarchType(model);
        var displayName = RulerRosterModel.ResolveAbilityDisplayName(nativeName);
        slots.Register(new GameAbilitySlotHandler(AbilitySlotType.CharacterQ, ability, nativeName, ability.cooldown,
            ability.nextActivationTime, () => CanUseRuler(ability) && ability.CanActivate(), ability.Activate, interop,
            displayName: string.IsNullOrEmpty(displayName) ? "浜虹墿" : displayName,
            isActive: () => CanUseRuler(ability) && ability.CanCancel(),
            canCancel: () => CanUseRuler(ability) && ability.CanCancel(), cancel: ability.CancelRulerAbility));
    }

    /// <summary>
    /// Probe both local rulers every second using the same clock as the native
    /// RulerAbility.Activate implementation. This also repairs a cooldown indicator that
    /// was left waiting after a ruler or mount swap.
    /// </summary>
    internal static void TickLocalAbilities()
    {
        if (!RuntimeServices.IsInGameplay || !CampaignPatches.IsClassicBiomeActive())
        {
            ResetAbilityTick(int.MinValue);
            return;
        }

        var scene = SceneManager.GetActiveScene().handle;
        if (scene != _abilityTickScene) ResetAbilityTick(scene);
        if (Time.unscaledTime < _nextAbilityTickAt) return;
        _nextAbilityTickAt = Time.unscaledTime + 1f;

        var playerOne = FindPlayerOne();
        ProbeRulerAbility("P1", playerOne, FindActiveRulerAbility(playerOne), true);
        var playerTwo = FindPlayerTwo();
        if (playerTwo is not null)
        {
            var ability = RulerPatches.GetPlayerTwoAbility(playerTwo);
            ProbeRulerAbility("P2", playerTwo, ability, true);
        }
    }

    private static RulerAbility? FindActiveRulerAbility(Player? player)
    {
        if (!IsActivePlayer(player)) return null;
        var rider = player!._activeRider;
        if (!InteropAccessor.IsAlive(rider))
        {
            var steed = player.steed;
            rider = InteropAccessor.IsAlive(steed) && InteropAccessor.SameNativeObject(steed!.Rider, player)
                ? steed.activeRider : null;
        }
        if (!InteropAccessor.IsAlive(rider)) return null;
        foreach (var ability in rider!.GetComponentsInChildren<RulerAbility>(true))
        {
            if (!InteropAccessor.IsAlive(ability) || !ability.isActiveAndEnabled ||
                ability.TryCast<Rulers.ItemBasedRulerAbility>() is not null) continue;
            var owner = ResolveRulerPlayer(ability);
            if (!InteropAccessor.SameNativeObject(owner, player)) continue;
            return ability;
        }
        return null;
    }

    private static void ProbeRulerAbility(string label, Player? player, RulerAbility? ability, bool recover)
    {
        if (!IsActivePlayer(player) || !InteropAccessor.IsAlive(ability)) return;
        if (recover)
        {
            RulerPatches.RepairActiveAbility(ability!, player!);
            RecoverStuckRulerCooldown(ability!);
        }
        var active = ability!.isActiveAndEnabled;
        var cooldown = 0f;
        var next = 0f;
        var remaining = 0f;
        var animationOver = false;
        var canActivate = false;
        var canCancel = false;
        var failure = string.Empty;
        try
        {
            cooldown = ability.cooldown;
            next = ability.nextActivationTime;
            remaining = Math.Max(0f, next - Time.timeSinceLevelLoad);
            animationOver = ability.isCooldownAnimationOver;
            canActivate = ability.CanActivate();
            canCancel = ability.CanCancel();
        }
        catch (Exception exception)
        {
            failure = exception.GetType().Name + ":" + exception.Message;
        }

        var name = InteropAccessor.GetNativeTypeName(ability);
        var cooling = remaining > 0.001f;
        var signature = $"{label}|{player!.GetInstanceID()}|{name}|{active}|{animationOver}|{cooling}|{canActivate}|{canCancel}|{failure}";
        if (signature == _lastAbilityProbe) return;
        _lastAbilityProbe = signature;
        RuntimeServices.Log?.LogInfo(
            $"[AbilitySelfTest] player={label} id={player.playerId} model={player.model} ability={name} " +
            $"active={active} cooldown={cooldown:0.###} remaining={remaining:0.###} " +
            $"cdAnimOver={animationOver} canActivate={canActivate} canCancel={canCancel} " +
            $"failure={(string.IsNullOrEmpty(failure) ? "none" : failure)}");
    }

    private static void ResetAbilityTick(int scene)
    {
        _abilityTickScene = scene;
        _nextAbilityTickAt = 0f;
        _lastAbilityProbe = string.Empty;
    }

    private static bool CanUseRuler(RulerAbility ability)
    {
        if (IsCoopTransitioning || !InteropAccessor.IsAlive(ability) || !ability.isActiveAndEnabled ||
            !IsPlayerOne(ResolveRulerPlayer(ability))) return false;
        RecoverStuckRulerCooldown(ability);
        return true;
    }

    internal static void RecoverStuckRulerCooldown(RulerAbility ability, bool onEnable = false)
    {
        if (IsCoopTransitioning || !InteropAccessor.IsAlive(ability) || !ability.isActiveAndEnabled ||
            ability.isCooldownAnimationOver || !CampaignPatches.IsClassicBiomeActive() ||
            ability.TryCast<Rulers.ItemBasedRulerAbility>() is not null) return;

        bool canCancel;
        try
        {
            canCancel = ability.CanCancel();
        }
        catch (Exception)
        {
            return;
        }
        if (!canCancel) return;
        if (onEnable)
        {
            if (Time.timeSinceLevelLoad < ability.nextActivationTime) return;
        }
        else if (!AbilityActivatedAt.TryGetValue(ability.GetInstanceID(), out var activatedAt) ||
                 Time.realtimeSinceStartup - activatedAt < StartupWatchdogSeconds)
        {
            return;
        }

        try
        {
            var routine = ability.abilityCooldownRoutine;
            if (InteropAccessor.IsAlive(routine)) ability.StopCoroutine(routine);
            ability.StopAbilityOnCooldownIndicator();
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("RulerAbility.StopCooldownIndicator",
                $"Could not stop the ruler cooldown indicator ({exception.GetType().Name}).");
        }
        finally
        {
            ability.isCooldownAnimationOver = true;
            ability.abilityCooldownRoutine = null;
        }
        if (ability.TryCast<MiriamRulerAbility>() is { } miriam)
        {
            RestoreAnimator(miriam.animator, miriam.altAnimator, miriam.originalAnimation);
            RestoreAnimator(miriam.torchAnimator, miriam.altTorchAnimator, miriam.originalTorchAnimation);
        }
        var name = InteropAccessor.GetNativeTypeName(ability);
        if (LoggedCooldownRecoveries.Add(name))
            RuntimeServices.Log?.LogInfo($"Ruler cooldown recovered: ability={name}");

        static void RestoreAnimator(Animator? animator, RuntimeAnimatorController? alternate, RuntimeAnimatorController? original)
        {
            if (InteropAccessor.IsAlive(animator) && InteropAccessor.IsAlive(alternate) && InteropAccessor.IsAlive(original) &&
                InteropAccessor.SameNativeObject(animator!.runtimeAnimatorController, alternate))
                animator.runtimeAnimatorController = original;
        }
    }

    internal static Player? ResolveRulerPlayer(RulerAbility ability)
    {
        var player = ability.player;
        if (!InteropAccessor.IsAlive(player)) player = ability.GetComponentInParent<Player>();
        if (InteropAccessor.IsAlive(player)) return player;

        var steed = ability.GetComponentInParent<Steed>(true);
        if (InteropAccessor.IsAlive(steed)) player = steed.Rider;
        if (!InteropAccessor.IsAlive(player) && ability.TryCast<Rulers.ItemBasedRulerAbility>()?._rider is { } rider &&
            InteropAccessor.IsAlive(rider))
        {
            player = rider.GetComponentInParent<Player>();
            if (InteropAccessor.IsAlive(player)) return player;
            steed = rider.GetComponentInParent<Steed>(true);
            if (InteropAccessor.IsAlive(steed)) player = steed.Rider;
        }
        return player;
    }

    private static void BindSteed(SteedAbility ability)
    {
        var slots = RuntimeServices.Abilities;
        if (slots is null) return;
        var player = ResolveSteedPlayer(ability);
        if (!IsPlayerOne(player) || !ability.isActiveAndEnabled)
        {
            slots.Unregister(AbilitySlotType.SteedW, ability);
            return;
        }

        var interop = RuntimeServices.Interop;
        if (interop is null) return;
        var nativeName = ability.GetIl2CppType().Name;
        slots.Register(new GameAbilitySlotHandler(AbilitySlotType.SteedW, ability, nativeName,
            ability._cooldown, ability._nextActivationTime,
            () => InteropAccessor.IsAlive(ability) && ability.isActiveAndEnabled && !ability.IsAutomaticAbility &&
                ability.IsAbilityReady && IsPlayerOne(ResolveSteedPlayer(ability)),
            ability.Activate, interop, displayName: SteedPoolModel.ResolveAbilityDisplayName(nativeName),
            isActive: () => InteropAccessor.IsAlive(ability) && ability.IsAbilityInProgress));
    }

    private static Player? ResolveSteedPlayer(SteedAbility ability)
    {
        var rider = ability._rider;
        if (InteropAccessor.IsAlive(rider)) return rider;
        var steed = ability._steed;
        return InteropAccessor.IsAlive(steed) ? steed.Rider : null;
    }

    /// <summary>鏍规嵁涓€鍙风帺瀹跺綋鍓嶇殑鍧愰獞閲嶆柊缁戝畾鎴栨竻绌哄潗楠戞Ы銆?/summary>
    public static void SyncPlayerOneSteed(Player? player, Steed? steed)
    {
        if (IsCoopTransitioning) return;
        if (IsPlayerOne(player) && InteropAccessor.IsAlive(steed))
        {
            foreach (var ability in steed!.GetComponentsInChildren<SteedAbility>(true))
            {
                if (!InteropAccessor.IsAlive(ability) || !ability.isActiveAndEnabled ||
                    !InteropAccessor.SameNativeObject(ResolveSteedPlayer(ability), player)) continue;
                BindSteed(ability);
                return;
            }
        }

        RuntimeServices.Abilities?.Unregister(AbilitySlotType.SteedW);
    }

    internal static bool IsPlayerOne(Player? player)
    {
        if (IsCoopTransitioning || !IsActivePlayer(player) || player!.playerId > 0) return false;
        RefreshPlayerCaches();
        return !InteropAccessor.SameNativeObject(player, _cachedPlayerTwo) &&
            InteropAccessor.SameNativeObject(FindPlayerOne(), player);
    }

    internal static Player? FindPlayerOne()
    {
        if (IsCoopTransitioning) return null;
        RefreshPlayerCaches();
        if (_cachedPlayerOne is not null) return _cachedPlayerOne;

        Player? best = null;
        foreach (var candidate in UnityEngine.Object.FindObjectsOfType<Player>())
        {
            if (!IsActivePlayer(candidate) || candidate.playerId > 0 ||
                InteropAccessor.SameNativeObject(candidate, _cachedPlayerTwo)) continue;
            // Unity 涓鸿繍琛屾椂瀹炰緥鍒嗛厤閫掑噺鐨勮礋缂栧彿锛屼紭鍏堥€夋嫨鏇存棭鍑虹幇鐨勬湰鍦颁富鐜╁銆?
            if (best is null || (candidate.hasLocalAuthority == best.hasLocalAuthority
                ? candidate.GetInstanceID() > best.GetInstanceID()
                : candidate.hasLocalAuthority)) best = candidate;
        }
        return _cachedPlayerOne = best;
    }

    internal static bool IsPlayerTwo(Player? player) =>
        !IsCoopTransitioning && IsActivePlayer(player) && player!.playerId == 1 &&
        InteropAccessor.SameNativeObject(FindPlayerTwo(), player);

    internal static bool IsManagedLocalPlayer(Player? player) => IsPlayerOne(player) || IsPlayerTwo(player);

    internal static Player? FindPlayerTwo()
    {
        if (IsCoopTransitioning) return null;
        RefreshPlayerCaches();
        if (_cachedPlayerTwo is not null) return _cachedPlayerTwo;

        foreach (var candidate in UnityEngine.Object.FindObjectsOfType<Player>())
        {
            if (IsActivePlayer(candidate) && candidate.playerId == 1 && candidate.hasLocalAuthority)
                return _cachedPlayerTwo = candidate;
        }
        return null;
    }

    private static void RefreshPlayerCaches()
    {
        var sceneHandle = SceneManager.GetActiveScene().handle;
        if (_playerSceneHandle != sceneHandle)
        {
            _playerSceneHandle = sceneHandle;
            _cachedPlayerOne = null;
            _cachedPlayerTwo = null;
        }
        if (!IsActivePlayer(_cachedPlayerOne) || _cachedPlayerOne!.playerId != 0 ||
            InteropAccessor.SameNativeObject(_cachedPlayerOne, _cachedPlayerTwo)) _cachedPlayerOne = null;
        if (!IsActivePlayer(_cachedPlayerTwo) || _cachedPlayerTwo!.playerId != 1) _cachedPlayerTwo = null;
    }

    private static bool IsActivePlayer(Player? player) =>
        InteropAccessor.IsAlive(player) && player!.gameObject.activeInHierarchy;
}
