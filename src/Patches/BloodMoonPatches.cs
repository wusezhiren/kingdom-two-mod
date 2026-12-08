using HarmonyLib;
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
        var hasDirector = InteropAccessor.IsAlive(director);
        var actualDay = hasDirector ? ReadActualDay(director!) : 0;
        var season = hasDirector ? ReadCurrentSeason(director!) : SeasonType.Spring;
        var day = actualDay > 0 ? actualDay : model.AdvanceDay();
        model.Synchronize(day, season);
        if (!CampaignPatches.IsClassicBiomeActive() || !campaign.IsClassicCampaign) return;
        var min = island switch { 0 => config.Island1BloodMoonMinDays.Value, 1 => config.Island2BloodMoonMinDays.Value, _ => config.Island3BloodMoonMinDays.Value };
        var max = island switch { 0 => config.Island1BloodMoonMaxDays.Value, 1 => config.Island2BloodMoonMaxDays.Value, _ => config.Island3BloodMoonMaxDays.Value };
        if (model.NextPeriodicBloodMoonDay == 0) model.Schedule(island, day, min, max);
        var alreadyTriggeredToday = RuntimeServices.EnemyWavePool?.ConsumeSameDayRetaliationFlag(day) == true;
        var allowRetaliation = config.AlwaysRetaliateOnPortalDestroyed.Value;
        if (!allowRetaliation) model.ConsumePendingRetaliation(false);
        var moon = model.EvaluateDay(island, day, min, max, allowRetaliation);
        if (moon == BloodMoonType.Retaliation)
        {
            // 已有原生队列时只推进倒计时，避免为同一扇门再加一轮。
            __instance._retaliationsQueued = Math.Max(1, __instance._retaliationsQueued);
            __instance._retaliationCountdown = 0f;
        }
        else if (alreadyTriggeredToday)
        {
            model.ConsumePendingRetaliation(true);
        }
        ApplyNativeBloodMoonState(__instance, model.TonightMoonType);
    }

    /// <summary>将模型裁决写回原生敌怪调度状态。</summary>
    private static void Postfix(EnemyManager __instance)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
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
        if (type != BloodMoonType.None) manager._isRedMoon_k__BackingField = true;
    }
}

/// <summary>在敌怪管理器接收拆门事件时登记反扑请求。</summary>
[HarmonyPatch(typeof(EnemyManager), nameof(EnemyManager.PortalDestroyed), typeof(Portal))]
internal static class PortalDestructionPatch
{
    private static void Prefix()
    {
        if (!CampaignPatches.IsClassicBiomeActive() || RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
        // 先登记请求，以便原生回调同步触发反扑时也能消费。
        if (RuntimeServices.Config?.AlwaysRetaliateOnPortalDestroyed.Value == true)
            RuntimeServices.BloodMoon?.NotifyPortalDestroyed();
    }
}
