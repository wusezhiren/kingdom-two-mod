using System.Reflection;
using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine.SceneManagement;
using ShopType = PayableShop.ShopType;

namespace KingdomThreeIslands.Patches;

/// <summary>应用生态覆盖并从当前战役存档同步岛屿位置。</summary>
[HarmonyPatch]
internal static class CampaignPatches
{
    private static Castle? _cachedCastle;
    private static int _cachedCastleSceneHandle = -1;
    private static CampaignSaveData? _activeSave;

    internal static bool IsClassicBiomeActive()
    {
        var holder = BiomeHolder.inst;
        if (!InteropAccessor.IsAlive(holder)) return false;
        var index = holder.hostNewBiomeIndex >= 0 ? holder.hostNewBiomeIndex : holder.BiomeIndex;
        if (index < 0 && CampaignSaveData.current is { } save && InteropAccessor.IsAlive(save)) index = save.BiomeIndex;
        return index == BiomeHolder.OakAndBirchBiomeIndex;
    }

    /// <summary>定位真实生态加载方法。</summary>
    private static MethodBase? TargetMethod() => AccessTools.Method(typeof(BiomeHolder), nameof(BiomeHolder.LoadBiome), new[] { typeof(int) });

    /// <summary>按配置覆盖待加载生态索引。</summary>
    private static void Prefix(ref int index)
    {
        var configured = Core.RuntimeServices.Config?.PreferredBiomeIndexOverride.Value ?? -1;
        if (configured >= 0 && index == BiomeHolder.OakAndBirchBiomeIndex) index = configured;
    }

    /// <summary>加载后同步活动战役的岛屿及生态。</summary>
    private static void Postfix(int index) => SyncFromActiveSave(index);

    /// <summary>从活动存档取得当前岛屿、实际加载的生态及已解锁科技。</summary>
    internal static void SyncFromActiveSave(int fallbackBiomeIndex = -1)
    {
        var campaign = RuntimeServices.Campaign;
        if (campaign is null) return;
        var save = CampaignSaveData.current;
        if (!InteropAccessor.IsAlive(save))
        {
            if (_activeSave is not null || campaign.IsSynchronized || campaign.IsClassicCampaign)
            {
                RuntimeServices.EnemyScaling?.ClearForIslandChange();
                RuntimeServices.EnemyWavePool?.ResetForIslandChange();
                RuntimeServices.Berserkers?.ResetForNewCampaign();
                RuntimeServices.BloodMoon?.ResetRuntimeForNewCampaign();
                _activeSave = null;
                campaign.Synchronize(null, 0, fallbackBiomeIndex);
            }
            return;
        }

        var islandIndex = save.CurrentLand;
        if (islandIndex < 0) islandIndex = save.currentLand;
        islandIndex = Math.Max(0, islandIndex);
        var furthestIsland = Math.Max(islandIndex, save.FurthestUnlockedLand);
        var biomeIndex = -1;
        var holder = BiomeHolder.inst;
        if (InteropAccessor.IsAlive(holder))
        {
            biomeIndex = holder.hostNewBiomeIndex;
            if (biomeIndex < 0) biomeIndex = holder.BiomeIndex;
        }
        if (biomeIndex < 0) biomeIndex = save.BiomeIndex;
        if (biomeIndex < 0) biomeIndex = fallbackBiomeIndex;

        var isClassic = InteropAccessor.IsAlive(holder) && biomeIndex == BiomeHolder.OakAndBirchBiomeIndex;
        if (isClassic)
        {
            var visitedIslands = save.visitedIslands;
            if (InteropAccessor.IsAlive(visitedIslands))
            {
                for (var i = 0; i < visitedIslands.Count && furthestIsland < CampaignIslandModel.MaxIslandCount - 1; i++)
                    furthestIsland = Math.Max(furthestIsland, visitedIslands[i]);
            }
            islandIndex = Math.Clamp(islandIndex, 0, CampaignIslandModel.MaxIslandCount - 1);
            furthestIsland = Math.Clamp(furthestIsland, 0, CampaignIslandModel.MaxIslandCount - 1);
        }

        var campaignChanged = !InteropAccessor.SameNativeObject(_activeSave, save);
        var classicChanged = campaign.IsClassicCampaign != isClassic;
        if (campaignChanged || campaign.CurrentIslandIndex != islandIndex || classicChanged)
        {
            RuntimeServices.EnemyScaling?.ClearForIslandChange();
            RuntimeServices.EnemyWavePool?.ResetForIslandChange();
            RuntimeServices.Berserkers?.ClearSceneRuntimeState();
        }
        if (campaignChanged) RuntimeServices.BloodMoon?.ResetRuntimeForNewCampaign();
        _activeSave = save;
        var techAge = (TechAgeLevel)save.FurthestUnlockedTech;
        campaign.Synchronize(save, islandIndex, biomeIndex, techAge, furthestIsland, isClassic);
        if (isClassic)
            RuntimeServices.Berserkers?.SynchronizeCampaign(FormattableString.Invariant($"{biomeIndex}:{save.realStartDateTime}"),
                islandIndex, save.reign);
        else if (campaignChanged || classicChanged)
            RuntimeServices.Berserkers?.ResetForNewCampaign();
    }

