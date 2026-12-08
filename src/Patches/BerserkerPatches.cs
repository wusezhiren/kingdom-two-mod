using System.Reflection;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using HermitType = Hermit.HermitType;
using ShopType = PayableShop.ShopType;

namespace KingdomThreeIslands.Patches;

/// <summary>将北欧药水屋、狂战士与火塔接入经典战役的原生流程。</summary>
internal static class BerserkerPatches
{
    private const ShopType PotionShop = ShopType.ShopArtisan;
    private const int BrewPrice = 4;
    private const int MaxBrews = 4;
    private const float UpdateInterval = 0.4f;
    private static readonly Dictionary<int, FireTower> Towers = new();
    private static readonly Dictionary<int, float> NextUnitUpdate = new();
    private static readonly Dictionary<int, Berserker> DamageableUnits = new();
    private static readonly HashSet<int> ReplacingWorkers = new();
    private static readonly Dictionary<int, ConversionAttempt> FatalHits = new();
    private static readonly HermitType[] TowerHermits = { HermitType.Ballista, HermitType.Baker, HermitType.Knight };
    private static GameObject? _templateContainer;
    private static PayableShop? _potionShop;
    private static Berserker? _berserker;
    private static Peasant? _peasant;
    private static LevelBlock? _hermitHouse;
    private static FireTower? _fireTower;
    private static ShopPlanner? _planner;
    private static string? _potionTag;
    private static int _lastPotionSearchFrame = -1;
    private static ConversionAttempt? _workerConversion;
    private static ConversionAttempt? _retirement;
    private static float _restoreAfter = float.PositiveInfinity;

    private static T? CloneTemplate<T>(T? source) where T : Component
    {
        if (!IsPrefab(source)) return null;
        if (!InteropAccessor.IsAlive(_templateContainer))
        {
            _templateContainer = new GameObject("KingdomThreeIslandsBerserkerTemplates");
            _templateContainer.SetActive(false);
            _templateContainer.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_templateContainer);
        }

