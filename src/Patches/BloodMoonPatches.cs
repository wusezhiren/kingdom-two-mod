using HarmonyLib;
using System.Reflection;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine.SceneManagement;

namespace KingdomThreeIslands.Patches;

/// <summary>在每日波次开始点更新三岛血月调度状态。</summary>
[HarmonyPatch(typeof(EnemyManager), nameof(EnemyManager.HandleOnDayStart))]
internal static class BloodMoonDayStartPatch
{
    /// <summary>用配置周期裁决当晚血月并记录调度状态。</summary>
    private static void Prefix(EnemyManager __instance)
    {
        Core.RuntimeServices.MarkGameplayScene(SceneManager.GetActiveScene().handle);
        var config = Core.RuntimeServices.Config;
        var model = Core.RuntimeServices.BloodMoon;
        var campaign = Core.RuntimeServices.Campaign;
        if (config is null || model is null || campaign is null) return;
        CampaignPatches.SyncFromActiveSave();
        var island = campaign.CurrentIslandIndex;
        var director = ResolveDirector(__instance);
        var actualDay = director is null ? 0 : ReadActualDay(director);
        var season = director is null ? SeasonType.Spring : ReadCurrentSeason(director);
        var day = actualDay > 0 ? actualDay : model.AdvanceDay();
        model.Synchronize(day, season);
        if (!campaign.IsClassicCampaign) return;
        var min = island switch { 0 => config.Island1BloodMoonMinDays.Value, 1 => config.Island2BloodMoonMinDays.Value, _ => config.Island3BloodMoonMinDays.Value };
        var max = island switch { 0 => config.Island1BloodMoonMaxDays.Value, 1 => config.Island2BloodMoonMaxDays.Value, _ => config.Island3BloodMoonMaxDays.Value };
        if (model.NextPeriodicBloodMoonDay == 0) model.Schedule(island, day, min, max);
        model.EvaluateDay(island, day, min, max, config.AlwaysRetaliateOnPortalDestroyed.Value);
        ApplyNativeBloodMoonState(__instance, model.TonightMoonType);
    }

    /// <summary>将模型裁决写回原生敌怪调度状态。</summary>
    private static void Postfix(EnemyManager __instance)
    {
        if (Core.RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
        if (Core.RuntimeServices.BloodMoon is { } model)
            ApplyNativeBloodMoonState(__instance, model.TonightMoonType);
    }

    private static Director? ResolveDirector(EnemyManager enemyManager)
    {
        var director = enemyManager.director;
        return InteropAccessor.IsAlive(director)
            ? director
            : UnityEngine.Object.FindObjectsOfType<Director>().FirstOrDefault(InteropAccessor.IsAlive);
    }

    internal static int ReadActualDay(Director director)
    {
        var day = director.TotalDaysInReign;
        if (day > 0) return day;
        day = director.CurrentIslandDays;
        if (day > 0) return day;
        day = director.CurrentDayForSpawning;
        if (day > 0) return day;
        return Math.Max(0, director._lastDayAdded);
    }

    internal static SeasonType ReadCurrentSeason(Director director) =>
        Enum.TryParse<SeasonType>(director.CurrentSeason.ToString(), true, out var season) ? season : SeasonType.Spring;

    private static void ApplyNativeBloodMoonState(EnemyManager manager, BloodMoonType type)
    {
        manager._isRedMoon_k__BackingField = type != BloodMoonType.None;
        if (type == BloodMoonType.Retaliation)
        {
            manager._retaliationsQueued = Math.Max(1, manager._retaliationsQueued);
            manager._retaliationCountdown = 0f;
        }
    }
}

/// <summary>监听传送门死亡与敌怪管理器的拆门回调。</summary>
[HarmonyPatch]
internal static class PortalDestructionPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        var death = AccessTools.Method(typeof(Portal), nameof(Portal.HandleOnDeath));
        if (death is not null) yield return death;
        var destroyed = AccessTools.Method(typeof(EnemyManager), nameof(EnemyManager.PortalDestroyed));
        if (destroyed is not null) yield return destroyed;
    }

    private static void Postfix()
    {
        if (Core.RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
        Core.RuntimeServices.BloodMoon?.NotifyPortalDestroyed();
    }
}
