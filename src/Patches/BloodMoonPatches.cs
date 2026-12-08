using HarmonyLib;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using KingdomThreeIslands.Models;

namespace KingdomThreeIslands.Patches;

/// <summary>在每日波次开始点更新三岛血月调度状态。</summary>
[HarmonyPatch(typeof(EnemyManager), nameof(EnemyManager.HandleOnDayStart))]
internal static class BloodMoonDayStartPatch
{
    /// <summary>用配置周期裁决当晚血月并记录调度状态。</summary>
    private static void Prefix(EnemyManager __instance)
    {
        Core.RuntimeServices.IsInGameplay = true;
        var config = Core.RuntimeServices.Config;
        var model = Core.RuntimeServices.BloodMoon;
        var campaign = Core.RuntimeServices.Campaign;
        if (config is null || model is null || campaign is null) return;
        var island = campaign.CurrentIslandIndex;
        var actualDay = ReadActualDay(__instance);
        var season = ReadCurrentSeason(__instance, actualDay);
        var day = actualDay > 0 ? actualDay : model.AdvanceDay();
        model.Synchronize(day, season);
        var min = island switch { 0 => config.Island1BloodMoonMinDays.Value, 1 => config.Island2BloodMoonMinDays.Value, _ => config.Island3BloodMoonMinDays.Value };
        var max = island switch { 0 => config.Island1BloodMoonMaxDays.Value, 1 => config.Island2BloodMoonMaxDays.Value, _ => config.Island3BloodMoonMaxDays.Value };
        if (model.NextPeriodicBloodMoonDay == 0) model.Schedule(island, day, min, max);
        model.EvaluateDay(island, day, min, max, config.AlwaysRetaliateOnPortalDestroyed.Value);
        ApplyNativeBloodMoonState(__instance, model.TonightMoonType);
    }

    /// <summary>将模型裁决写回原生敌怪调度状态。</summary>
    private static void Postfix(EnemyManager __instance)
    {
        if (Core.RuntimeServices.BloodMoon is { } model)
            ApplyNativeBloodMoonState(__instance, model.TonightMoonType);
    }

    private static int ReadActualDay(EnemyManager enemyManager)
    {
        var director = UnityEngine.Object.FindObjectsOfType<Director>().FirstOrDefault(Core.InteropAccessor.IsAlive);
        var data = FindDirectorData(director) ?? FindDirectorData(enemyManager);
        if (data is null) return 0;
        var interop = Core.RuntimeServices.Interop;
        if (interop is null) return 0;
        var day = interop.Read(data, "lastDayAdded", 0);
        if (day > 0) return day;
        return interop.Read(data, "daysInReign", 0);
    }

    private static DirectorData? FindDirectorData(object? owner)
    {
        if (!Core.InteropAccessor.IsAlive(owner)) return null;
        if (owner is DirectorData direct) return direct;
        for (var type = owner!.GetType(); type is not null; type = type.BaseType)
        {
            foreach (var field in AccessTools.GetDeclaredFields(type))
            {
                if (field.FieldType != typeof(DirectorData)) continue;
                try { return field.GetValue(owner) as DirectorData; }
                catch { }
            }
        }
        return null;
    }

    private static SeasonType ReadCurrentSeason(object owner, int day)
    {
        var director = owner as Director ?? UnityEngine.Object.FindObjectsOfType<Director>().FirstOrDefault(Core.InteropAccessor.IsAlive);
        var data = FindDirectorData(director) ?? FindDirectorData(owner);
        if (data is null || !Core.InteropAccessor.IsAlive(data.events)) return SeasonType.Spring;
        var seasonName = "";
        foreach (var item in data.events)
        {
            if (!Core.InteropAccessor.IsAlive(item) || item.startDay > day) continue;
            if (item.type.ToString().Contains("Season", StringComparison.OrdinalIgnoreCase))
                seasonName = item.season.ToString();
        }
        return Enum.TryParse<SeasonType>(seasonName, true, out var season) ? season : SeasonType.Spring;
    }

    private static void ApplyNativeBloodMoonState(EnemyManager manager, BloodMoonType type)
    {
        var data = FindEnemyManagerData(manager);
        if (data is null || Core.RuntimeServices.Interop is not { } interop) return;
        var shouldSpawnMoon = type != BloodMoonType.None;
        interop.Write(data, "isRedMoon", shouldSpawnMoon);
        if (type == BloodMoonType.Retaliation)
        {
            var queued = interop.Read(data, "retaliationsQueued", 0);
            interop.Write(data, "retaliationsQueued", Math.Max(1, queued));
            interop.Write(data, "retaliationCountdown", 0f);
        }
    }

    private static EnemyManagerData? FindEnemyManagerData(object? owner)
    {
        if (!Core.InteropAccessor.IsAlive(owner)) return null;
        for (var type = owner!.GetType(); type is not null; type = type.BaseType)
        {
            foreach (var field in AccessTools.GetDeclaredFields(type))
            {
                if (field.FieldType != typeof(EnemyManagerData)) continue;
                try
                {
                    if (field.GetValue(owner) is EnemyManagerData data && Core.InteropAccessor.IsAlive(data)) return data;
                }
                catch { }
            }
        }
        return null;
    }
}

/// <summary>监听真实传送门的死亡及销毁回调。</summary>
[HarmonyPatch]
internal static class PortalDestructionPatch
{
    /// <summary>从 Interop 类型中定位传送门销毁入口。</summary>
    private static IEnumerable<MethodBase> TargetMethods()
    {
        var methodNames = new HashSet<string>(StringComparer.Ordinal)
        { "OnDestroy", "HandleOnDeath", "OnDeath", "DestroyPortal", "OnPortalDestroyed" };
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception) { types = exception.Types.Where(type => type is not null).Cast<Type>().ToArray(); }
            catch { continue; }
            foreach (var type in types.Where(type => type.Name.Contains("Portal", StringComparison.OrdinalIgnoreCase)))
                foreach (var method in AccessTools.GetDeclaredMethods(type).Where(method => methodNames.Contains(method.Name) && !method.IsAbstract && !method.IsStatic))
                    yield return method;
        }
    }

    /// <summary>将销毁后的门状态记为当晚反扑请求。</summary>
    private static void Postfix(object __instance)
    {
        if (__instance is not Component component || !Core.InteropAccessor.IsAlive(component)) return;
        if (component.gameObject.scene.handle != SceneManager.GetActiveScene().handle) return;
        Core.RuntimeServices.BloodMoon?.NotifyPortalDestroyed();
    }
}
