using HarmonyLib;
using KingdomThreeIslands.Models;
using KingdomThreeIslands.Core;
using UnityEngine;
using Assets.Scripts.Rulers;

namespace KingdomThreeIslands.Patches;

/// <summary>将本地玩家的角色、坐骑和神器能力绑定到三个快捷槽。</summary>
[HarmonyPatch]
internal static class AbilityPatches
{
    /// <summary>覆盖能力生命周期、骑乘切换和神器装备路径。</summary>
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        var awake = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "Awake");
        var enable = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "OnEnable");
        var disable = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "OnDisable");
        if (awake is not null) yield return awake;
        if (enable is not null) yield return enable;
        if (disable is not null) yield return disable;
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
        if (!InteropAccessor.IsAlive(__instance)) return;
        if (__instance.TryCast<RulerAbility>() is { } ruler)
        {
            if (__originalMethod.Name == "OnDisable")
            {
                RuntimeServices.Abilities?.Unregister(AbilitySlotType.CharacterQ, ruler);
                RuntimeServices.Abilities?.Unregister(AbilitySlotType.ArtifactE, ruler);
                return;
            }
            BindRuler(ruler);
        }
        else if (__instance.TryCast<SteedAbility>() is { } steed)
        {
            if (__originalMethod.Name == "OnDisable") RuntimeServices.Abilities?.Unregister(AbilitySlotType.SteedW, steed);
            else BindSteed(steed);
        }
    }

    internal static void BindRuler(RulerAbility ability)
    {
        if (!InteropAccessor.IsAlive(ability)) return;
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
                () => itemAbility.isActiveAndEnabled && itemAbility.CanActivate(), itemAbility.Activate, interop,
                displayName: ArtifactRosterModel.ResolveDisplayName(itemType),
                isActive: () => itemAbility._channelingStarted || itemAbility.CanCancel(),
                canCancel: itemAbility.CanCancel, cancel: itemAbility.CancelRulerAbility));
            if (CampaignPatches.IsClassicBiomeActive()) RuntimeServices.Campaign?.Artifacts.SetActive(itemType);
            return;
        }

        var nativeName = InteropAccessor.GetNativeTypeName(ability);
        var model = player!.model;
        if (CampaignPatches.IsClassicBiomeActive() && RulerRosterModel.Contains(model) &&
            (!ability.isActiveAndEnabled || nativeName != model + "RulerAbility")) return;
        if (!RulerPatches.IsApplyingRuler)
            RuntimeServices.Campaign?.Rulers.TrySyncFromMonarchType(model);
        var displayName = RulerRosterModel.ResolveAbilityDisplayName(nativeName);
        slots.Register(new GameAbilitySlotHandler(AbilitySlotType.CharacterQ, ability, nativeName, ability.cooldown,
            ability.nextActivationTime, () => ability.isActiveAndEnabled && ability.CanActivate(), ability.Activate, interop,
            displayName: string.IsNullOrEmpty(displayName) ? "人物" : displayName,
            isActive: ability.CanCancel, canCancel: ability.CanCancel, cancel: ability.CancelRulerAbility));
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

    internal static bool IsPlayerOne(Player? player) =>
        InteropAccessor.IsAlive(player) && InteropAccessor.SameNativeObject(FindPlayerOne(), player);

    internal static Player? FindPlayerOne() => UnityEngine.Object.FindObjectsOfType<Player>().Where(InteropAccessor.IsAlive)
        .OrderBy(candidate => candidate.playerId).ThenBy(candidate => candidate.GetInstanceID()).FirstOrDefault();
}
