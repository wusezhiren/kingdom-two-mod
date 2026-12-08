using System.Collections;
using System.Reflection;
using HarmonyLib;
using KingdomThreeIslands.Models;

namespace KingdomThreeIslands.Patches;

/// <summary>应用生态覆盖并从当前战役存档同步岛屿位置。</summary>
[HarmonyPatch]
internal static class CampaignPatches
{
    /// <summary>定位真实生态加载方法。</summary>
    private static MethodBase? TargetMethod() => AccessTools.Method(typeof(BiomeHolder), nameof(BiomeHolder.LoadBiome), new[] { typeof(int) });

    /// <summary>按配置覆盖待加载生态索引。</summary>
    private static void Prefix(ref int index)
    {
        var configured = Core.RuntimeServices.Config?.PreferredBiomeIndexOverride.Value ?? -1;
        if (configured >= 0) index = configured;
    }

    /// <summary>加载后同步实际生态及活动战役的访问岛屿数量。</summary>
    private static void Postfix(int index)
    {
        var campaignModel = Core.RuntimeServices.Campaign;
        if (campaignModel is null) return;
        var holder = BiomeHolder.inst;
        if (!Core.InteropAccessor.IsAlive(holder)) return;
        var actualBiome = holder.hostNewBiomeIndex >= 0 ? holder.hostNewBiomeIndex : index;
        var save = FindCampaignSaveData();
        var islandIndex = ReadIslandIndex(save);
        if (islandIndex >= 0)
            campaignModel.Synchronize(save, islandIndex, actualBiome);
    }

    private static CampaignSaveData? FindCampaignSaveData()
    {
        var saveType = typeof(CampaignSaveData);
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try { types = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException exception) { types = exception.Types.Where(type => type is not null).Cast<Type>().ToArray(); }
            catch { continue; }
            foreach (var type in types)
            {
                foreach (var field in AccessTools.GetDeclaredFields(type).Where(field => !field.IsStatic && saveType.IsAssignableFrom(field.FieldType)))
                {
                    foreach (var component in UnityEngine.Object.FindObjectsOfType<UnityEngine.Component>().Where(type.IsInstanceOfType))
                    {
                        if (!Core.InteropAccessor.IsAlive(component)) continue;
                        try
                        {
                            if (field.GetValue(component) is CampaignSaveData save && Core.InteropAccessor.IsAlive(save)) return save;
                        }
                        catch { }
                    }
                }
                foreach (var field in AccessTools.GetDeclaredFields(type).Where(field => field.IsStatic && saveType.IsAssignableFrom(field.FieldType)))
                {
                    try
                    {
                        if (field.GetValue(null) is CampaignSaveData save && Core.InteropAccessor.IsAlive(save)) return save;
                    }
                    catch { }
                }
            }
        }
        return null;
    }

    private static int ReadIslandIndex(CampaignSaveData? save)
    {
        if (!Core.InteropAccessor.IsAlive(save)) return -1;
        var interop = Core.RuntimeServices.Interop;
        if (interop is null) return -1;
        var visits = interop.Read<object?>(save, "visitedIslands", null);
        if (visits is null) return -1;
        var count = CountItems(visits, interop);
        return count <= 0 ? 0 : Math.Clamp(count - 1, 0, CampaignIslandModel.MaxIslandCount - 1);
    }

    private static int CountItems(object? value, Core.InteropAccessor interop)
    {
        if (!Core.InteropAccessor.IsAlive(value)) return 0;
        var count = interop.Read(value, "Count", -1);
        if (count >= 0) return count;
        var length = interop.Read(value, "Length", -1);
        if (length >= 0) return length;
        if (value is not IEnumerable items) return 0;
        var itemCount = 0;
        foreach (var item in items)
            if (item is not null) itemCount++;
        return itemCount;
    }
}

/// <summary>在第三岛城堡初始化和追平等级后解除工坊禁用。</summary>
[HarmonyPatch(typeof(Castle))]
internal static class CastleThirdIslandPatch
{
    /// <summary>获取城堡初始化方法。</summary>
    private static MethodBase? TargetMethod() => AccessTools.Method(typeof(Castle), "Awake");

    /// <summary>第三岛允许顶层工坊。</summary>
    private static void Postfix(Castle __instance)
    {
        if (Core.InteropAccessor.IsAlive(__instance) && Core.RuntimeServices.Campaign?.IsTopTierWorkshopUnlocked == true)
            __instance.noWorkshop = false;
    }
}

/// <summary>在第三岛城堡追平等级后解除工坊禁用。</summary>
[HarmonyPatch(typeof(Castle), nameof(Castle.CatchupToLevel))]
internal static class CastleCatchupPatch
{
    /// <summary>第三岛允许城堡追平后开放工坊。</summary>
    private static void Postfix(Castle __instance, bool includePrevious)
    {
        if (Core.InteropAccessor.IsAlive(__instance) && Core.RuntimeServices.Campaign?.IsTopTierWorkshopUnlocked == true)
            __instance.noWorkshop = false;
    }
}
