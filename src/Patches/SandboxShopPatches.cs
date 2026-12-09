using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using KingdomThreeIslands.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using ShopType = PayableShop.ShopType;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// 测试岛神器/君主切换商店：优先注册到原版 ShopPlanner，扩建城墙后由其原生摆放。
/// 已有存档中的独立商店会直接接管，避免重复投放和交互失效。
/// </summary>
internal static class SandboxShopGate
{
    // 原版 ReQueueAllBuildings 在城堡 level >= 2 才排入切换商店；测试岛统一在扩建城墙后出现。
    private const int RequiredCastleLevel = (int)Castle.Level.Castle3;
    private const float TickInterval = 2f;
    private static readonly ShopType[] SupportedShopTypes = { ShopType.ChangeRuler, ShopType.ChangeItem };
    private static readonly Dictionary<ShopType, GameObject> Prefabs = new();
    private static ShopPlanner? _planner;
    private static int _plannerSceneHandle = -1;
    private static float _nextTick;
    private static int _lastLevel = -1;
    private static int _lastBorderSignature = int.MinValue;
    private static readonly HashSet<ShopType> MissingPrefabReported = new();

    internal static bool IsSupported(ShopType type) => Array.IndexOf(SupportedShopTypes, type) >= 0;

    private static ClassicBlockKind KindFor(ShopType type) => type == ShopType.ChangeRuler
        ? ClassicBlockKind.ChangeRulerShop
        : ClassicBlockKind.ChangeItemOfPowerShop;

    internal static void AfterCastleChanged(Castle castle)
    {
        try
        {
            if (!InteropAccessor.IsAlive(castle)) return;
            if (!IsSandboxIsland()) return;

            ClassicBlockInjector.UnlockSandboxTech();
            CampaignPatches.ApplyCastleRules(castle);

            var level = (int)castle.level;
            if (level >= (int)Castle.Level.Castle2) ClassicBlockInjector.RequestCastleRefresh();
            if (level < RequiredCastleLevel) return;
            _lastLevel = level;
            Ensure(level);
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("SandboxShopGate",
                $"[ClassicBlockInjector] shop gate failed ({exception.GetType().Name}).");
        }
    }

    internal static void AfterWallChanged()
    {
        if (!IsSandboxIsland()) return;
        var castle = CampaignPatches.FindActiveCastle();
        if (!InteropAccessor.IsAlive(castle)) return;
        RuntimeServices.Log?.LogInfo(
            $"[ClassicBlockInjector] sandbox wall changed level={(int)castle!.level} required={RequiredCastleLevel}");
        AfterCastleChanged(castle!);
    }

    /// <summary>边界变化通常发生在工人建完围墙后，此时重新评估原生商店队列。</summary>
    internal static void AfterBorderChanged()
    {
        if (!IsSandboxIsland()) return;
        var castle = CampaignPatches.FindActiveCastle();
        if (!InteropAccessor.IsAlive(castle)) return;
        if ((int)castle!.level < (int)Castle.Level.Castle2) return;
        var signature = BorderSignature(castle);
        if (signature == _lastBorderSignature) return;
        _lastBorderSignature = signature;
        RuntimeServices.Log?.LogInfo(
            $"[ClassicBlockInjector] sandbox border changed signature={signature} level={(int)castle.level}");
        ClassicBlockInjector.RequestCastleRefresh();
    }

    /// <summary>以城堡等级和两侧城墙等级生成边界签名，避免每帧重复触发原生重排。</summary>
    private static int BorderSignature(Castle castle)
    {
        var signature = (int)castle.level * 1000;
        foreach (var wall in UnityEngine.Object.FindObjectsOfType<Wall>())
        {
            if (!InteropAccessor.IsAlive(wall) || !wall.gameObject.activeInHierarchy) continue;
            var weight = wall.transform.position.x < 0f ? 7 : 11;
            signature += wall.level * weight;
        }
        return signature;
    }