    /// <summary>在原生建筑调度及升级检查前同步主城规则。</summary>
    internal static void ApplyCastleRules(Castle? castle)
    {
        if (!InteropAccessor.IsAlive(castle)) return;
        RegisterActiveCastle(castle!);
        SyncFromActiveSave();
        var campaign = RuntimeServices.Campaign;
        if (campaign is null) return;

        var level = (int)castle!.level;
        campaign.SetCastleLevel(level);
        if (!campaign.IsClassicCampaign) return;
        var stoneTierUnlocked = campaign.CanUnlockStoneTierShops(level);
        if (castle.noWorkshop == stoneTierUnlocked)
        {
            castle.noWorkshop = !stoneTierUnlocked;
            RuntimeServices.Log?.LogInfo(
                $"[CampaignPatches] castle rules level={level} noWorkshop={castle.noWorkshop} tech={campaign.FurthestTechAge}");
        }

        var upgrade = castle._payableUpgrade;
        if (level < 4 || campaign.CanUpgradeCastleFrom(level) || !InteropAccessor.IsAlive(upgrade)) return;
        upgrade.requiresStoneTech = true;
        if (level >= 6) upgrade.requiresIronTech = true;
    }

    internal static void RegisterActiveCastle(Castle castle)
    {
        _cachedCastle = castle;
        _cachedCastleSceneHandle = castle.gameObject.scene.handle;
    }

    internal static Castle? FindActiveCastle(bool allowScan = true)
    {
        var activeSceneHandle = SceneManager.GetActiveScene().handle;
        if (_cachedCastleSceneHandle == activeSceneHandle && InteropAccessor.IsAlive(_cachedCastle))
            return _cachedCastle;
        if (!allowScan) return null;

        var castles = UnityEngine.Object.FindObjectsOfType<Castle>();
        for (var i = 0; i < castles.Length; i++)
        {
            var castle = castles[i];
            if (!InteropAccessor.IsAlive(castle) || castle.gameObject.scene.handle != activeSceneHandle) continue;
            RegisterActiveCastle(castle);
            return castle;
        }
        return null;
    }
}

/// <summary>在存档应用到场景后同步岛屿及生态。</summary>
[HarmonyPatch(typeof(CampaignSaveData), nameof(CampaignSaveData.ApplyToScene))]
internal static class CampaignSaveApplyPatch
{
    private static void Postfix()
    {
        CampaignPatches.SyncFromActiveSave();
        if (InteropAccessor.IsAlive(CampaignSaveData.current))
            RuntimeServices.MarkGameplayScene(SceneManager.GetActiveScene().handle);
    }
}

/// <summary>在主城初始化后同步主城规则。</summary>
[HarmonyPatch(typeof(Castle), "Awake")]
internal static class CastleAwakePatch
{
    private static void Postfix(Castle __instance) => CampaignPatches.ApplyCastleRules(__instance);
}

