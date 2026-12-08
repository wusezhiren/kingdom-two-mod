using System.Globalization;
using HarmonyLib;
using KingdomThreeIslands.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using ItemType = ItemOfPower.ItemType;

namespace KingdomThreeIslands.Patches;

internal enum ClassicBlockKind
{
    UnlockNewRulerStatue,
    ChangeRulerShop,
    ChangeItemOfPowerShop,
    ThorItem,
    HeimdalItem,
    HelItem,
    HermitHouseFire
}

/// <summary>解析经典战役跨生态模板，统一布局投放与旧档补放。</summary>
internal static class ClassicBlockInjector
{
    private const string DefaultBlocksSceneName = "LevelBlocks";
    private const float CenterClearance = 22f;
    private const float EdgeClearance = 16f;
    private const float GapPadding = 1f;
    private static readonly Dictionary<ClassicBlockKind, LevelBlock> Templates = new();
    private static readonly Dictionary<string, GameObject?> ResourceCache = new(StringComparer.Ordinal);
    private static readonly HashSet<SceneHandle> BackfilledScenes = new();
    private static readonly string[][] ResourcePaths =
    {
        new[] { "Prefabs/BlockPrefabs/UnlockNewRulerStatue_Blocks", "UnlockNewRulerStatue_Blocks",
            "Prefabs/Buildings and Interactive/Statue Unlock Ruler" },
        new[] { "Prefabs/Buildings and Interactive/ShopChangeRuler", "ShopChangeRuler" },
        new[] { "Prefabs/Buildings and Interactive/norselands/ShopChangeItem_norselands",
            "Prefabs/Buildings and Interactive/greece/ShopChangeItem_greece", "ChangeItemOfPowerShop" },
        new[] { "Prefabs/BlockPrefabs/norselands/Puzzle Thor Norselands_Norselands_Blocks",
            "Prefabs/Buildings and Interactive/Puzzles/Thor/ThorPuzzleStatue" },
        new[] { "Prefabs/BlockPrefabs/norselands/PuzzleHeimdallNorselands_Norselands_Blocks",
            "PuzzleHeimdallNorselands_Norselands_Blocks", "Prefabs/Buildings and Interactive/Puzzles/Heimdall/HeimdallPuzzle" },
        new[] { "Prefabs/BlockPrefabs/norselands/Puzzle Hel Norselands_Norselands_Blocks",
            "Prefabs/Buildings and Interactive/Puzzles/Hel/HelPuzzle" },
        new[] { "Prefabs/BlockPrefabs/greece/HermitHouseFire_Blocks_Greece", "HermitHouseFire_Blocks_Greece",
            "Prefabs/BlockPrefabs/egypt/HermitHouseFire_Blocks_Egypt5N", "Prefabs/BlockPrefabs/egypt/HermitHouseFire_Blocks_Egypt",
            "HermitHouseFire_Blocks_Egypt5N", "Prefabs/Buildings and Interactive/greece/Hermit House Fire_greece",
            "Prefabs/Buildings and Interactive/egypt/Hermit House Fire_egypt" }
    };

    [ThreadStatic] private static bool _bypassPlacementLimits;
    private static TemplateContext? _context;
    private static Transform? _templateContainer;
    private static BackfillState _backfillState;
    private static AsyncOperation? _sceneOp;
    private static BackfillRequest? _loading;
    private static BackfillRequest? _queued;
    private static Scene _sceneToUnload;
    private static HashSet<SceneHandle>? _sceneHandlesBeforeLoad;

    private enum BackfillState { Idle, LoadingBlocksScene, UnloadingBlocksScene }
    private sealed record TemplateContext(SceneHandle GameplaySceneHandle, string BlocksSceneName, Scene BlocksScene);
    private sealed record BackfillRequest(Level Level, CampaignSaveData Save, int Island, TemplateContext Context,
        List<ClassicBlockKind> Missing);
    private readonly record struct Interval(float Left, float Right);

    [HarmonyPatch(typeof(Level), nameof(Level.GenerateInternal), typeof(LevelConfig), typeof(int))]
    private static class GenerateInternalPatch
    {
        private static void Prefix(Level __instance, out TemplateContext? __state)
        {
            __state = _context;
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            try
            {
                _context = CreateContext(__instance, __instance._loadedBlocksScene);
            }
            catch (Exception exception)
            {
                RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] phase=Generate failed reason={Describe(exception)}");
            }
        }