    /// <summary>持续兜底：模板或规划器晚到时，等下一次边界变化前继续补排。</summary>
    internal static void Tick()
    {
        if (Time.unscaledTime < _nextTick) return;
        _nextTick = Time.unscaledTime + TickInterval;
        if (!IsSandboxIsland()) return;
        var castle = CampaignPatches.FindActiveCastle();
        if (!InteropAccessor.IsAlive(castle)) return;
        CampaignPatches.ApplyCastleRules(castle);
        var level = (int)castle!.level;
        if (level != _lastLevel)
        {
            _lastLevel = level;
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] sandbox shop gate level={level} required={RequiredCastleLevel}");
            if (level >= (int)Castle.Level.Castle2) ClassicBlockInjector.RequestCastleRefresh();
        }
        if (level >= RequiredCastleLevel)
        {
            Ensure(level);
            return;
        }

        // 未到切换商店等级时，仍要冲刷原版已排入的工坊商店，避免队列长期滞留在 Planner 里。
        var planner = FindPlanner();
        if (!InteropAccessor.IsAlive(planner)) return;
        Register(planner!);
        RemoveLegacyShops(planner!);
        FlushQueued(planner);
    }

    private static bool IsSandboxIsland()
    {
        if (!CampaignPatches.IsClassicBiomeActive() || !RuntimeServices.IsIsland1SandboxEnabled) return false;
        CampaignPatches.SyncFromActiveSave();
        return RuntimeServices.Campaign?.CurrentIslandIndex == 0;
    }

    private static void Ensure(int level)
    {
        var planner = FindPlanner();
        if (!InteropAccessor.IsAlive(planner)) return;
        Register(planner!);
        RemoveLegacyShops(planner!);
        AdoptExisting(planner);
        RepairStalePlacedShops(planner);
        EnsureQueued(planner!, ShopType.ChangeRuler, level);
        EnsureQueued(planner!, ShopType.ChangeItem, level);
        FlushQueued(planner);
    }

    private static void EnsureQueued(ShopPlanner planner, ShopType type, int level)
    {
        if (level < RequiredCastleLevel) return;
        if (HasQueuedShop(planner, type)) return;
        if (planner.HasPlacedShop(type) && IsPlacedShopOperational(planner, type)) return;
        ClearPlacedEntry(planner, type);
        if (!InteropAccessor.IsAlive(ResolvePrefab(type)))
        {
            if (!MissingPrefabReported.Add(type)) return;
            RuntimeServices.Log?.LogWarning(
                $"[ClassicBlockInjector] shop prefab pending type={type} castle={level}");
            return;
        }

        MissingPrefabReported.Remove(type);
        planner.QueueNewShopForPlacement(type, new Il2CppSystem.Nullable<Side>());
        RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] shop queued type={type} castle={level}");
    }

    private static bool HasQueuedShop(ShopPlanner planner, ShopType type)
    {
        try
        {
            var queue = planner._queuedShopPlacements;
            if (!InteropAccessor.IsAlive(queue)) return false;
            for (var i = 0; i < queue!.Count; i++)
            {
                var entry = queue[i];
                if (InteropAccessor.IsAlive(entry) && entry.shopType == type) return true;
            }
        }
        catch (Exception)
        {
        }
        return false;
    }

    private static bool IsPlacedShopOperational(ShopPlanner planner, ShopType type)
    {
        try
        {
            var placed = planner._placedShops;
            var index = (int)type;
            if (!InteropAccessor.IsAlive(placed) || index < 0 || index >= placed!.Length) return false;
            var shop = placed[index];
            return InteropAccessor.IsAlive(shop) && shop!.activeInHierarchy &&
                shop.scene.handle == SceneManager.GetActiveScene().handle;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void ClearPlacedEntry(ShopPlanner planner, ShopType type)
    {
        try
        {
            var placed = planner._placedShops;
            var index = (int)type;
            if (InteropAccessor.IsAlive(placed) && index >= 0 && index < placed!.Length)
                placed[index] = null;
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// Native ReQueueAllBuildings skips a shop while its cached _placedShops slot still points
    /// at the object. After wall expansion the old shop can be destroyed or hidden, so clear
    /// those stale slots before letting the native planner rebuild the castle shops.
    /// </summary>
    internal static void RepairStalePlacedShops(ShopPlanner? planner)
    {
        if (!InteropAccessor.IsAlive(planner)) return;
        try
        {
            var placed = planner!._placedShops;
            if (!InteropAccessor.IsAlive(placed)) return;
            var scene = SceneManager.GetActiveScene().handle;
            for (var i = 0; i < placed!.Length; i++)
            {
                var shop = placed[i];
                if (!InteropAccessor.IsAlive(shop))
                {
                    if (shop is not null) placed[i] = null;
                    continue;
                }
                if (shop!.activeInHierarchy && shop.scene.handle == scene) continue;
                RuntimeServices.Log?.LogInfo(
                    $"[ClassicBlockInjector] shop stale index={i} name={ClassicBlockInjector.Ascii(shop.name)} " +
                    $"active={shop.activeInHierarchy} scene={shop.scene.handle}/{scene}");
                placed[i] = null;
                RemoveFromShopList(planner, shop);
            }
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("SandboxShopGate.RepairStalePlacedShops",
                $"[ClassicBlockInjector] shop stale repair failed ({exception.GetType().Name}).");
        }
    }

    private static void RemoveFromShopList(ShopPlanner planner, GameObject shop)
    {
        try
        {
            var shops = planner._shops;
            if (!InteropAccessor.IsAlive(shops)) return;
            for (var i = shops!.Count - 1; i >= 0; i--)
                if (InteropAccessor.SameNativeObject(shops[i], shop)) shops.RemoveAt(i);
        }
        catch (Exception)
        {
        }
    }

    internal static void FlushQueued(ShopPlanner? planner)
    {
        if (!InteropAccessor.IsAlive(planner)) return;
        var queue = planner!._queuedShopPlacements;
        var before = InteropAccessor.IsAlive(queue) ? queue!.Count : -1;
        if (before <= 0) return;
        try
        {
            planner.PlaceQueuedShops();
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("SandboxShopGate.FlushQueued",
                $"[ClassicBlockInjector] shop placement failed ({exception.GetType().Name}).");
            return;
        }

        var after = InteropAccessor.IsAlive(queue) ? queue!.Count : -1;
        var shops = InteropAccessor.IsAlive(planner._shops) ? planner._shops.Count : -1;
        RuntimeServices.Log?.LogInfo(
            $"[ClassicBlockInjector] shop flush queued={before}->{after} shops={shops} " +
            $"rulerPlaced={planner.HasPlacedShop(ShopType.ChangeRuler)} " +
            $"itemPlaced={planner.HasPlacedShop(ShopType.ChangeItem)}");
        DumpQueue(planner, after);
        DumpShops(planner);
    }

    private static void DumpQueue(ShopPlanner planner, int after)
    {
        if (after <= 0) return;
        var queue = planner._queuedShopPlacements;
        if (!InteropAccessor.IsAlive(queue)) return;
        for (var i = 0; i < queue!.Count; i++)
        {
            var entry = queue[i];
            if (!InteropAccessor.IsAlive(entry)) continue;
            var sideText = "?";
            try
            {
                var side = entry.shopSide;
                sideText = side.HasValue ? side.Value.ToString() : "none";
            }
            catch (Exception)
            {
                // 诊断信息失败不影响队列本身。
            }
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] shop queue left index={i} type={entry.shopType} " +
                $"side={sideText} items={entry.numItems}");
        }
    }

    private static void DumpShops(ShopPlanner planner)
    {
        var shops = planner._shops;
        if (!InteropAccessor.IsAlive(shops)) return;
        for (var i = 0; i < shops!.Count; i++)
        {
            var shop = shops[i];
            RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] shop list index={i} {DescribeShop(shop)}");
        }
    }

    /// <summary>输出商店对象的活动状态、场景与父级，便于定位原生放置后消失的问题。</summary>
    internal static string DescribeShop(GameObject? shop)
    {
        if (!InteropAccessor.IsAlive(shop)) return "state=Dead";
        var transform = shop!.transform;
        var scene = shop.scene;
        var renderers = shop.GetComponentsInChildren<Renderer>(true);
        var activeRenderers = 0;
        foreach (var renderer in renderers)
            if (InteropAccessor.IsAlive(renderer) && renderer.gameObject.activeInHierarchy) activeRenderers++;
        var colliders = shop.GetComponentsInChildren<Collider>(true);
        return "name=" + ClassicBlockInjector.Ascii(shop.name) +
               " activeSelf=" + shop.activeSelf +
               " activeInHierarchy=" + shop.activeInHierarchy +
               " scene=" + ClassicBlockInjector.Ascii(scene.name) + "/" + scene.handle + "/" + scene.isLoaded +
               " parent=" + TransformPath(transform.parent) +
               " posX=" + transform.position.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) +
               " renderers=" + renderers.Length + "/" + activeRenderers +
               " colliders=" + colliders.Length;
    }

    private static string TransformPath(Transform? transform)
    {
        var parts = new List<string>();
        for (var node = transform; InteropAccessor.IsAlive(node) && parts.Count < 8; node = node!.parent)
            parts.Add(ClassicBlockInjector.Ascii(node!.name));
        parts.Reverse();
        return parts.Count == 0 ? "root" : string.Join("/", parts);
    }

    /// <summary>原生 CreateShop 完成时确认对象是否真的可见可交互，必要时恢复激活。</summary>
    internal static void OnShopPlaced(ShopType type, GameObject? shop)
    {
        if (!IsSupported(type) || !IsSandboxIsland()) return;
        RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] shop placed type={type} {DescribeShop(shop)}");
        if (!InteropAccessor.IsAlive(shop) || shop!.activeInHierarchy) return;
        if (!shop.activeSelf)
        {
            shop.SetActive(true);
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] shop activated type={type} activeSelf={shop.activeSelf} " +
                $"activeInHierarchy={shop.activeInHierarchy}");
        }
    }

    internal static void Register(ShopPlanner? planner)
    {
        if (!InteropAccessor.IsAlive(planner)) return;
        _planner = planner;
        _plannerSceneHandle = planner!.gameObject.scene.handle;

        var original = planner.shopTypePrefabPairs;
        var local = new Il2CppSystem.Collections.Generic.Dictionary<ShopType, GameObject>();
        if (InteropAccessor.IsAlive(original))
            foreach (var pair in original) local[pair.Key] = pair.Value;

        var added = 0;
        foreach (var type in SupportedShopTypes)
        {
            var prefab = ResolvePrefab(type);
            if (!InteropAccessor.IsAlive(prefab)) continue;
            local[type] = prefab!;
            added++;
        }
        if (added > 0 || InteropAccessor.IsAlive(original)) planner.shopTypePrefabPairs = local;
    }

    internal static GameObject? ResolvePrefab(ShopType type)
    {
        if (!IsSupported(type)) return null;
        if (Prefabs.TryGetValue(type, out var cached) && InteropAccessor.IsAlive(cached)) return cached;

        var kind = KindFor(type);
        var sourceLabel = "native shop prefab";
        var source = ClassicBlockInjector.FindShopPrefab(kind);
        if (!InteropAccessor.IsAlive(source))
        {
            sourceLabel = "level block template";
            var block = ClassicBlockInjector.EnsureTemplate(kind);
            if (InteropAccessor.IsAlive(block)) source = FindShopObject(block!.gameObject, type);
        }
        // 缺失日志由 EnsureQueued 去重输出，这里保持安静以便每帧/定期重试。
        if (!InteropAccessor.IsAlive(source)) return null;

        // 预制品本身保持资源状态，由原版 GetShopPrefab 在放置时 Instantiate，
        // 避免隐藏根下的副本提前 Awake 并把自己注册成已放置商店。
        var prefab = source!;
        EnsureShopTag(prefab, type);
        Prefabs[type] = prefab;
        RuntimeServices.Log?.LogInfo(
            $"[ClassicBlockInjector] shop prefab ready type={type} source={sourceLabel} " +
            $"name={ClassicBlockInjector.Ascii(prefab.name)}");
        return prefab;
    }

    /// <summary>清理旧版本投放到关卡里的独立切换商店，避免阻止原生商店重新生成。</summary>
    private static void RemoveLegacyShops(ShopPlanner planner)
    {
        foreach (var shop in UnityEngine.Object.FindObjectsOfType<ChangeRulerShop>(true))
            RemoveLegacyShop(planner, ShopType.ChangeRuler, shop.gameObject);
        foreach (var shop in UnityEngine.Object.FindObjectsOfType<ChangeItemOfPowerShop>(true))
            RemoveLegacyShop(planner, ShopType.ChangeItem, shop.gameObject);
    }

    private static void RemoveLegacyShop(ShopPlanner planner, ShopType type, GameObject shop)
    {
        if (!InteropAccessor.IsAlive(shop) || !IsLegacyInjectedShop(shop)) return;
        try
        {
            planner.RemoveShop(shop);
        }
        catch (Exception)
        {
            // 旧对象可能尚未注册，直接销毁后让 PayableShop.OnDestroy 自行清理。
        }
        var name = ClassicBlockInjector.Ascii(shop.name);
        UnityEngine.Object.Destroy(shop);
        RuntimeServices.Log?.LogInfo(
            $"[ClassicBlockInjector] shop legacy removed type={type} name={name}");
    }

    private static bool IsLegacyInjectedShop(GameObject shop)
    {
        if (InteropAccessor.IsAlive(shop.GetComponentInParent<LevelBlock>(true))) return true;
        for (var node = shop.transform; InteropAccessor.IsAlive(node); node = node.parent)
        {
            var name = node.gameObject.name;
            if (name.Contains("Shop", StringComparison.Ordinal) && name.Contains("Block", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    internal static void AdoptExisting(ShopPlanner? planner)
    {
        if (!InteropAccessor.IsAlive(planner)) return;
        foreach (var type in SupportedShopTypes)
        {
            if (type == ShopType.ChangeRuler)
            {
                foreach (var shop in UnityEngine.Object.FindObjectsOfType<ChangeRulerShop>())
                    RegisterShopObject(type, shop.gameObject, planner);
            }
            else
            {
                foreach (var shop in UnityEngine.Object.FindObjectsOfType<ChangeItemOfPowerShop>())
                    RegisterShopObject(type, shop.gameObject, planner);
            }
        }
    }

    internal static void RegisterStandalone(ClassicBlockKind kind, GameObject instance)
    {
        if (kind is not (ClassicBlockKind.ChangeRulerShop or ClassicBlockKind.ChangeItemOfPowerShop)) return;
        if (!IsSandboxIsland()) return;
        var type = kind == ClassicBlockKind.ChangeRulerShop ? ShopType.ChangeRuler : ShopType.ChangeItem;
        var shop = FindShopObject(instance, type);
        if (!InteropAccessor.IsAlive(shop)) return;
        RegisterShopObject(type, shop!, FindPlanner());
    }

    internal static ShopPlanner? FindPlanner()
    {
        var sceneHandle = SceneManager.GetActiveScene().handle;
        if (_plannerSceneHandle == sceneHandle && InteropAccessor.IsAlive(_planner)) return _planner;
        _planner = UnityEngine.Object.FindObjectsOfType<ShopPlanner>()
            .FirstOrDefault(planner => InteropAccessor.IsAlive(planner) && planner.gameObject.scene.handle == sceneHandle);
        _plannerSceneHandle = InteropAccessor.IsAlive(_planner) ? sceneHandle : -1;
        return _planner;
    }


    private static GameObject? FindShopObject(GameObject root, ShopType type)
    {
        if (type == ShopType.ChangeRuler)
        {
            var shop = root.GetComponentInChildren<ChangeRulerShop>(true);
            return InteropAccessor.IsAlive(shop) ? shop!.gameObject : null;
        }
        var itemShop = root.GetComponentInChildren<ChangeItemOfPowerShop>(true);
        return InteropAccessor.IsAlive(itemShop) ? itemShop!.gameObject : null;
    }

    private static void RegisterShopObject(ShopType type, GameObject shop, ShopPlanner? planner)
    {
        if (!InteropAccessor.IsAlive(shop) || !InteropAccessor.IsAlive(planner)) return;
        if (IsLegacyInjectedShop(shop)) return;
        try
        {
            EnsureShopTag(shop, type);
            if (planner!.HasPlacedShop(type, shop)) return;
            var registered = planner._shops;
            if (InteropAccessor.IsAlive(registered))
                foreach (var item in registered!)
                    if (InteropAccessor.SameNativeObject(item, shop) ||
                        (InteropAccessor.IsAlive(item) && shop.transform.IsChildOf(item.transform)))
                        return;

            planner.AddShop(shop);
            var shops = InteropAccessor.IsAlive(planner._shops) ? planner._shops.Count : -1;
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] shop adopted type={type} shops={shops} " +
                $"placed={planner.HasPlacedShop(type, shop)} name={ClassicBlockInjector.Ascii(shop.name)}");
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("SandboxShopGate.Register",
                $"[ClassicBlockInjector] shop registration failed ({exception.GetType().Name}).");
        }
    }

    private static void EnsureShopTag(GameObject shop, ShopType type)
    {
        var tag = shop.GetComponent<ShopTag>();
        if (!InteropAccessor.IsAlive(tag)) tag = shop.AddComponent<ShopTag>();
        if (!InteropAccessor.IsAlive(tag)) return;
        try
        {
            tag!.OverrideTag(type);
        }
        catch (Exception)
        {
            tag!.type = type;
        }
    }
}

/// <summary>把切换商店预制品补齐到原版商店规划器。</summary>
[HarmonyPatch(typeof(ShopPlanner))]
internal static class SandboxShopPlannerPatch
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(ShopPlanner.InitializeShopTypePrefabPairs))]
    private static void Initialize(ShopPlanner __instance) => SandboxShopGate.Register(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(nameof(ShopPlanner.GetShopPrefab), typeof(ShopType))]
    private static void Resolve(ShopType __0, ref GameObject __result)
    {
        if (InteropAccessor.IsAlive(__result) || !SandboxShopGate.IsSupported(__0)) return;
        if (SandboxShopGate.ResolvePrefab(__0) is not { } prefab) return;
        __result = UnityEngine.Object.Instantiate(prefab);
        if (InteropAccessor.IsAlive(__result)) __result.SetActive(true);
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(ShopPlanner.IsSidedShopType), typeof(ShopType))]
    private static void IsSided(ShopType __0, ref bool __result)
    {
        if (SandboxShopGate.IsSupported(__0)) __result = false;
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(ShopPlanner.OnLevelLoaded))]
    private static void LevelLoaded(ShopPlanner __instance)
    {
        SandboxShopGate.Register(__instance);
        SandboxShopGate.AdoptExisting(__instance);
    }
}

