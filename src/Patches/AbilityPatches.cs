using HarmonyLib;
using KingdomThreeIslands.Models;
using KingdomThreeIslands.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Assets.Scripts.Rulers;

namespace KingdomThreeIslands.Patches;

/// <summary>将本地玩家的角色、坐骑和神器能力绑定到三个快捷槽。</summary>
[HarmonyPatch]
internal static class AbilityPatches
{
    private static readonly HashSet<string> LoggedCooldownRecoveries = new();
    private static Player? _cachedPlayerOne;
    private static Player? _cachedPlayerTwo;
    private static int _playerSceneHandle = -1;
    private static int _splitscreenSceneHandle = -1;
    private static bool _splitscreen;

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

    /// <summary>覆盖能力生命周期、骑乘切换和神器装备路径。</summary>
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

    /// <summary>按生命周期绑定或移除角色能力。</summary>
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
            displayName: string.IsNullOrEmpty(displayName) ? "人物" : displayName,
            isActive: () => CanUseRuler(ability) && ability.CanCancel(),
            canCancel: () => CanUseRuler(ability) && ability.CanCancel(), cancel: ability.CancelRulerAbility));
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
            !(Time.time >= ability.nextActivationTime + (onEnable ? 0f : 1.5f)) ||
            ability.TryCast<Rulers.ItemBasedRulerAbility>() is not null) return;

        try
        {
            if (ability.CanCancel()) return;
        }
        catch (Exception)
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

    /// <summary>根据一号玩家当前的坐骑重新绑定或清空坐骑槽。</summary>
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
            // Unity 为运行时实例分配递减的负编号，优先选择更早出现的本地主玩家。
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
