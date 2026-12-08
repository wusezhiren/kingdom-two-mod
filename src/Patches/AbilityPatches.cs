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
    /// <summary>覆盖角色能力启用与卸载生命周期。</summary>
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        var enable = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "OnEnable");
        var disable = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "OnDisable");
        var start = RulerPatches.FindOptionalTarget(typeof(RulerAbility), "Start");
        if (start is not null) yield return start;
        if (enable is not null) yield return enable;
        if (disable is not null) yield return disable;
        var miriamStart = RulerPatches.FindOptionalTarget(typeof(MiriamRulerAbility), "Start");
        var zangetsuStart = RulerPatches.FindOptionalTarget(typeof(ZangetsuRulerAbility), "Start");
        if (miriamStart is not null) yield return miriamStart;
        if (zangetsuStart is not null) yield return zangetsuStart;
        var steedEnable = RulerPatches.FindOptionalTarget(typeof(SteedAbility), "Awake");
        var steedDisable = RulerPatches.FindOptionalTarget(typeof(SteedAbility), "OnDisable");
        var steedMode = RulerPatches.FindOptionalTarget(typeof(SteedAbility), "OnSetSteedMode", typeof(SteedMode), typeof(Player));
        var setItem = RulerPatches.FindOptionalTarget(typeof(Rulers.ItemBasedRulerAbility), "SetItem", typeof(ItemOfPower.ItemType));
        if (steedEnable is not null) yield return steedEnable;
        if (steedDisable is not null) yield return steedDisable;
        if (steedMode is not null) yield return steedMode;
        if (setItem is not null) yield return setItem;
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
        var slot = itemAbility is not null ? AbilitySlotType.ArtifactE : AbilitySlotType.CharacterQ;
        if (itemAbility is not null && !InteropAccessor.IsAlive(itemAbility.CurrentItem))
        {
            slots.Unregister(AbilitySlotType.ArtifactE, ability);
            return;
        }
        var nativeName = InteropAccessor.GetNativeTypeName(ability);
        if (itemAbility is not null)
        {
            slots.Register(new GameAbilitySlotHandler(slot, ability, nativeName, ability.cooldown,
                ability.nextActivationTime, ability.CanActivate, ability.Activate, interop));
            return;
        }

        if (!RulerPatches.IsApplyingRuler)
            RuntimeServices.Campaign?.Rulers.TrySyncFromMonarchType(player!.model);
        var displayName = RulerRosterModel.ResolveAbilityDisplayName(nativeName);
        slots.Register(new GameAbilitySlotHandler(slot, ability, nativeName, ability.cooldown,
            ability.nextActivationTime, () => ability.isActiveAndEnabled && ability.CanActivate(), ability.Activate, interop,
            displayName: string.IsNullOrEmpty(displayName) ? "人物" : displayName,
            isActive: ability.CanCancel, canCancel: ability.CanCancel, cancel: ability.CancelRulerAbility));
    }

    internal static Player? ResolveRulerPlayer(RulerAbility ability)
    {
        var player = ability.player;
        if (!InteropAccessor.IsAlive(player)) player = ability.GetComponentInParent<Player>();
        if (!InteropAccessor.IsAlive(player) && ability.TryCast<Rulers.ItemBasedRulerAbility>()?._rider is { } rider &&
            InteropAccessor.IsAlive(rider))
            player = rider.GetComponentInParent<Player>();
        return player;
    }

    private static void BindSteed(SteedAbility ability)
    {
        var player = InteropAccessor.IsAlive(ability._rider)
            ? ability._rider
            : InteropAccessor.IsAlive(ability._steed) ? ability._steed.Rider : null;
        if (!IsPlayerOne(player)) return;
        var slots = RuntimeServices.Abilities;
        var interop = RuntimeServices.Interop;
        if (slots is null || interop is null) return;
        slots.Register(new GameAbilitySlotHandler(AbilitySlotType.SteedW, ability, InteropAccessor.GetNativeTypeName(ability),
            ability._cooldown, ability._nextActivationTime, () => ability.IsAbilityReady, ability.Activate, interop));
    }

    internal static bool IsPlayerOne(Player? player) =>
        InteropAccessor.IsAlive(player) && InteropAccessor.SameNativeObject(FindPlayerOne(), player);

    internal static Player? FindPlayerOne() => UnityEngine.Object.FindObjectsOfType<Player>().Where(InteropAccessor.IsAlive)
        .OrderBy(candidate => candidate.playerId).ThenBy(candidate => candidate.GetInstanceID()).FirstOrDefault();
}