[HarmonyPatch(typeof(Castle), nameof(Castle.HandleOnKeepConstructionComplete))]
internal static class SandboxShopKeepBuiltPatch
{
    private static void Postfix(Castle __instance) => SandboxShopGate.AfterCastleChanged(__instance);
}

[HarmonyPatch(typeof(Castle), nameof(Castle.CatchupToLevel), typeof(bool))]
internal static class SandboxShopCatchupPatch
{
    private static void Postfix(Castle __instance) => SandboxShopGate.AfterCastleChanged(__instance);
}

[HarmonyPatch(typeof(Castle), nameof(Castle.ReQueueAllBuildings))]
internal static class SandboxShopRequeuePatch
{
    private static void Postfix(Castle __instance) => SandboxShopGate.AfterCastleChanged(__instance);
}

[HarmonyPatch(typeof(Castle), nameof(Castle.UpgradeWallsOrWrecks), typeof(float), typeof(int))]
internal static class SandboxShopWallsUpgradedPatch
{
    private static void Postfix(Castle __instance) => SandboxShopGate.AfterCastleChanged(__instance);
}

/// <summary>玩家在城墙旗上升级城墙后，同样允许切换商店与工坊补排。</summary>
[HarmonyPatch(typeof(Wall), nameof(Wall.HandleOnPayableUpgrade))]
internal static class SandboxShopWallBuiltPatch
{
    private static void Postfix() => SandboxShopGate.AfterWallChanged();
}