/// <summary>在主城追平等级前应用规则，并在完成后校准。</summary>
[HarmonyPatch(typeof(Castle), nameof(Castle.CatchupToLevel), typeof(bool))]
internal static class CastleCatchupPatch
{
    private static void Prefix(Castle __instance) => CampaignPatches.ApplyCastleRules(__instance);

    private static void Postfix(Castle __instance)
    {
        CampaignPatches.ApplyCastleRules(__instance);
        ShopPlannerGatePatch.PruneCastleQueue(__instance);
    }
}

/// <summary>在主城重新入队建筑前同步解锁状态。</summary>
[HarmonyPatch(typeof(Castle), nameof(Castle.ReQueueAllBuildings))]
internal static class CastleReQueueBuildingsPatch
{
    private static void Prefix(Castle __instance) => CampaignPatches.ApplyCastleRules(__instance);

    private static void Postfix(Castle __instance) => ShopPlannerGatePatch.PruneCastleQueue(__instance);
}

/// <summary>在扩建城墙和主堡完工后重新校准工坊及商店门控。</summary>
[HarmonyPatch(typeof(Castle), nameof(Castle.UpgradeWallsOrWrecks), typeof(float), typeof(int))]
internal static class CastleWallsUpgradePatch
{
    private static void Postfix(Castle __instance) => CampaignPatches.ApplyCastleRules(__instance);
}

[HarmonyPatch(typeof(Castle), nameof(Castle.HandleOnKeepConstructionComplete))]
internal static class CastleKeepCompletePatch
{
    private static void Postfix(Castle __instance) => CampaignPatches.ApplyCastleRules(__instance);
}

/// <summary>在原生商店规划前清理尚未解锁的石器商店。</summary>
[HarmonyPatch(typeof(ShopPlanner))]
internal static class ShopPlannerGatePatch
{
    private static ShopPlanner? _planner;

    [HarmonyPrefix]
    [HarmonyPatch(nameof(ShopPlanner.OnBorderUpdate))]
    private static void BeforeBorderUpdate(ShopPlanner __instance) => PruneQueue(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(nameof(ShopPlanner.OnLevelLoaded))]
    private static void BeforeLevelLoaded(ShopPlanner __instance) => PruneQueue(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(nameof(ShopPlanner.GetTechAgeForShop), typeof(ShopType))]
    private static void GetTechAgeForShopPostfix(ShopType __0, ref TechnologyAge __result)
    {
        if (!CampaignPatches.IsClassicBiomeActive()) return;
        CampaignPatches.SyncFromActiveSave();
        if (RuntimeServices.Campaign is not { IsClassicCampaign: true }) return;
        if (RuntimeServices.IsIsland1SandboxEnabled && RuntimeServices.Campaign?.CurrentIslandIndex == 0)
        {
            __result = TechnologyAge.None;
            return;
        }
        if (__result < TechnologyAge.Stone && IsStoneTierShop(__0, CampaignPatches.FindActiveCastle()))
            __result = TechnologyAge.Stone;
    }

    internal static void PruneCastleQueue(Castle castle)
    {
        if (!CampaignPatches.IsClassicBiomeActive()) return;
        var scene = castle.gameObject.scene.handle;
        if (!InteropAccessor.IsAlive(_planner) || !_planner!.gameObject.activeInHierarchy ||
            _planner.gameObject.scene.handle != scene)
            _planner = UnityEngine.Object.FindObjectsOfType<ShopPlanner>()
                .FirstOrDefault(planner => planner.gameObject.scene.handle == scene);
        PruneQueue(_planner);
    }

