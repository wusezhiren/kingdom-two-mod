using HarmonyLib;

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
        if (campaign is null || !campaign.IsClassicCampaign || scaling is null || config is null) return;
        var multiplier = scaling.GetMultiplier(campaign.CurrentIslandIndex, config.Island3EnemyHpMultiplier.Value);
        if (multiplier <= 1f) return;

        var damageable = __instance.damageable;
        if (!Core.InteropAccessor.IsAlive(damageable) || !damageable.useHitPoints) return;
        if (!scaling.TryMarkScaled(__instance.GetInstanceID())) return;

        int current = damageable.hitPoints;
        int initial = damageable.initialHitPoints;
        var scaledInitial = Math.Max(1, (int)MathF.Round(initial * multiplier));
        var scaledCurrent = current > 0
            ? Math.Clamp((int)MathF.Round(current * multiplier), 1, scaledInitial)
            : scaledInitial;

        // 同时更新初始值和当前值，以兼容两个组件的启用顺序。
        damageable.initialHitPoints = scaledInitial;
        damageable._hitPoints = scaledCurrent;
    }
}