[HarmonyPatch(typeof(ShopPlanner), nameof(ShopPlanner.OnBorderUpdate))]
internal static class SandboxShopBorderPatch
{
    private static void Postfix() => SandboxShopGate.AfterBorderChanged();
}

/// <summary>原生放置完成回调：记录并恢复切换商店的可见状态。</summary>
[HarmonyPatch(typeof(ShopPlanner), nameof(ShopPlanner.NotifyShopPlaced))]
internal static class SandboxShopPlacedPatch
{
    private static void Postfix(ShopType __0, GameObject __1) => SandboxShopGate.OnShopPlaced(__0, __1);
}

/// <summary>记录切换商店被销毁的时机，用于判断原生重排是否把刚放置的商店清掉。</summary>
/// <summary>商店发物品前补齐对象池，避免跨生态工具预制体导致空引用。</summary>
[HarmonyPatch(typeof(PayableShop), nameof(PayableShop.CreateItem))]
internal static class SandboxShopCreateItemPoolPatch
{
    private static void Prefix(PayableShop __instance)
    {
        try
        {
            if (!InteropAccessor.IsAlive(__instance)) return;
            var prefab = __instance.itemPrefab;
            if (!InteropAccessor.IsAlive(prefab)) return;
            var shopName = __instance.gameObject.name;
            if (InteropAccessor.IsAlive(Pool.GetPoolFromPrefabAsset(prefab!.gameObject))) return;
            ClassicVfxPoolHelper.EnsurePool(prefab!.gameObject);
            if (!InteropAccessor.IsAlive(Pool.GetPoolFromPrefabAsset(prefab.gameObject)))
                RuntimeServices.Interop?.WarnOnce("PayableShop.CreateItem." + shopName,
                    $"shop={shopName} component={__instance.GetType().Name} itemPrefab={prefab.gameObject.name}");
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("PayableShop.CreateItemPool",
                $"Could not prepare the shop item pool ({exception.GetType().Name}).");
        }
    }
}
[HarmonyPatch(typeof(PayableShop), nameof(PayableShop.OnDestroy))]
internal static class SandboxShopDestroyPatch
{
    private static void Prefix(PayableShop __instance)
    {
        try
        {
            if (!InteropAccessor.IsAlive(__instance)) return;
            var tag = __instance.GetComponent<ShopTag>();
            if (!InteropAccessor.IsAlive(tag) || !SandboxShopGate.IsSupported(tag!.type)) return;
            RuntimeServices.Log?.LogWarning(
                $"[ClassicBlockInjector] shop destroying type={tag.type} " +
                SandboxShopGate.DescribeShop(__instance.gameObject));
        }
        catch (Exception)
        {
            // 诊断失败不能影响原生销毁流程。
        }
    }
}
