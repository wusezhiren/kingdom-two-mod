using HarmonyLib;
using UnityEngine;

namespace KingdomThreeIslands.Patches;

/// <summary>仅缩放第三岛已生成敌怪实例的最大及当前生命值。</summary>
[HarmonyPatch(typeof(Enemy), nameof(Enemy.OnEnable))]
internal static class EnemyHealthPatches
{
    /// <summary>在敌怪激活后对其真实生命值组件应用一次倍率。</summary>
    private static void Postfix(Enemy __instance)
    {
        if (!Core.InteropAccessor.IsAlive(__instance)) return;
        var campaign = Core.RuntimeServices.Campaign;
        var scaling = Core.RuntimeServices.EnemyScaling;
        var config = Core.RuntimeServices.Config;
        var interop = Core.RuntimeServices.Interop;
        if (campaign is null || scaling is null || config is null || interop is null) return;
        var instanceId = __instance.GetInstanceID();
        if (!scaling.TryMarkScaled(instanceId)) return;
        var multiplier = scaling.GetMultiplier(campaign.CurrentIslandIndex, config.Island3EnemyHpMultiplier.Value);
        if (multiplier <= 1f) return;

        var damageable = __instance.damageable;
        if (!Core.InteropAccessor.IsAlive(damageable)) return;
        var maximum = ReadNumber(interop, damageable, "maxHealth", "maximumHealth", "_maxHealth", "MaxHealth");
        var current = ReadNumber(interop, damageable, "health", "currentHealth", "_health", "Health");
        if (maximum <= 0f) return;

        var scaledMaximum = maximum * multiplier;
        var scaledCurrent = current > 0f ? Math.Min(current * multiplier, scaledMaximum) : scaledMaximum;
        WriteNumber(interop, damageable, scaledMaximum, "maxHealth", "maximumHealth", "_maxHealth", "MaxHealth");
        WriteNumber(interop, damageable, scaledCurrent, "health", "currentHealth", "_health", "Health");
    }

    private static float ReadNumber(Core.InteropAccessor interop, object target, params string[] names)
    {
        foreach (var name in names)
        {
            var value = interop.Read(target, name, float.NaN);
            if (!float.IsNaN(value)) return value;
            var integer = interop.Read(target, name, int.MinValue);
            if (integer != int.MinValue) return integer;
        }
        return 0f;
    }

    private static void WriteNumber(Core.InteropAccessor interop, object target, float value, params string[] names)
    {
        foreach (var name in names)
            if (interop.Write(target, name, value) || interop.Write(target, name, (int)MathF.Round(value))) return;
    }
}