        var clone = UnityEngine.Object.Instantiate(source!.gameObject, _templateContainer!.transform, false);
        // 隐藏父物体阻止模板初始化，实际放置时克隆体可正常启用。
        clone.name = source.gameObject.name;
        clone.SetActive(true);
        return clone.GetComponent<T>();
    }

    private static Kingdom? GetKingdom() => Managers.InstExists ? Managers.Inst.kingdom : null;

    private static bool IsPrefab(Component? component) =>
        InteropAccessor.IsAlive(component) && !component!.gameObject.scene.IsValid();

    private static BiomeSpecificAssets? GetNorseAssets()
    {
        var holder = BiomeHolder.inst;
        if (!InteropAccessor.IsAlive(holder)) return null;
        var index = BiomeHolder.NorselandsBiomeIndex;
        var biomes = holder.biomeData;
        if (!InteropAccessor.IsAlive(biomes) || index < 0 || index >= biomes.Length) return null;
        var biome = biomes[index];
        return InteropAccessor.IsAlive(biome) ? biome.biomeSpecificAssets : null;
    }

    private static PayableShop? GetPotionShop()
    {
        if (InteropAccessor.IsAlive(_potionShop)) return _potionShop;
        var frame = Time.frameCount;
        if (_lastPotionSearchFrame == frame) return null;
        _lastPotionSearchFrame = frame;
        var assets = GetNorseAssets();
        PayableShop? source = null;
        if (InteropAccessor.IsAlive(assets))
            source = FindShop(assets!.uniqueShopPrefabs) ?? FindShop(assets.uniquePrefabMasterCopies);

        if (source is null)
        {
            var swap = BiomeHolder.inst.GetBiomeSwapDataForIndex(BiomeHolder.NorselandsBiomeIndex);
            if (InteropAccessor.IsAlive(swap) && InteropAccessor.IsAlive(swap.prefabSwapPool))
                foreach (var pair in swap.prefabSwapPool)
                {
                    if (!InteropAccessor.IsAlive(pair)) continue;
                    var prefab = pair.swap;
                    var shop = InteropAccessor.IsAlive(prefab) ? prefab.GetComponentInChildren<PayableShop>(true) : null;
                    if (!IsPotionShopSource(shop)) continue;
                    source = shop;
                    break;
                }
        }

        source ??= Resources.FindObjectsOfTypeAll<PayableShop>().FirstOrDefault(IsPotionShopSource);
        _potionShop = CloneTemplate(source);
        if (!InteropAccessor.IsAlive(_potionShop))
        {
            RuntimeServices.Interop?.WarnOnce("BerserkerPotionShop", "The Norse berserker potion shop prefab is unavailable.");
            return null;
        }
        _potionTag = _potionShop!.itemPrefab.gameObject.tag;
        NormalizePotionShop(_potionShop);
        return _potionShop;

        static PayableShop? FindShop<T>(Il2CppSystem.Collections.Generic.List<T>? prefabs) where T : Component
        {
            if (!InteropAccessor.IsAlive(prefabs)) return null;
            foreach (var prefab in prefabs!)
            {
                var shop = InteropAccessor.IsAlive(prefab) ? prefab.GetComponentInChildren<PayableShop>(true) : null;
                if (IsPotionShopSource(shop) || (prefab is ShopTag { type: PotionShop } && HasPotionTool(shop)))
                    return shop;
            }
            return null;
        }
    }

    private static bool IsPotionShopSource(PayableShop? shop)
    {
        if (!HasPotionTool(shop)) return false;
        return ContainsPotionName(shop!.name) || ContainsPotionName(shop.itemPrefab.name);

        static bool ContainsPotionName(string name) =>
            name.Contains("Berserk", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Artisan", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Potion", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Brew", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasPotionTool(PayableShop? shop) => IsPrefab(shop) &&
        InteropAccessor.IsAlive(shop!.itemPrefab) && InteropAccessor.IsAlive(shop.itemPrefab.TryCast<DroppableTool>()) &&
        !shop.itemPrefab.CompareTag("Untagged");

    private static void NormalizePotionShop(PayableShop shop)
    {
        var tag = shop.GetComponent<ShopTag>();
        if (InteropAccessor.IsAlive(tag) && tag.type != PotionShop) tag.OverrideTag(PotionShop);
        var sided = shop.TryCast<PayableSidedShop>();
        if (!InteropAccessor.IsAlive(sided)) return;
        // 侧向商店本身就是付费组件，保留其序列化数据，仅校准分类。
        sided!.sidedShopType = PotionShop;
        sided.preferKingdomEdge = false;
    }

    private static bool IsPotion(Droppable? item) => InteropAccessor.IsAlive(item) &&
        !string.IsNullOrEmpty(_potionTag) && item!.gameObject.tag == _potionTag;

    private static Berserker? GetBerserkerTemplate() =>
        InteropAccessor.IsAlive(_berserker) ? _berserker :
        _berserker = CloneTemplate(FindPrefab<Berserker>());

    private static Peasant? GetPeasantTemplate() =>
        InteropAccessor.IsAlive(_peasant) ? _peasant :
        _peasant = CloneTemplate(FindPrefab<Peasant>());

    private static FireTower? GetFireTowerTemplate() =>
        InteropAccessor.IsAlive(_fireTower) ? _fireTower :
        _fireTower = CloneTemplate(FindPrefab<FireTower>());

    private static T? FindPrefab<T>() where T : Component
    {
        var assets = GetNorseAssets();
        if (InteropAccessor.IsAlive(assets) && InteropAccessor.IsAlive(assets!.uniquePrefabMasterCopies))
        {
            foreach (var copy in assets.uniquePrefabMasterCopies)
            {
                if (!IsPrefab(copy)) continue;
                var candidate = copy.GetComponent<T>();
                if (IsPrefab(candidate)) return candidate;
            }
        }
        return Resources.FindObjectsOfTypeAll<T>().FirstOrDefault(IsPrefab);
    }

    [HarmonyPatch(typeof(PrefabManager), nameof(PrefabManager.GetPrefabById), typeof(int))]
    private static class PrefabLookupPatch
    {
        private static void Postfix(int __0, ref GameObject __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (InteropAccessor.IsAlive(__result)) return;
            foreach (var prefab in new Component?[] { GetFireTowerTemplate(), GetBerserkerTemplate() })
            {
                if (!InteropAccessor.IsAlive(prefab)) continue;
                var id = prefab!.GetComponent<PrefabID>();
                if (!InteropAccessor.IsAlive(id) || id.prefabID != __0) continue;
                __result = prefab.gameObject;
                return;
            }
        }
    }

    private static void QueuePotionShop(ShopPlanner? planner, Castle? castle)
    {
        if (!InteropAccessor.IsAlive(castle) || !InteropAccessor.IsAlive(planner) ||
            RuntimeServices.Campaign is not { IsClassicCampaign: true } campaign ||
            !campaign.CanUnlockStoneTierShops((int)castle!.level) || GetPotionShop() is null ||
            !InteropAccessor.IsAlive(planner!._placedShops) || !InteropAccessor.IsAlive(planner._queuedShopPlacements) ||
            planner.IsPlacedOrQueued(PotionShop)) return;
        planner.QueueNewShopForPlacement(PotionShop, new Il2CppSystem.Nullable<Side>());
    }

    [HarmonyPatch(typeof(ShopPlanner))]
    private static class PotionShopPlannerPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(ShopPlanner.InitializeShopTypePrefabPairs))]
        private static void Register(ShopPlanner __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            _planner = __instance;
            if (GetPotionShop() is not { } shop) return;
            var original = __instance.shopTypePrefabPairs;
            var local = new Il2CppSystem.Collections.Generic.Dictionary<ShopType, GameObject>();
            if (InteropAccessor.IsAlive(original))
                foreach (var pair in original) local[pair.Key] = pair.Value;
            local[PotionShop] = shop.gameObject;
            __instance.shopTypePrefabPairs = local;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ShopPlanner.GetShopPrefab), typeof(ShopType))]
        private static void Resolve(ShopType __0, ref GameObject __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (__0 == PotionShop && GetPotionShop() is { } shop) __result = shop.gameObject;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ShopPlanner.IsSidedShopType), typeof(ShopType))]
        private static void IsSided(ShopType __0, ref bool __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (__0 == PotionShop) __result = false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ShopPlanner.OnBorderUpdate))]
        private static void BorderUpdate(ShopPlanner __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            LevelLoaded(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ShopPlanner.OnLevelLoaded))]
        private static void LevelLoaded(ShopPlanner __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            _planner = __instance;
            CampaignPatches.SyncFromActiveSave();
            QueuePotionShop(__instance, CampaignPatches.FindActiveCastle());
        }
    }

    [HarmonyPatch(typeof(Castle))]
    private static class PotionShopCastlePatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Castle.CatchupToLevel), typeof(bool))]
        private static void Catchup(Castle __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            ReQueue(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Castle.ReQueueAllBuildings))]
        private static void ReQueue(Castle __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            var scene = __instance.gameObject.scene.handle;
            if (!InteropAccessor.IsAlive(_planner) || _planner!.gameObject.scene.handle != scene)
                _planner = UnityEngine.Object.FindObjectsOfType<ShopPlanner>()
                    .FirstOrDefault(planner => planner.gameObject.scene.handle == scene);
            QueuePotionShop(_planner, __instance);
        }
    }

    [HarmonyPatch(typeof(PayableSidedShop))]
    private static class PotionShopSidedPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PayableSidedShop), nameof(PayableSidedShop.Awake));
            yield return AccessTools.Method(typeof(PayableSidedShop), nameof(PayableSidedShop.OverrideSide), new[] { typeof(Side) });
        }

        private static void Postfix(PayableSidedShop __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (IsPotion(__instance.itemPrefab)) NormalizePotionShop(__instance);
        }
    }

    [HarmonyPatch(typeof(Worker))]
    private static class PotionWorkerPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Worker.OnEnable))]
        private static void Enable(Worker __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (!__instance.gameObject.scene.IsValid() || GetPotionShop() is null) return;
            var tools = __instance._toolsToPickup;
            var length = InteropAccessor.IsAlive(tools) ? tools.Length : 0;
            for (var i = 0; i < length; i++)
                if (tools[i] == _potionTag) return;
            var copy = new Il2CppStringArray(length + 1);
            for (var i = 0; i < length; i++) copy[i] = tools[i];
            copy[length] = _potionTag;
            __instance._toolsToPickup = copy;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Worker.CanPickupDroppable), typeof(Droppable))]
        private static void CanPickup(Worker __instance, Droppable __0, ref bool __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (IsPotion(__0)) __result &= __instance.IsAvailable();
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(Worker.TryPickupBerserkerTool), typeof(DroppableTool))]
        private static bool BeginConversion(Worker __instance, DroppableTool __0, out ConversionAttempt? __state)
        {
            if (!CampaignPatches.IsClassicBiomeActive())
            {
                __state = null;
                return true;
            }
            __state = null;
            if (!IsPotion(__0)) return true;
            if (ReplacingWorkers.Contains(__instance.GetInstanceID()) || _workerConversion?.Id == __instance.GetInstanceID() ||
                !__instance.IsAvailable() || __0.IsFake())
                return false;
            __state = _workerConversion = new ConversionAttempt(__instance, _workerConversion);
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Worker.TryPickupBerserkerTool), typeof(DroppableTool))]
        private static void FinishConversion(Worker __instance, DroppableTool __0, ConversionAttempt? __state, ref bool __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (__state is null || __state.ReplacementFound) return;
            if (!__result && InteropAccessor.IsAlive(__0) && !__0.pickedUp &&
                (__0.IsFake() || (__0.transform.position - __state.Position).sqrMagnitude > 1.6f * 1.6f)) return;
            if (GetBerserkerTemplate() is not { } template)
            {
                RuntimeServices.Interop?.WarnOnce("BerserkerPrefab", "The Norse berserker prefab is unavailable.");
                return;
            }

            var unit = UnityEngine.Object.Instantiate(template, __state.Position, __state.Rotation);
            unit.SetSide(__state.Side);
            if (InteropAccessor.IsAlive(__0) && !__0.pickedUp)
            {
                __0.ForcePickupNotification();
                __0.pickedUp = true;
                UnityEngine.Object.Destroy(__0.gameObject);
            }
            if (InteropAccessor.IsAlive(__instance))
            {
                ReplacingWorkers.Add(__instance.GetInstanceID());
                UnityEngine.Object.Destroy(__instance.gameObject);
            }
            __result = true;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(nameof(Worker.TryPickupBerserkerTool), typeof(DroppableTool))]
        private static Exception? EndConversion(ConversionAttempt? __state, Exception? __exception)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return __exception;
            if (__state is not null) _workerConversion = __state.Parent;
            return __exception;
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Worker.OnDestroy))]
        private static void Destroyed(Worker __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            ReplacingWorkers.Remove(__instance.GetInstanceID());
        }
    }

    [HarmonyPatch(typeof(LevelLayout), nameof(LevelLayout.Generate), typeof(LevelConfig))]
    private static class FireHermitLayoutPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(LevelLayout __instance, LevelConfig __0)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            CampaignPatches.SyncFromActiveSave();
            var island = SteedPoolLayoutPatch.ResolveIslandIndex(__0);
            var model = RuntimeServices.Berserkers;
            if (island is not (1 or 2) || model is null || !InteropAccessor.IsAlive(__instance.layout)) return;
            var save = CampaignSaveData.current;
            if (island == 1 && model.HermitIsland == 2) return;
            if (island == 2)
            {
                if (!InteropAccessor.IsAlive(save) || model.HermitIsland == 1 || !InteropAccessor.IsAlive(save.hermitStatuses) ||
                    save.hermitStatuses.Length <= (int)HermitType.Fire) return;
                var status = save.GetHermitStatus(HermitType.Fire);
                if (status.position != Hermit.HermitPosition.GemLocked || status.land == 1 ||
                    IslandSaveContainsFireHermit(save.GetIsland(1))) return;
            }

            foreach (var placed in __instance.layout)
            {
                if (!InteropAccessor.IsAlive(placed) || !IsFireHouse(placed.block)) continue;
                model.RecordHermitPlacement(island);
                return;
            }

            if (GetHermitHouse() is not { } house) return;
            var blocks = new Il2CppSystem.Collections.Generic.List<LevelBlock>();
            if (InteropAccessor.IsAlive(__instance.blocks))
                foreach (var block in __instance.blocks) blocks.Add(block);
            if (!Enumerable.Range(0, blocks.Count).Any(index => InteropAccessor.SameNativeObject(blocks[index], house)))
                blocks.Add(house);
            __instance.blocks = blocks;

            if (TryPlace(LevelBlockSide.Right) || TryPlace(LevelBlockSide.Left))
                model.RecordHermitPlacement(island);
            else
                RuntimeServices.Interop?.WarnOnce("FireHermitLayout", "Could not place the berserker hermit house on either side.");

            bool TryPlace(LevelBlockSide side)
            {
                var count = __instance.layout.Count;
                try
                {
                    __instance.AddBlock(__0, house, false, new Il2CppSystem.Nullable<LevelBlockSide>(side));
                }
                catch (Exception exception)
                {
                    RuntimeServices.Interop?.WarnOnce("FireHermitLayout." + side, exception.Message);
                }
                return __instance.layout.Count > count;
            }
        }
    }

    private static bool IslandSaveContainsFireHermit(IslandSaveData? island)
    {
        if (!InteropAccessor.IsAlive(island) || !InteropAccessor.IsAlive(island!.objects)) return false;
        var tag = Hermit.GetHermitTag(HermitType.Fire);
        if (string.IsNullOrEmpty(tag)) return false;
        foreach (var entry in island.objects)
        {
            if (!InteropAccessor.IsAlive(entry)) continue;
            if (entry.name?.Contains(tag, StringComparison.OrdinalIgnoreCase) == true ||
                entry.prefabPath?.Contains(tag, StringComparison.OrdinalIgnoreCase) == true) return true;
        }
        return false;
    }

    private static bool IsFireHouse(LevelBlock? block) => InteropAccessor.IsAlive(block) &&
        (block!.groupOne == LevelBlockGroup.HermitHouseFire || block.groupTwo == LevelBlockGroup.HermitHouseFire ||
         block.groupThree == LevelBlockGroup.HermitHouseFire);

    private static LevelBlock? GetHermitHouse()
    {
        if (InteropAccessor.IsAlive(_hermitHouse)) return _hermitHouse;
        _hermitHouse = CloneTemplate(Resources.FindObjectsOfTypeAll<LevelBlock>()
            .FirstOrDefault(block => IsPrefab(block) && IsFireHouse(block)));
        if (!InteropAccessor.IsAlive(_hermitHouse))
        {
            RuntimeServices.Interop?.WarnOnce("FireHermitPrefab", "The Norse fire hermit house prefab is unavailable.");
            return null;
        }

        var house = _hermitHouse!;
        house.ComputeDimensions();
        const float scale = 0.8f;
        var scaled = new HashSet<int>();
        foreach (var renderer in house.GetComponentsInChildren<Renderer>(true))
        {
            var node = renderer.transform;
            if (InteropAccessor.SameNativeObject(node, house.transform) || node.childCount != 0 ||
                InteropAccessor.IsAlive(node.GetComponent<Collider2D>()) || InteropAccessor.IsAlive(node.GetComponent<Collider>()) ||
                InteropAccessor.IsAlive(node.GetComponent<Payable>()) || !scaled.Add(node.GetInstanceID())) continue;
            node.localScale = Vector3.Scale(node.localScale, new Vector3(scale, scale, 1f));
        }
        house._left *= scale;
        house._right *= scale;
        house._width = Mathf.Max(2, Mathf.RoundToInt(house._width * scale));
        house._dimensionsComputed = true;
        return house;
    }

    [HarmonyPatch(typeof(PayableUpgrade), nameof(PayableUpgrade.Awake))]
    private static class TowerUpgradePatch
    {
        private static void Postfix(PayableUpgrade __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (!__instance.gameObject.scene.IsValid() || !InteropAccessor.IsAlive(__instance.GetComponent<Tower>())) return;
            var upgrades = __instance.passengerUpgrades;
            if (!InteropAccessor.IsAlive(upgrades) || upgrades.Length == 0) return;
            var fireTag = Hermit.GetHermitTag(HermitType.Fire);
            var hasTowerHermit = false;
            foreach (var upgrade in upgrades)
            {
                if (!InteropAccessor.IsAlive(upgrade)) continue;
                if (upgrade.tag == fireTag) return;
                hasTowerHermit |= TowerHermits.Any(type => Hermit.GetHermitTag(type) == upgrade.tag);
            }
            if (!hasTowerHermit || GetFireTowerTemplate() is not { } tower) return;

            var copy = new Il2CppReferenceArray<RequireTagUpgrade>(upgrades.Length + 1);
            for (var i = 0; i < upgrades.Length; i++) copy[i] = upgrades[i];
            copy[upgrades.Length] = new RequireTagUpgrade { tag = fireTag, prefab = tower.gameObject };
            __instance.passengerUpgrades = copy;
        }
    }

    private static int BrewCapacity(FireTower tower) => Math.Clamp(tower._maxFireJars, 0, MaxBrews);

    private static void SyncTower(FireTower tower)
    {
        var id = tower.GetInstanceID();
        Towers[id] = tower;
        RuntimeServices.Berserkers?.SyncFromTowerSave(id, Mathf.Clamp(tower._fireJarsActiveNum, 0, BrewCapacity(tower)));
    }

    [HarmonyPatch(typeof(FireTower))]
    private static class FireTowerPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(FireTower.Awake))]
        private static void Awake(FireTower __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            Initialize(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(FireTower.Start))]
        private static void Start(FireTower __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            Initialize(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(FireTower.ApplyData), typeof(Il2CppSystem.Object))]
        private static void ApplyData(FireTower __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            SyncTower(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(FireTower.RecvJarsNum))]
        private static void ReceiveJars(FireTower __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            SyncTower(__instance);
        }

        private static void Initialize(FireTower __instance)
        {
            if (!__instance.gameObject.scene.IsValid()) return;
            var payable = __instance._payableComponent;
            if (InteropAccessor.IsAlive(payable) && (payable.Price != BrewPrice || payable.Currency != CurrencyType.Coins))
                payable.UpdateCurrency(CurrencyType.Coins, BrewPrice);
            SyncTower(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(FireTower.OnDisable))]
        private static void OnDisable(FireTower __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            var id = __instance.GetInstanceID();
            Towers.Remove(id);
            RuntimeServices.Berserkers?.SyncFromTowerSave(id, 0);
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(FireTower.OnJobFinish), typeof(Worker))]
        private static bool DisableJobFinish(ref bool __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return true;
            __result = false;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(FireTower.JobAvailable))]
        private static bool DisableLoading(ref bool __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return true;
            __result = false;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(FireTower.SeekTarget))]
        private static bool DisableTargeting()
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return true;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(FireTower.Fire))]
        private static bool DisableAttack()
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return true;
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(FireTower.SeekTargetRoutine))]
        private static bool DisableTargetingRoutine(ref Il2CppSystem.Collections.IEnumerator __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return true;
            __result = EmptyRoutine().WrapToIl2Cpp();
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(FireTower.FireRoutine))]
        private static bool DisableRoutine(ref Il2CppSystem.Collections.IEnumerator __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return true;
            __result = EmptyRoutine().WrapToIl2Cpp();
            return false;
        }

        private static System.Collections.IEnumerator EmptyRoutine() { yield break; }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(FireTower.CanPay), typeof(Player))]
        private static void CanPay(FireTower __instance, ref bool __result)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (__result) __result = CanBrew(__instance);
        }

        [HarmonyPrefix]
        [HarmonyPatch(nameof(FireTower.OnPayHandler), typeof(Player))]
        private static bool OnPaid(FireTower __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return true;
            // 金币由原版支付组件扣除，这里只更新支付完成后的库存。
            if (RuntimeServices.Berserkers is { } model && __instance._fireJarsActiveNum < BrewCapacity(__instance))
            {
                SyncTower(__instance);
                model.RegisterTowerPotion(__instance.GetInstanceID(), 1);
                __instance._fireJarsActiveNum++;
                __instance.UpdateStoredFireJars();
                __instance.SendJarsNum();
            }
            return false;
        }

        private static bool CanBrew(FireTower tower)
        {
            var kingdom = GetKingdom();
            if (RuntimeServices.Berserkers is not { } model || !InteropAccessor.IsAlive(kingdom) ||
                tower._fireJarsActiveNum >= BrewCapacity(tower) || !InteropAccessor.IsAlive(kingdom!.Berserkers)) return false;
            foreach (var unit in kingdom.Berserkers)
                if (IsLivingUnit(unit, tower.gameObject.scene.handle) && !model.IsGreataxe(unit.GetInstanceID())) return true;
            return false;
        }
    }

    [HarmonyPatch(typeof(CampaignSaveData), nameof(CampaignSaveData.ApplyToScene))]
    private static class RestoreAfterLoadPatch
    {
        private static void Prefix()
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            RuntimeServices.Berserkers?.ClearSceneRuntimeState();
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix()
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            CampaignPatches.SyncFromActiveSave();
            _restoreAfter = Time.time + UpdateInterval;
            ResyncTowers();
            var scene = SceneManager.GetActiveScene().handle;
            foreach (var (id, unit) in DamageableUnits.ToArray())
            {
                if (IsLivingUnit(unit, scene)) continue;
                DamageableUnits.Remove(id);
                if (InteropAccessor.IsAlive(unit)) NextUnitUpdate.Remove(unit.GetInstanceID());
            }
            if (Managers.InstExists)
                Managers.Inst.RunStaticRoutine(RestoreAfterLoad(scene, CampaignSaveData.current).WrapToIl2Cpp());
        }

        private static System.Collections.IEnumerator RestoreAfterLoad(int scene, CampaignSaveData save)
        {
            yield return new WaitForSeconds(UpdateInterval);
            while (CampaignPatches.IsClassicBiomeActive() && RuntimeServices.GameplaySceneHandle == scene &&
                InteropAccessor.SameNativeObject(save, CampaignSaveData.current) &&
                RuntimeServices.Berserkers is { NeedsRestore: true } model)
            {
                if (TryRestore(model, scene)) yield break;
                yield return null;
            }
        }
    }

    [HarmonyPatch(typeof(CampaignSaveData), nameof(CampaignSaveData.StartNewReign))]
    private static class ResetAfterLossPatch
    {
        private static void Postfix()
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            CampaignPatches.SyncFromActiveSave();
        }
    }

    private static void ResyncTowers()
    {
        var scene = SceneManager.GetActiveScene().handle;
        foreach (var (id, tower) in Towers.ToArray())
        {
            if (InteropAccessor.IsAlive(tower) && tower.isActiveAndEnabled && tower.gameObject.scene.handle == scene)
                SyncTower(tower);
            else
                Towers.Remove(id);
        }
    }

    private static bool TryRestore(BerserkerModel model, int scene)
    {
        if (Time.time < _restoreAfter || IslandSaveData.poppingObjectsToScene ||
            SceneManager.GetActiveScene().handle != scene) return false;
        ResyncTowers();
        return model.TryRestoreIslandGreataxes(UnityEngine.Object.FindObjectsOfType<Berserker>()
            .Where(unit => IsLivingUnit(unit, scene)));
    }

    private static bool IsLivingUnit(Berserker? unit, int scene) => InteropAccessor.IsAlive(unit) &&
        unit!.isActiveAndEnabled && unit.gameObject.scene.handle == scene &&
        InteropAccessor.IsAlive(unit.damageable) && !unit.damageable.isDead;

    [HarmonyPatch(typeof(Berserker))]
    private static class BerserkerUnitPatch
    {
        [HarmonyPostfix]
        [HarmonyPatch(nameof(Berserker.OnEnable))]
        private static void Enabled(Berserker __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (InteropAccessor.IsAlive(__instance.damageable))
                DamageableUnits[__instance.damageable.GetInstanceID()] = __instance;
            _workerConversion?.Observe(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Berserker.OnDisable))]
        private static void Disabled(Berserker __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            var id = __instance.GetInstanceID();
            RuntimeServices.Berserkers?.ReleaseClaim(id);
            if (InteropAccessor.IsAlive(__instance.damageable))
                DamageableUnits.Remove(__instance.damageable.GetInstanceID());
            NextUnitUpdate.Remove(id);
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(Berserker.Update))]
        private static void Update(Berserker __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (RuntimeServices.Berserkers is not { } model || !RuntimeServices.IsInGameplay ||
                (!model.NeedsRestore && !model.HasPendingPotions)) return;
            var id = __instance.GetInstanceID();
            var now = Time.time;
            if (NextUnitUpdate.GetValueOrDefault(id) > now) return;
            NextUnitUpdate[id] = now + UpdateInterval;
            var scene = RuntimeServices.GameplaySceneHandle;
            if (model.NeedsRestore && (!IsLivingUnit(__instance, scene) || !TryRestore(model, scene))) return;

            if (!IsLivingUnit(__instance, scene) || model.IsGreataxe(id) ||
                model.IsInDemoteGracePeriod(id, now) || !__instance.IsAvailableForJob() ||
                __instance.ShouldPlayerControl() || __instance.ShouldRage() || __instance.ShouldAttack() ||
                InteropAccessor.IsAlive(__instance.followTarget) || InteropAccessor.IsAlive(__instance.droppableTarget) ||
                (InteropAccessor.IsAlive(__instance.character) && (__instance.character.grabbed || __instance.character.inert)) ||
                !InteropAccessor.IsAlive(__instance.mover))
            {
                model.ReleaseClaim(id);
                return;
            }

            if (!model.TryClaimTowerForBerserker(id, out var towerId)) return;
            if (!Towers.TryGetValue(towerId, out var tower) || !InteropAccessor.IsAlive(tower) ||
                !tower.isActiveAndEnabled || tower.gameObject.scene.handle != scene || tower._fireJarsActiveNum <= 0)
            {
                model.SyncFromTowerSave(towerId, 0);
                return;
            }

            var x = tower.transform.position.x;
            if (Mathf.Abs(__instance.transform.position.x - x) > 1.6f)
            {
                __instance.mover.SetGoalNoHaglet(x, __instance.walkSpeed);
                return;
            }

            if (!model.PromoteToGreataxe(__instance)) return;
            model.RegisterTowerPotion(towerId, -1);
            tower._fireJarsActiveNum--;
            tower.UpdateStoredFireJars();
            tower.SendJarsNum();
            __instance.mover.Stop();
        }
    }

    [HarmonyPatch(typeof(Damageable))]
    private static class BerserkerDamagePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Damageable), nameof(Damageable.ReceiveDamage),
                new[] { typeof(int), typeof(GameObject), typeof(DamageSource) });
            yield return AccessTools.Method(typeof(Damageable), nameof(Damageable.ReceiveDamage),
                new[] { typeof(int), typeof(GameObject), typeof(DamageSource), typeof(Vector2) });
        }

        [HarmonyPrefix]
        private static bool Prefix(Damageable __instance, int __0, DamageSource __2, out ConversionAttempt? __state)
        {
            if (!CampaignPatches.IsClassicBiomeActive())
            {
                __state = null;
                return true;
            }
            return BeginDamage(__instance, __0, __2, fatal: false, out __state);
        }

        [HarmonyPostfix]
        private static void Postfix(ConversionAttempt? __state)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (__state is not null) FinishRetirement(__state);
        }

        [HarmonyFinalizer]
        private static Exception? Finalizer(ConversionAttempt? __state, Exception? __exception)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return __exception;
            EndDamage(__state);
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Damageable), nameof(Damageable.ReceiveFatalDamage), typeof(GameObject), typeof(DamageSource))]
    private static class BerserkerFatalDamagePatch
    {
        private static bool Prefix(Damageable __instance, DamageSource __1, out ConversionAttempt? __state)
        {
            if (!CampaignPatches.IsClassicBiomeActive())
            {
                __state = null;
                return true;
            }
            return BeginDamage(__instance, 0, __1, fatal: true, out __state);
        }

        private static void Postfix(ConversionAttempt? __state)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (__state is not null) FinishRetirement(__state);
        }

        private static Exception? Finalizer(ConversionAttempt? __state, Exception? __exception)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return __exception;
            EndDamage(__state);
            return __exception;
        }
    }

    private static bool BeginDamage(Damageable damageable, int damage, DamageSource source, bool fatal,
        out ConversionAttempt? attempt)
    {
        attempt = null;
        if (!DamageableUnits.TryGetValue(damageable.GetInstanceID(), out var unit) ||
            !InteropAccessor.IsAlive(unit) || !InteropAccessor.SameNativeObject(unit.damageable, damageable) ||
            RuntimeServices.Berserkers is not { } model || damageable.isDead) return true;
        var id = unit.GetInstanceID();
        if (model.IsInDemoteGracePeriod(id, Time.time)) return false;
        if (!fatal && (damage <= 0 || damageable.GetActualHp() > damage ||
            damageable.invulnerable || !damageable.IsDamagedBy(source))) return true;
        if (model.DemoteToDualAxe(unit))
        {
            damageable.HitFlash();
            return false;
        }
        if (FatalHits.ContainsKey(id)) return true;
        attempt = _retirement = new ConversionAttempt(unit, _retirement);
        FatalHits[id] = attempt;
        return true;
    }

    private static void EndDamage(ConversionAttempt? attempt)
    {
        if (attempt is null) return;
        FatalHits.Remove(attempt.Id);
        _retirement = attempt.Parent;
    }

    [HarmonyPatch(typeof(Berserker), nameof(Berserker.OnReceiveDamage), typeof(int), typeof(GameObject), typeof(DamageSource))]
    private static class BerserkerRetirementPatch
    {
        private static void Postfix(Berserker __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            if (FatalHits.TryGetValue(__instance.GetInstanceID(), out var attempt))
                attempt.DeathObserved |= !InteropAccessor.IsAlive(__instance) || !__instance.gameObject.activeInHierarchy ||
                    (InteropAccessor.IsAlive(__instance.damageable) && __instance.damageable.isDead);
        }
    }

    [HarmonyPatch(typeof(Peasant), nameof(Peasant.OnEnable))]
    private static class ObserveNativeRetirementPatch
    {
        private static void Postfix(Peasant __instance)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            _retirement?.Observe(__instance);
        }
    }

    private static void FinishRetirement(ConversionAttempt attempt)
    {
        if (attempt.Source is not Berserker unit) return;
        // 等待外层伤害调用结束，让所有原版受击监听器先执行完。
        if (!attempt.DeathObserved && InteropAccessor.IsAlive(unit) && unit.gameObject.activeInHierarchy &&
            InteropAccessor.IsAlive(unit.damageable) && !unit.damageable.isDead) return;
        RuntimeServices.Berserkers?.ReleaseClaim(attempt.Id);
        if (attempt.ReplacementFound) return;
        if (GetPeasantTemplate() is not { } template)
        {
            RuntimeServices.Interop?.WarnOnce("BerserkerPeasant", "The peasant prefab is unavailable for berserker retirement.");
            return;
        }

        var peasant = UnityEngine.Object.Instantiate(template, attempt.Position, attempt.Rotation);
        attempt.ReplacementFound = true;
        var kingdom = GetKingdom();
        if (InteropAccessor.IsAlive(kingdom) && InteropAccessor.IsAlive(peasant._mover))
            peasant._mover.SetGoalNoHaglet(kingdom!.CampfireWorldPosition, peasant.runSpeed);
    }

    private sealed class ConversionAttempt
    {
        public ConversionAttempt(Component source, ConversionAttempt? parent)
        {
            Source = source;
            Parent = parent;
            Id = source.GetInstanceID();
            Position = source.transform.position;
            Rotation = source.transform.rotation;
            Scene = source.gameObject.scene.handle;
            if (source is Worker worker)
            {
                var side = worker._targetSide;
                var kingdom = GetKingdom();
                Side = side is Side.Left or Side.Right || !InteropAccessor.IsAlive(kingdom)
                    ? side : kingdom!.GetBorderSideForPosition(Position.x);
            }
        }

        public Component Source { get; }
        public ConversionAttempt? Parent { get; }
        public int Id { get; }
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        public int Scene { get; }
        public Side Side { get; }
        public bool ReplacementFound { get; set; }
        public bool DeathObserved { get; set; }

        public void Observe(Component replacement)
        {
            for (var attempt = this; attempt is not null; attempt = attempt.Parent)
            {
                if (replacement.gameObject.scene.handle != attempt.Scene ||
                    (replacement.transform.position - attempt.Position).sqrMagnitude > 2f * 2f) continue;
                attempt.ReplacementFound = true;
                return;
            }
        }
    }
}
