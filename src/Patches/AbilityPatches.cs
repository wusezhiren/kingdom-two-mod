using HarmonyLib;
using KingdomThreeIslands.Models;
using KingdomThreeIslands.Core;
using UnityEngine;

namespace KingdomThreeIslands.Patches;

/// <summary>将本地玩家的角色、坐骑和神器能力绑定到三个快捷槽。</summary>
[HarmonyPatch]
internal static class AbilityPatches
{
    /// <summary>覆盖角色能力启用与卸载生命周期。</summary>
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        var enable = AccessTools.Method(typeof(RulerAbility), "OnEnable");
        var disable = AccessTools.Method(typeof(RulerAbility), "OnDisable");
        if (enable is not null) yield return enable;
        if (disable is not null) yield return disable;
        var steedEnable = AccessTools.Method(typeof(SteedAbility), "Awake");
        var steedDisable = AccessTools.Method(typeof(SteedAbility), "OnDisable");
        var steedMode = AccessTools.Method(typeof(SteedAbility), "OnSetSteedMode");
        var setItem = AccessTools.Method(typeof(Rulers.ItemBasedRulerAbility), "SetItem");
        if (steedEnable is not null) yield return steedEnable;
        if (steedDisable is not null) yield return steedDisable;
        if (steedMode is not null) yield return steedMode;
        if (setItem is not null) yield return setItem;
    }

    /// <summary>按生命周期绑定或移除角色能力。</summary>
    private static void Postfix(System.Reflection.MethodBase __originalMethod, Component __instance)
    {
        if (__instance is RulerAbility ruler)
        {
            if (__originalMethod.Name == "OnDisable")
            {
                RuntimeServices.Abilities?.Unregister(AbilitySlotType.CharacterQ, ruler);
                RuntimeServices.Abilities?.Unregister(AbilitySlotType.ArtifactE, ruler);
                return;
            }
            BindRuler(ruler);
        }
        else if (__instance is SteedAbility steed)
        {
            if (__originalMethod.Name == "OnDisable") RuntimeServices.Abilities?.Unregister(AbilitySlotType.SteedW, steed);
            else BindSteed(steed);
        }
    }

    private static void BindRuler(RulerAbility ability)
    {
        var player = RuntimeServices.Interop?.Read<Player?>(ability, "_player_k__BackingField", null);
        if (!InteropAccessor.IsAlive(ability) || !IsPlayerOne(player)) return;
        var slots = RuntimeServices.Abilities;
        var interop = RuntimeServices.Interop;
        if (slots is null || interop is null) return;
        var slot = ability is Rulers.ItemBasedRulerAbility ? AbilitySlotType.ArtifactE : AbilitySlotType.CharacterQ;
        if (ability is Rulers.ItemBasedRulerAbility itemAbility &&
            !InteropAccessor.IsAlive(interop.Read<object?>(itemAbility, "CurrentItem", null)))
        {
            slots.Unregister(AbilitySlotType.ArtifactE, ability);
            return;
        }
        var cooldown = interop.Read(ability, "cooldown", 0f);
        var next = ability.nextActivationTime;
        var abilityName = ability.GetType().Name;
        slots.Register(new GameAbilitySlotHandler(slot, ability, abilityName, cooldown, next,
            ability.CanActivate, ability.Activate, interop));
    }

    private static void BindSteed(SteedAbility ability)
    {
        if (!InteropAccessor.IsAlive(ability) || !IsPlayerOne(ability._rider)) return;
        var slots = RuntimeServices.Abilities;
        var interop = RuntimeServices.Interop;
        if (slots is null || interop is null) return;
        var cooldown = interop.Read(ability, "_cooldown", 0f);
        var next = interop.Read(ability, "_nextActivationTime", 0f);
        slots.Register(new GameAbilitySlotHandler(AbilitySlotType.SteedW, ability, ability.GetType().Name,
            cooldown, next, () => ability.IsAbilityReady, ability.Activate, interop));
    }

    private static bool IsPlayerOne(Player? player)
    {
        if (!Core.InteropAccessor.IsAlive(player)) return false;
        var players = UnityEngine.Object.FindObjectsOfType<Player>().Where(Core.InteropAccessor.IsAlive).OrderBy(candidate => candidate.GetInstanceID()).ToArray();
        return players.Length > 0 && ReferenceEquals(players[0], player);
    }
}