        private static Exception? Finalizer(Exception? __exception, TemplateContext? __state)
        {
            _context = __state;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(LevelBlock), nameof(LevelBlock.CanPlace))]
    private static class CanPlacePatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!_bypassPlacementLimits) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(LevelBlock), nameof(LevelBlock.CountAtMax))]
    private static class CountAtMaxPatch
    {
        private static bool Prefix(ref bool __result)
        {
            if (!_bypassPlacementLimits) return true;
            __result = false;
            return false;
        }
    }

    private static TemplateContext CreateContext(Level level, Scene blocksScene) =>
        new(level.gameObject.scene.handle,
            string.IsNullOrWhiteSpace(level.BlocksSceneName) ? DefaultBlocksSceneName : level.BlocksSceneName, blocksScene);

    internal static bool IsTemplateSource(Component? component) =>
        InteropAccessor.IsAlive(component) && IsTemplateSource(component!.gameObject);

    private static bool IsTemplateSource(GameObject? go)
    {
        if (!InteropAccessor.IsAlive(go)) return false;
        var scene = go!.scene;
        var gameplayHandle = _context?.GameplaySceneHandle ?? SceneManager.GetActiveScene().handle;
        if (scene.handle == gameplayHandle ||
            (InteropAccessor.IsAlive(_templateContainer) && go.transform.IsChildOf(_templateContainer))) return false;
        return !scene.IsValid() || (_context is { BlocksScene: var blocks } && blocks.IsValid() && scene.handle == blocks.handle) ||
            string.Equals(scene.name, _context?.BlocksSceneName ?? DefaultBlocksSceneName, StringComparison.Ordinal);
    }

    internal static string Ascii(string? value) => string.IsNullOrEmpty(value) ? string.Empty :
        new string(value.Select(character => character is >= ' ' and <= '~' ? character : ' ').ToArray());

    internal static GameObject? LoadResource(string path)
    {
        if (ResourceCache.TryGetValue(path, out var prefab)) return prefab;
        ResourceCache[path] = null;
        try
        {
            return ResourceCache[path] = Resources.Load<GameObject>(path);
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] source=ResourcesLoad path={path} failed reason={Describe(exception)}");
            return null;
        }
    }

    internal static ClassicBlockKind ArtifactForIsland(int island) => island switch
    {
        0 => ClassicBlockKind.ThorItem,
        1 => ClassicBlockKind.HeimdalItem,
        _ => ClassicBlockKind.HelItem
    };

    private static ItemType ArtifactType(ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.ThorItem => ItemType.ThorItem,
        ClassicBlockKind.HeimdalItem => ItemType.HeimdalItem,
        ClassicBlockKind.HelItem => ItemType.HelItem,
        _ => ItemType.None
    };

    private static bool HasGroup(LevelBlock block, LevelBlockGroup group) =>
        block.groupOne == group || block.groupTwo == group || block.groupThree == group;

    private static bool HasName(GameObject root, string part) =>
        root.name?.Contains(part, StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsHint(GameObject go)
    {
        for (var current = go.transform; InteropAccessor.IsAlive(current); current = current.parent)
            if (HasName(current.gameObject, "Hint")) return true;
        return false;
    }

    private static bool IsFireHouseName(GameObject go) => HasName(go, "HermitHouseFire") || HasName(go, "Hermit House Fire");

    private static bool IsPuzzleName(GameObject go, ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.ThorItem => HasName(go, "Puzzle Thor Norselands") || HasName(go, "ThorPuzzleStatue"),
        ClassicBlockKind.HeimdalItem => HasName(go, "PuzzleHeimdallNorselands") || HasName(go, "HeimdallPuzzle"),
        ClassicBlockKind.HelItem => HasName(go, "Puzzle Hel Norselands") || HasName(go, "HelPuzzle"),
        _ => false
    };

    private static (GameObject? Target, int Rank) Match(GameObject root, ClassicBlockKind kind)
    {
        switch (kind)
        {
            case ClassicBlockKind.UnlockNewRulerStatue:
                return Target(root.GetComponentInChildren<UnlockNewRulerStatue>(true));
            case ClassicBlockKind.ChangeRulerShop:
                return Target(root.GetComponentInChildren<ChangeRulerShop>(true));
            case ClassicBlockKind.ChangeItemOfPowerShop:
            {
                var shop = root.GetComponentInChildren<ChangeItemOfPowerShop>(true);
                if (!InteropAccessor.IsAlive(shop)) return default;
                var items = shop.ItemsToShow;
                var count = 0;
                if (InteropAccessor.IsAlive(items))
                    foreach (var entry in items)
                        if (InteropAccessor.IsAlive(entry) && entry.ItemType is ItemType.ThorItem or ItemType.HeimdalItem or ItemType.HelItem)
                            count++;
                return (shop.gameObject, count >= 3 || HasName(shop.gameObject, "norselands") ? 3 : 1);
            }
            case ClassicBlockKind.HermitHouseFire:
            {
                var block = root.GetComponent<LevelBlock>();
                if (InteropAccessor.IsAlive(block) && HasGroup(block, LevelBlockGroup.HermitHouseFire))
                    return (root, HasName(root, "norselands") ? 3 : 2);
                if (!IsFireHouseName(root)) return default;
                var hermit = root.GetComponentInChildren<Hermit>(true);
                return !InteropAccessor.IsAlive(hermit) || hermit.Type == Hermit.HermitType.Fire
                    ? (root, HasName(root, "norselands") ? 3 : 1) : default;
            }
            default:
            {
                if (IsHint(root)) return default;
                foreach (var reward in root.GetComponentsInChildren<ItemOfPowerReward>(true))
                    if (InteropAccessor.IsAlive(reward) && reward._rewardType == ArtifactType(kind) && !IsHint(reward.gameObject))
                        return (reward.gameObject, 3);

                Component? puzzle = kind switch
                {
                    ClassicBlockKind.ThorItem => root.GetComponentInChildren<ThorPuzzleHammer>(true),
                    ClassicBlockKind.HeimdalItem => root.GetComponentInChildren<HeimdallPuzzleHorn>(true),
                    _ => null
                };
                if (kind == ClassicBlockKind.ThorItem && !InteropAccessor.IsAlive(puzzle))
                    puzzle = root.GetComponentInChildren<ThorPuzzleController>(true);
                if (kind == ClassicBlockKind.ThorItem && !InteropAccessor.IsAlive(puzzle))
                    puzzle = root.GetComponentInChildren<ThorPuzzleStatue>(true);
                if (InteropAccessor.IsAlive(puzzle) && !IsHint(puzzle!.gameObject)) return (puzzle.gameObject, 2);

                return IsPuzzleName(root, kind) ? (root, 1) : default;
            }
        }

        static (GameObject?, int) Target(Component? component) =>
            InteropAccessor.IsAlive(component) ? (component!.gameObject, 1) : default;
    }

    private static GameObject? FindBest(IEnumerable<GameObject> candidates, ClassicBlockKind kind)
    {
        GameObject? best = null;
        var bestRank = 0;
        foreach (var candidate in candidates)
        {
            if (!IsTemplateSource(candidate)) continue;
            var (target, rank) = Match(candidate, kind);
            if (rank <= bestRank || !IsTemplateSource(target)) continue;
            best = TemplateRoot(candidate, target!);
            bestRank = rank;
        }
        return best;
    }

    private static IEnumerable<GameObject> SceneBlocks(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) yield break;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var block in root.GetComponentsInChildren<LevelBlock>(true))
                if (IsTemplateSource(block)) yield return block.gameObject;
    }

    private static IEnumerable<GameObject> BiomeCandidates(int index)
    {
        var holder = BiomeHolder.inst;
        var biomes = InteropAccessor.IsAlive(holder) ? holder.biomeData : null;
        if (!InteropAccessor.IsAlive(biomes) || index < 0 || index >= biomes!.Length) yield break;
        var biome = biomes[index];
        if (!InteropAccessor.IsAlive(biome)) yield break;

        var assets = biome.biomeSpecificAssets;
        if (InteropAccessor.IsAlive(assets))
        {
            if (InteropAccessor.IsAlive(assets.uniqueShopPrefabs))
                foreach (var shop in assets.uniqueShopPrefabs)
                    if (IsTemplateSource(shop)) yield return shop.gameObject;
            if (InteropAccessor.IsAlive(assets.uniquePrefabMasterCopies))
                foreach (var copy in assets.uniquePrefabMasterCopies)
                    if (IsTemplateSource(copy)) yield return copy.gameObject;
            if (InteropAccessor.IsAlive(assets.itemsOfPower))
                foreach (var item in assets.itemsOfPower)
                    if (IsTemplateSource(item)) yield return item.gameObject;
        }
        var swap = biome.swapData;
        if (InteropAccessor.IsAlive(swap) && InteropAccessor.IsAlive(swap.prefabSwapPool))
            foreach (var pair in swap.prefabSwapPool)
                if (InteropAccessor.IsAlive(pair) && IsTemplateSource(pair.swap)) yield return pair.swap;
    }

    private static GameObject? FindBiomeTemplate(ClassicBlockKind kind)
    {
        var preferred = kind is ClassicBlockKind.UnlockNewRulerStatue or ClassicBlockKind.ChangeRulerShop
            ? BiomeHolder.DeadlandsBiomeIndex : BiomeHolder.NorselandsBiomeIndex;
        var source = FindBest(BiomeCandidates(preferred), kind);
        if (InteropAccessor.IsAlive(source)) return source;
        var holder = BiomeHolder.inst;
        var biomes = InteropAccessor.IsAlive(holder) ? holder.biomeData : null;
        return InteropAccessor.IsAlive(biomes)
            ? FindBest(Enumerable.Range(0, biomes!.Length).Where(index => index != preferred).SelectMany(BiomeCandidates), kind)
            : null;
    }

    private static IEnumerable<GameObject> Loaded<T>() where T : Component
    {
        foreach (var component in Resources.FindObjectsOfTypeAll<T>())
            if (IsTemplateSource(component)) yield return component.gameObject;
    }

    private static IEnumerable<GameObject> LoadedTargets(ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.UnlockNewRulerStatue => Loaded<UnlockNewRulerStatue>(),
        ClassicBlockKind.ChangeRulerShop => Loaded<ChangeRulerShop>(),
        ClassicBlockKind.ChangeItemOfPowerShop => Loaded<ChangeItemOfPowerShop>(),
        ClassicBlockKind.HermitHouseFire => Loaded<Payable>().Where(IsFireHouseName),
        ClassicBlockKind.ThorItem => Loaded<ItemOfPowerReward>().Concat(Loaded<ThorPuzzleHammer>())
            .Concat(Loaded<ThorPuzzleController>()).Concat(Loaded<ThorPuzzleStatue>()),
        ClassicBlockKind.HeimdalItem => Loaded<ItemOfPowerReward>().Concat(Loaded<HeimdallPuzzleHorn>()),
        _ => Loaded<ItemOfPowerReward>()
    };

    private static (LevelBlock? Template, string Source) Resolve(ClassicBlockKind kind, bool scanBlocksScene)
    {
        if (Templates.TryGetValue(kind, out var template) && InteropAccessor.IsAlive(template)) return (template, "Cached");

        var source = "BlocksScene";
        var original = scanBlocksScene && _context is not null ? FindBest(SceneBlocks(_context.BlocksScene), kind) : null;
        if (!InteropAccessor.IsAlive(original))
        {
            source = "BiomeAssets";
            original = FindBiomeTemplate(kind);
        }
        if (!InteropAccessor.IsAlive(original))
        {
            source = "LoadedMemory";
            original = FindBest(Loaded<LevelBlock>().Concat(LoadedTargets(kind)), kind);
        }
        if (!InteropAccessor.IsAlive(original))
        {
            source = "ResourcesLoad";
            foreach (var path in ResourcePaths[(int)kind])
            {
                var prefab = LoadResource(path);
                if (!IsTemplateSource(prefab)) continue;
                var match = Match(prefab!, kind).Target;
                if (!IsTemplateSource(match)) continue;
                original = TemplateRoot(prefab!, match!);
                break;
            }
        }
        if (!InteropAccessor.IsAlive(original)) return (null, "None");

        template = CreateTemplate(original!, kind);
        Templates[kind] = template;
        return (template, source);
    }

    private static GameObject TemplateRoot(GameObject candidate, GameObject target)
    {
        var block = target.GetComponentInParent<LevelBlock>(true);
        return IsTemplateSource(block) ? block.gameObject : candidate;
    }

    private static LevelBlock CreateTemplate(GameObject original, ClassicBlockKind kind)
    {
        if (!InteropAccessor.IsAlive(_templateContainer))
        {
            var container = new GameObject("KingdomThreeIslandsBlockTemplates");
            container.SetActive(false);
            container.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(container);
            _templateContainer = container.transform;
        }

        var sourceBlock = original.GetComponentInParent<LevelBlock>(true);
        LevelBlock block;
        if (IsTemplateSource(sourceBlock))
        {
            var clone = UnityEngine.Object.Instantiate(sourceBlock.gameObject, _templateContainer, false);
            clone.SetActive(true);
            block = clone.GetComponent<LevelBlock>();
        }
        else
        {
            // 保留独立建筑原有的离地高度和渲染深度。
            var wrapper = new GameObject(original.name + "Block");
            wrapper.transform.SetParent(_templateContainer, false);
            var clone = UnityEngine.Object.Instantiate(original, wrapper.transform, false);
            var position = original.transform.localPosition;
            clone.transform.localPosition = new Vector3(0f, position.y, position.z);
            clone.SetActive(true);
            block = wrapper.AddComponent<LevelBlock>();
            block.groupOne = kind switch
            {
                ClassicBlockKind.UnlockNewRulerStatue => LevelBlockGroup.UnlockNewRulerStatue,
                ClassicBlockKind.HermitHouseFire => LevelBlockGroup.HermitHouseFire,
                _ => LevelBlockGroup.Statues
            };
        }

        block.needsUnlock = false;
        string? fallbackReason = null;
        try
        {
            block.ComputeDimensions();
            if (block._width <= 0) fallbackReason = "NonPositiveWidth";
        }
        catch (Exception exception)
        {
            fallbackReason = Describe(exception);
        }

        // 独立建筑新挂载的 LevelBlock 缺少原生序列化数据，原生尺寸计算可能越界。
        if (fallbackReason != null)
        {
            ComputeFallbackDimensions(block);
            RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] template={Ascii(block.name)} kind={kind} dimensions=Fallback " +
                $"left={block._left.ToString("0.##", CultureInfo.InvariantCulture)} right={block._right.ToString("0.##", CultureInfo.InvariantCulture)} " +
                $"width={block._width.ToString("0.##", CultureInfo.InvariantCulture)} reason={fallbackReason}");
        }

        const float scale = 0.8f;
        var scaled = new HashSet<int>();
        foreach (var renderer in block.GetComponentsInChildren<Renderer>(true))
        {
            if (!InteropAccessor.IsAlive(renderer)) continue;
            var leaf = renderer.transform;
            if (InteropAccessor.SameNativeObject(leaf, block.transform) || leaf.childCount != 0 ||
                InteropAccessor.IsAlive(leaf.GetComponent<Collider2D>()) || InteropAccessor.IsAlive(leaf.GetComponent<Collider>()) ||
                InteropAccessor.IsAlive(leaf.GetComponent<Payable>()) || !scaled.Add(leaf.GetInstanceID())) continue;
            leaf.localScale = Vector3.Scale(leaf.localScale, new Vector3(scale, scale, 1f));
        }
        block._left *= scale;
        block._right *= scale;
        block._width = Mathf.Max(2, Mathf.RoundToInt(block._width * scale));
        block._dimensionsComputed = true;
        return block;
    }

    private static void ComputeFallbackDimensions(LevelBlock block)
    {
        var root = block.transform;
        var left = float.PositiveInfinity;
        var right = float.NegativeInfinity;

        // 模板容器未激活，Renderer.bounds 可能为空，改用精灵自身的局部边界。
        foreach (var renderer in block.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (!InteropAccessor.IsAlive(renderer)) continue;
            var sprite = renderer.sprite;
            if (!InteropAccessor.IsAlive(sprite)) continue;
            var bounds = sprite.bounds;
            AddCorners(renderer.transform, bounds.min, bounds.max);
        }

        foreach (var collider in block.GetComponentsInChildren<BoxCollider2D>(true))
        {
            if (!InteropAccessor.IsAlive(collider) || collider.isTrigger) continue;
            var offset = collider.offset;
            var halfSize = collider.size * 0.5f;
            AddCorners(collider.transform, offset - halfSize, offset + halfSize);
        }

        if (left > right)
        {
            left = -2f;
            right = 2f;
        }

        block._left = left;
        block._right = right;
        block._width = Mathf.Max(2, Mathf.CeilToInt(right - left));
        block._dimensionsComputed = true;

        void AddCorners(Transform source, Vector3 min, Vector3 max)
        {
            AddPoint(source, min);
            AddPoint(source, new Vector3(min.x, max.y, min.z));
            AddPoint(source, new Vector3(max.x, min.y, min.z));
            AddPoint(source, new Vector3(max.x, max.y, min.z));
        }

        void AddPoint(Transform source, Vector3 point)
        {
            var x = root.InverseTransformPoint(source.TransformPoint(point)).x;
            left = Mathf.Min(left, x);
            right = Mathf.Max(right, x);
        }
    }

    internal static bool TryGetGenerationIsland(LevelLayout layout, LevelConfig config, out int island)
    {
        island = -1;
        if (!CampaignPatches.IsClassicBiomeActive() || !InteropAccessor.IsAlive(layout) ||
            !InteropAccessor.IsAlive(config) || !InteropAccessor.IsAlive(layout.layout)) return false;
        var save = CampaignSaveData.current;
        if (InteropAccessor.IsAlive(save) && ReadIsland(save) > 2) return false;
        CampaignPatches.SyncFromActiveSave();
        island = SteedPoolLayoutPatch.ResolveIslandIndex(config);
        return island is 0 or 1 or 2;
    }

    internal static bool PlaceGenerated(LevelLayout layout, LevelConfig config, int island, ClassicBlockKind kind,
        LevelBlockSide preferred)
    {
        try
        {
            foreach (var placement in layout.layout)
            {
                if (!InteropAccessor.IsAlive(placement) || !InteropAccessor.IsAlive(placement.block) ||
                    Match(placement.block.gameObject, kind).Target is null) continue;
                Log("Generate", island, kind, "skipped reason=AlreadyPresent");
                return true;
            }

            var (template, source) = Resolve(kind, scanBlocksScene: true);
            if (!InteropAccessor.IsAlive(template))
            {
                Log("Generate", island, kind, $"source={source} failed reason=TemplateUnavailable", warning: true);
                return false;
            }
            ClassicVfxPoolHelper.PrewarmStatue(template!);
            if (!TryPlaceInLayout(layout, config, template!, island, kind, source, preferred)) return false;
            var blocks = new Il2CppSystem.Collections.Generic.List<LevelBlock>();
            if (InteropAccessor.IsAlive(layout.blocks))
                foreach (var block in layout.blocks) blocks.Add(block);
            blocks.Add(template!);
            layout.blocks = blocks;
            return true;
        }
        catch (Exception exception)
        {
            Log("Generate", island, kind, $"failed reason={Describe(exception)}", warning: true);
            return false;
        }
    }

    private static bool TryPlaceInLayout(LevelLayout layout, LevelConfig config, LevelBlock template, int island,
        ClassicBlockKind kind, string source, LevelBlockSide preferred)
    {
        var other = preferred == LevelBlockSide.Right ? LevelBlockSide.Left : LevelBlockSide.Right;
        var side = template.side;
        var min = template.minDistance;
        var max = template.maxDistance;
        var previousBypass = _bypassPlacementLimits;
        try
        {
            _bypassPlacementLimits = true;
            if (TryAdd(preferred, "AddBlock") || TryAdd(other, "AddBlock")) return true;
            template.side = LevelBlockSide.Any;
            template.minDistance = 0f;
            template.maxDistance = 1f;
            if (TryAdd(preferred, "AddBlockRelaxed") || TryAdd(other, "AddBlockRelaxed")) return true;
        }
        finally
        {
            _bypassPlacementLimits = previousBypass;
            template.side = side;
            template.minDistance = min;
            template.maxDistance = max;
        }

        if (InsertIntoGapFallback(layout, template, preferred, out var position))
        {
            LogPlacement("Generate", island, kind, source, template, "GapFallback", position);
            return true;
        }
        Log("Generate", island, kind, $"source={source} template={Ascii(template.name)} failed reason=NoSafeGap", warning: true);
        return false;

        bool TryAdd(LevelBlockSide overrideSide, string method)
        {
            var count = layout.layout.Count;
            try
            {
                layout.AddBlock(config, template, false, new Il2CppSystem.Nullable<LevelBlockSide>(overrideSide));
            }
            catch (Exception exception)
            {
                Log("Generate", island, kind, $"source={source} method={method} side={overrideSide} reason={Describe(exception)}", warning: true);
            }

            if (layout.layout.Count <= count) return false;
            foreach (var placement in layout.layout)
            {
                if (!InteropAccessor.IsAlive(placement) || !InteropAccessor.SameNativeObject(placement.block, template)) continue;
                LogPlacement("Generate", island, kind, source, template, method, placement.position);
                break;
            }
            return true;
        }
    }

    private static Interval BlockInterval(LevelBlock block, float position)
    {
        var left = position + block.GetLeft();
        return new Interval(left, left + block.GetWidth());
    }

    private static bool InsertIntoGapFallback(LevelLayout layout, LevelBlock template, LevelBlockSide preferred,
        out float position)
    {
        var occupied = new List<Interval>();
        var maxAbsX = 0f;
        foreach (var placement in layout.layout)
        {
            if (!InteropAccessor.IsAlive(placement) || !InteropAccessor.IsAlive(placement.block)) continue;
            var interval = BlockInterval(placement.block, placement.position);
            occupied.Add(interval);
            maxAbsX = MathF.Max(maxAbsX, MathF.Max(MathF.Abs(interval.Left), MathF.Abs(interval.Right)));
        }

        if (!TryFindGap(template, occupied, -maxAbsX, maxAbsX, preferred, out position)) return false;
        var index = 0;
        while (index < layout.layout.Count && layout.layout[index].position <= position) index++;
        layout.layout.Insert(index, new LevelBlockPlacement(template, position, false));
        return true;
    }

    private static bool TryFindGap(LevelBlock template, List<Interval> occupied, float leftEdge, float rightEdge,
        LevelBlockSide preferred, out float position)
    {
        var offset = template.GetLeft();
        var width = template.GetWidth();
        for (var pass = 0; pass < 2; pass++)
        {
            var right = (preferred == LevelBlockSide.Right) == (pass == 0);
            var reach = (right ? rightEdge : -leftEdge) - EdgeClearance;
            for (var distance = CenterClearance + GapPadding; distance + width + GapPadding <= reach; distance += 1f)
            {
                var start = right ? distance : -distance - width;
                var end = start + width;
                var candidate = start - offset;
                if (right ? candidate < CenterClearance : candidate > -CenterClearance) continue;
                if (occupied.Any(span => start - GapPadding < span.Right && end + GapPadding > span.Left)) continue;
                position = candidate;
                return true;
            }
        }
        position = 0f;
        return false;
    }

    [HarmonyPatch(typeof(Level), nameof(Level.OnLevelLoaded), typeof(bool))]
    private static class LevelLoadedPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Level __instance, bool __0)
        {
            if (!__0 || !CampaignPatches.IsClassicBiomeActive()) return;
            try
            {
                CampaignPatches.SyncFromActiveSave();
                var save = CampaignSaveData.current;
                if (!InteropAccessor.IsAlive(save)) return;
                var island = ReadIsland(save);
                if (island is not (0 or 1 or 2)) return;
                var scene = __instance.gameObject.scene;
                var loadedHandles = LoadedScenes().Select(loaded => loaded.handle).ToHashSet();
                BackfilledScenes.RemoveWhere(handle => !loadedHandles.Contains(handle));
                if (!scene.IsValid() || !scene.isLoaded || !BackfilledScenes.Add(scene.handle)) return;

                var missing = new List<ClassicBlockKind> { ArtifactForIsland(island), ClassicBlockKind.ChangeItemOfPowerShop,
                    ClassicBlockKind.ChangeRulerShop };
                if (island > 0) missing.Add(ClassicBlockKind.UnlockNewRulerStatue);
                if (BerserkerPatches.CanPlaceFireHermit(island, fromSave: true)) missing.Add(ClassicBlockKind.HermitHouseFire);
                var request = new BackfillRequest(__instance, save, island, CreateContext(__instance, default), missing);
                Backfill(request, scanBlocksScene: false, finalAttempt: false);
                if (missing.Count == 0) return;

                if (_backfillState == BackfillState.Idle) BeginLoad(request);
                else _queued = request;
            }
            catch (Exception exception)
            {
                RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] phase=Backfill failed reason={Describe(exception)}");
            }
        }
    }

    private static int ReadIsland(CampaignSaveData save) => save.CurrentLand >= 0 ? save.CurrentLand : save.currentLand;

    private static bool IsCurrent(BackfillRequest request) =>
        InteropAccessor.IsAlive(request.Level) && request.Level.gameObject.scene.isLoaded &&
        request.Level.gameObject.scene.handle == request.Context.GameplaySceneHandle &&
        CampaignPatches.IsClassicBiomeActive() && InteropAccessor.SameNativeObject(request.Save, CampaignSaveData.current) &&
        ReadIsland(request.Save) == request.Island;

    private static IEnumerable<Scene> LoadedScenes()
    {
        for (var i = 0; i < SceneManager.sceneCount; i++)
            yield return SceneManager.GetSceneAt(i);
    }

    private static void BeginLoad(BackfillRequest request)
    {
        if (!IsCurrent(request)) return;
        var name = request.Context.BlocksSceneName;
        var existing = SceneManager.GetSceneByName(name);
        if (existing.IsValid() && existing.isLoaded)
        {
            Backfill(request with { Context = request.Context with { BlocksScene = existing } },
                scanBlocksScene: true, finalAttempt: true);
            return;
        }

        var existingHandles = LoadedScenes().Select(scene => scene.handle).ToHashSet();
        _sceneOp = SceneManager.LoadSceneAsync(name, LoadSceneMode.Additive);
        if (_sceneOp is null)
        {
            ReportUnresolved(request, "BlocksSceneLoadUnavailable");
            return;
        }
        _loading = request;
        _sceneHandlesBeforeLoad = existingHandles;
        _backfillState = BackfillState.LoadingBlocksScene;
    }

    internal static void TickPendingBackfill()
    {
        if (_backfillState == BackfillState.Idle && _queued is null) return;
        try
        {
            if (_sceneOp is not null && !_sceneOp.isDone) return;
            if (_backfillState == BackfillState.LoadingBlocksScene)
            {
                var request = _loading!;
                _sceneToUnload = LoadedScenes().FirstOrDefault(scene => scene.name == request.Context.BlocksSceneName &&
                    scene.isLoaded && !_sceneHandlesBeforeLoad!.Contains(scene.handle));
                _sceneOp = null;
                _loading = null;
                _sceneHandlesBeforeLoad = null;
                _backfillState = BackfillState.UnloadingBlocksScene;
                try
                {
                    if (!_sceneToUnload.IsValid()) ReportUnresolved(request, "BlocksSceneLoadUnavailable");
                    else if (IsCurrent(request))
                        Backfill(request with { Context = request.Context with { BlocksScene = _sceneToUnload } },
                            scanBlocksScene: true, finalAttempt: true);
                    else
                        ReportSkipped(request, "GameplaySceneChanged");
                }
                finally
                {
                    UnloadTemporaryScene();
                }
                return;
            }
            if (_backfillState == BackfillState.UnloadingBlocksScene)
            {
                _sceneOp = null;
                UnloadTemporaryScene();
                if (_backfillState != BackfillState.Idle) return;
            }

            var queued = _queued;
            _queued = null;
            if (queued is not null) BeginLoad(queued);
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("ClassicBlockInjector.TickPendingBackfill",
                $"[ClassicBlockInjector] phase=Backfill failed reason={Describe(exception)}");
        }
    }

    private static void UnloadTemporaryScene()
    {
        if (!_sceneToUnload.IsValid() || !_sceneToUnload.isLoaded)
        {
            _sceneToUnload = default;
            _backfillState = BackfillState.Idle;
            return;
        }
        _sceneOp = SceneManager.UnloadSceneAsync(_sceneToUnload);
        if (_sceneOp is not null) _sceneToUnload = default;
    }

    private static void ReportUnresolved(BackfillRequest request, string reason)
    {
        foreach (var kind in request.Missing)
            Log("Backfill", request.Island, kind, $"failed reason={reason}", warning: true);
    }

    private static void ReportSkipped(BackfillRequest request, string reason)
    {
        foreach (var kind in request.Missing)
            Log("Backfill", request.Island, kind, $"skipped reason={reason}");
    }

    private static void Backfill(BackfillRequest request, bool scanBlocksScene, bool finalAttempt)
    {
        var previous = _context;
        _context = request.Context;
        try
        {
            var level = request.Level;
            var roots = level.gameObject.scene.GetRootGameObjects();
            List<Interval>? occupied = null;
            for (var i = 0; i < request.Missing.Count;)
            {
                var kind = request.Missing[i];
                try
                {
                    if (IsBackfillPresent(roots, kind) || IsUnlocked(kind, request))
                    {
                        if (kind == ClassicBlockKind.HermitHouseFire)
                            RuntimeServices.Berserkers?.RecordHermitPlacement(request.Island);
                        Log("Backfill", request.Island, kind, "skipped reason=AlreadyPresentOrUnlocked");
                    }
                    else
                    {
                        var (template, source) = Resolve(kind, scanBlocksScene);
                        if (!InteropAccessor.IsAlive(template))
                        {
                            var reason = finalAttempt ? "failed reason=TemplateUnavailable" : "skipped reason=WaitingForBlocksScene";
                            Log("Backfill", request.Island, kind, $"source={source} {reason}", warning: finalAttempt);
                            i++;
                            continue;
                        }
                        occupied ??= MeasureOccupancy(roots);
                        PlaceBackfill(level, request.Island, kind, template!, source, occupied);
                    }
                }
                catch (Exception exception)
                {
                    Log("Backfill", request.Island, kind, $"failed reason={Describe(exception)}", warning: true);
                }
                request.Missing.RemoveAt(i);
            }
        }
        finally
        {
            _context = previous;
        }
    }

    private static bool IsBackfillPresent(IEnumerable<GameObject> roots, ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.UnlockNewRulerStatue => Contains<UnlockNewRulerStatue>(roots, _ => true),
        ClassicBlockKind.ChangeRulerShop => Contains<ChangeRulerShop>(roots, _ => true),
        ClassicBlockKind.ChangeItemOfPowerShop => Contains<ChangeItemOfPowerShop>(roots, _ => true),
        ClassicBlockKind.HermitHouseFire => Contains<Hermit>(roots, hermit => hermit.Type == Hermit.HermitType.Fire) ||
            Contains<Transform>(roots, node => IsFireHouseName(node.gameObject)),
        _ => Contains<ItemOfPowerReward>(roots, reward => reward._rewardType == ArtifactType(kind) && !IsHint(reward.gameObject)) ||
            (kind == ClassicBlockKind.ThorItem && (Contains<ThorPuzzleHammer>(roots, puzzle => !IsHint(puzzle.gameObject)) ||
                Contains<ThorPuzzleController>(roots, puzzle => !IsHint(puzzle.gameObject)) ||
                Contains<ThorPuzzleStatue>(roots, puzzle => !IsHint(puzzle.gameObject)))) ||
            (kind == ClassicBlockKind.HeimdalItem && Contains<HeimdallPuzzleHorn>(roots, puzzle => !IsHint(puzzle.gameObject))) ||
            Contains<Transform>(roots, node => IsPuzzleName(node.gameObject, kind) && !IsHint(node.gameObject))
    };

    private static bool Contains<T>(IEnumerable<GameObject> roots, Func<T, bool> predicate) where T : Component
    {
        foreach (var root in roots)
            foreach (var component in root.GetComponentsInChildren<T>(true))
                if (InteropAccessor.IsAlive(component) && predicate(component)) return true;
        return false;
    }

    private static bool IsUnlocked(ClassicBlockKind kind, BackfillRequest request)
    {
        if (kind == ClassicBlockKind.UnlockNewRulerStatue)
        {
            var model = request.Island == 1 ? MonarchType.Gebel : MonarchType.Zangetsu;
            var statuses = request.Save.rulerStatuses;
            return InteropAccessor.IsAlive(statuses) && (int)model < statuses.Length &&
                request.Save.GetRulerStatus(model).lockState == Player.LockState.Unlocked;
        }
        var item = ArtifactType(kind);
        return item != ItemType.None && ArtifactPatches.IsArtifactUnlocked(item);
    }

    private static List<Interval> MeasureOccupancy(IEnumerable<GameObject> roots)
    {
        var occupied = new List<Interval>();
        var seen = new HashSet<int>();
        foreach (var root in roots)
        {
            Add(root.GetComponentsInChildren<Castle>(true), 10f);
            Add(root.GetComponentsInChildren<Wall>(true), 3f);
            Add(root.GetComponentsInChildren<Portal>(true), 6f);
            Add(root.GetComponentsInChildren<CliffPortalState>(true), 8f);
            Add(root.GetComponentsInChildren<HermesDock>(true), 6f);
            Add(root.GetComponentsInChildren<Shipyard>(true), 6f);
            Add(root.GetComponentsInChildren<Farmhouse>(true), 5f);
            Add(root.GetComponentsInChildren<Farmland>(true), 5f);
            Add(root.GetComponentsInChildren<Transform>(true).Where(node => InteropAccessor.IsAlive(node) &&
                (HasName(node.gameObject, "Cliff") || HasName(node.gameObject, "Dock"))), 6f);
            Add(root.GetComponentsInChildren<Payable>(true), 3f);
            Add(root.GetComponentsInChildren<SteedSpawn>(true), 3f);
        }
        return occupied;

        void Add<T>(IEnumerable<T> components, float radius) where T : Component
        {
            foreach (var component in components)
            {
                if (!InteropAccessor.IsAlive(component) || !seen.Add(component.GetInstanceID())) continue;
                var x = component.transform.position.x;
                var left = x - radius;
                var right = x + radius;
                foreach (var collider in component.GetComponentsInChildren<Collider2D>(false))
                {
                    if (!InteropAccessor.IsAlive(collider) || !collider.enabled || collider.isTrigger) continue;
                    var bounds = collider.bounds;
                    left = MathF.Min(left, bounds.min.x);
                    right = MathF.Max(right, bounds.max.x);
                }
                occupied.Add(new Interval(left, right));
            }
        }
    }

    private static void PlaceBackfill(Level level, int island, ClassicBlockKind kind, LevelBlock template, string source,
        List<Interval> occupied)
    {
        var ground = level.GroundCollider;
        var center = level.transform.position.x;
        var bounds = InteropAccessor.IsAlive(ground) ? ground.bounds : default;
        var halfWidth = level.levelWidth * 0.5f;
        var left = bounds.size.x > 0f ? bounds.min.x : center - halfWidth;
        var right = bounds.size.x > 0f ? bounds.max.x : center + halfWidth;
        var edges = level._levelEdges;
        if (InteropAccessor.IsAlive(edges) && edges.min < 0 && edges.max > 0)
        {
            left = MathF.Max(left, edges.min);
            right = MathF.Min(right, edges.max);
        }
        var preferred = kind is ClassicBlockKind.ChangeRulerShop or ClassicBlockKind.ChangeItemOfPowerShop
            ? LevelBlockSide.Left : LevelBlockSide.Right;
        if (!TryFindGap(template, occupied, left, right, preferred, out var x))
        {
            Log("Backfill", island, kind, $"source={source} template={Ascii(template.name)} failed reason=NoSafeGap", warning: true);
            return;
        }

        ClassicVfxPoolHelper.PrewarmStatue(template);
        var oldStatues = kind == ClassicBlockKind.UnlockNewRulerStatue
            ? SceneStatues(level).Select(statue => statue.GetInstanceID()).ToHashSet() : null;
        occupied.Add(BlockInterval(template, x));
        template.CloneInto(level, x);
        if (kind == ClassicBlockKind.HermitHouseFire) RuntimeServices.Berserkers?.RecordHermitPlacement(island);
        if (oldStatues is not null)
        {
            foreach (var statue in SceneStatues(level))
            {
                if (oldStatues.Contains(statue.GetInstanceID())) continue;
                ClassicVfxPoolHelper.EnsurePool(statue.swapRulerEffect);
                ClassicVfxPoolHelper.EnsurePool(statue.swapRulerEffectPlayer);
                statue.SetRuler(island);
            }
        }
        LogPlacement("Backfill", island, kind, source, template, "CloneInto", x);
    }

    private static IEnumerable<UnlockNewRulerStatue> SceneStatues(Level level)
    {
        foreach (var root in level.gameObject.scene.GetRootGameObjects())
            foreach (var statue in root.GetComponentsInChildren<UnlockNewRulerStatue>(true))
                if (InteropAccessor.IsAlive(statue)) yield return statue;
    }

    private static string Describe(Exception exception) => $"{exception.GetType().Name} {Ascii(exception.Message)}";

    private static void LogPlacement(string phase, int island, ClassicBlockKind kind, string source,
        LevelBlock template, string method, float x) =>
        Log(phase, island, kind,
            $"source={source} template={Ascii(template.name)} method={method} posX={x.ToString("0.##", CultureInfo.InvariantCulture)}");

    private static void Log(string phase, int island, ClassicBlockKind kind, string detail, bool warning = false)
    {
        var message = $"[ClassicBlockInjector] phase={phase} island={island + 1} kind={kind} {detail}";
        if (warning) RuntimeServices.Log?.LogWarning(message);
        else RuntimeServices.Log?.LogInfo(message);
    }
}