    private static void PruneQueue(ShopPlanner? planner)
    {
        if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(planner)) return;
        _planner = planner;
        var queue = planner!._queuedShopPlacements;
        if (!InteropAccessor.IsAlive(queue)) return;
        CampaignPatches.SyncFromActiveSave();
        if (RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign) return;
        var castle = CampaignPatches.FindActiveCastle();
        // 测试岛已强制解锁铁器科技，商店队列不再按等级裁剪，避免工坊队列被反复移除后无法重建。
        if (RuntimeServices.IsIsland1SandboxEnabled && campaign.CurrentIslandIndex == 0) return;
        var unlocked = campaign.CanUnlockStoneTierShops((int?)castle?.level ?? campaign.CurrentCastleLevel);
        if (unlocked) return;
        var removed = 0;
        for (var i = queue.Count - 1; i >= 0; i--)
        {
            var entry = queue[i];
            if (!InteropAccessor.IsAlive(entry) || !IsStoneTierShop(entry.shopType, castle)) continue;
            queue.RemoveAt(i);
            removed++;
        }
        if (removed > 0)
            RuntimeServices.Log?.LogInfo(
                $"[CampaignPatches] shop prune removed={removed} level={(int?)castle?.level ?? campaign.CurrentCastleLevel}");
    }

    private static bool IsStoneTierShop(ShopType shopType, Castle? activeCastle)
    {
        if (shopType is ShopType.Bow or ShopType.Hammer or ShopType.Scythe or ShopType.Forge) return false;
        if (shopType is ShopType.WorkshopLeft or ShopType.WorkshopRight or ShopType.PikeLeft or ShopType.PikeRight
            or ShopType.Pike_OLDHANDLE or ShopType.NinjaLeft or ShopType.NinjaRight or ShopType.ShopArtisan) return true;

        if (!InteropAccessor.IsAlive(activeCastle)) return false;
        var optionalShopType = activeCastle!.optionalShopType;
        return PayableSidedShop.GetSidedShopType(optionalShopType, Side.Left) == shopType ||
            PayableSidedShop.GetSidedShopType(optionalShopType, Side.Right) == shopType;
    }
}

/// <summary>只对主城自身的付费升级执行等级上限。</summary>
[HarmonyPatch(typeof(PayableUpgrade))]
internal static class CastleUpgradeCapPatch
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(PayableUpgrade.IsLocked))]
    private static void IsLockedPostfix(PayableUpgrade __instance, ref bool __result)
    {
        if (!__result && IsCastleUpgradeCapped(__instance)) __result = true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(PayableUpgrade.CanPay), typeof(Player))]
    private static void CanPayPostfix(PayableUpgrade __instance, ref bool __result)
    {
        if (__result && IsCastleUpgradeCapped(__instance)) __result = false;
    }

    private static bool IsCastleUpgradeCapped(PayableUpgrade upgrade)
    {
        var campaign = RuntimeServices.Campaign;
        if (campaign is not { IsClassicCampaign: true } || !IsControlledCastleUpgrade(upgrade, out var castle)) return false;

        CampaignPatches.SyncFromActiveSave();
        return campaign.IsClassicCampaign && !campaign.CanUpgradeCastleFrom((int)castle!.level);
    }

    private static bool IsControlledCastleUpgrade(PayableUpgrade? upgrade, out Castle? castle)
    {
        castle = null;
        if (!InteropAccessor.IsAlive(upgrade)) return false;

        var activeCastle = CampaignPatches.FindActiveCastle(allowScan: false);
        if (InteropAccessor.IsAlive(activeCastle))
        {
            if (!InteropAccessor.SameNativeObject(activeCastle!._payableUpgrade, upgrade)) return false;
            castle = activeCastle;
            return true;
        }

        // 父级主城也可能包含其他付费升级，因此仍需核对主城自身的升级组件。
        var parent = upgrade!.GetComponentInParent<Castle>();
        if (!InteropAccessor.IsAlive(parent) || !InteropAccessor.SameNativeObject(parent._payableUpgrade, upgrade)) return false;

        CampaignPatches.RegisterActiveCastle(parent);
        castle = parent;
        return true;
    }
}

[HarmonyPatch(typeof(PayableWorkshopBarrel), nameof(PayableWorkshopBarrel.CanPay), typeof(Player))]
internal static class SandboxWorkshopBarrelCanPayPatch
{
    [HarmonyPostfix]
    private static void Postfix(PayableWorkshopBarrel __instance, ref bool __result)
    {
        var campaign = RuntimeServices.Campaign;
        if (!__result || campaign is not { IsClassicCampaign: true, CurrentIslandIndex: 0 } ||
            RuntimeServices.Config?.EnableIsland1Sandbox.Value != true ||
            !InteropAccessor.IsAlive(__instance)) return;

        if (__instance._activeBarrels is { Count: > 0 }) __result = false;
    }
}