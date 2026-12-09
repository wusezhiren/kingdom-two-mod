using System.Globalization;
using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using ItemType = ItemOfPower.ItemType;
using HermitType = Hermit.HermitType;
using Deity = Statue.Deity;

namespace KingdomThreeIslands.Patches;

internal enum ClassicBlockKind
{
    UnlockNewRulerStatue,
    ChangeRulerShop,
    ChangeItemOfPowerShop,
    ThorItem,
    HeimdalItem,
    HelItem,
    HermitHouseFire,
    Quarry,
    IronMine,
    StatueArcher,
    StatueWorker,
    StatueFarmer,
    StatueKnight,
    HermitHouseBallista,
    HermitHouseBaker,
    HermitHouseKnight,
    HermitHouseHorsekeeper,
    HermitHouseHorn,
    UnlockGebelStatue,
    UnlockZangetsuStatue
}

/// <summary>瑙ｆ瀽缁忓吀鎴樺焦璺ㄧ敓鎬佹ā鏉匡紝缁熶竴甯冨眬鎶曟斁涓庢棫妗ｈˉ鏀俱€?/summary>
internal static class ClassicBlockInjector
{
    private const string DefaultBlocksSceneName = "LevelBlocks";
    private const float CenterClearance = 22f;
    private const float EdgeClearance = 16f;
    private const float GapPadding = 2f;
    private const float BackfillMinimumPadding = 0.5f;
    private const float MaxObstacleSpan = 48f;
    private const float MaxObstacleHeight = 96f;
    private const float MaxSearchReach = 512f;
    private const float ForestItemHalfWidth = 1.2f;
    private static readonly float[] GapPaddings = { GapPadding, 1f, BackfillMinimumPadding, 0.1f, 0f };
    private static readonly ClassicBlockKind[] SandboxTerrainBlocks =
    {
        ClassicBlockKind.Quarry, ClassicBlockKind.StatueWorker, ClassicBlockKind.StatueFarmer,
        ClassicBlockKind.HermitHouseHorsekeeper, ClassicBlockKind.HermitHouseHorn, ClassicBlockKind.HermitHouseBaker,
        ClassicBlockKind.IronMine, ClassicBlockKind.StatueArcher, ClassicBlockKind.StatueKnight,
        ClassicBlockKind.HermitHouseBallista, ClassicBlockKind.HermitHouseKnight
    };
    private static readonly Dictionary<ClassicBlockKind, LevelBlock> Templates = new();
    private static readonly HashSet<int> StandaloneTemplates = new();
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
    private static SceneHandle _footprintScene;
    private static readonly List<Interval> SessionFootprints = new();
    private static BackfillRequest? _deferredGeneration;
    private static float _nextAutoBackfill;
    private static float _nextAutoLog;
    private static float _auditAt;
    private static bool _audited;
    private static float _castleRefreshAt;
    private static float _castleRefreshDeadline;
    private static bool _castleRefreshPending;
    private static bool _castleRefreshRunning;
    private static float _griffinAt;
    private static bool _griffinGiven;
    private static SceneHandle _griffinScene;
    private static float _griffinDeadline;
    private static int _griffinAttempts;
    private static bool _griffinSpawnRequested;
    private static Steed? _griffinInstance;
    private static float _griffinInstanceAt;
    private static SceneHandle _forestSweepScene;
    private static float _forestSweepUntil;
    private static float _forestSweepNextAt;
    private static int _forestSweepCleared;
    private static float _nextCabinRepairAt;
    private static float _nextShieldRepairAt;
    private static readonly HashSet<int> ShieldInitialized = new();
    private static readonly HashSet<int> CabinRepairLogs = new();
    private static readonly HashSet<int> CabinDefectLogs = new();

    private enum BackfillState { Idle, LoadingBlocksScene, UnloadingBlocksScene }
    private sealed record TemplateContext(SceneHandle GameplaySceneHandle, string BlocksSceneName, Scene BlocksScene);
    private sealed record BackfillRequest(Level Level, CampaignSaveData Save, int Island, TemplateContext Context,
        List<BackfillTarget> Missing);
    internal readonly record struct BackfillTarget(ClassicBlockKind Kind, SteedType? Steed = null)
    {
        public static implicit operator BackfillTarget(ClassicBlockKind kind) => new(kind);
        public override string ToString() => Steed?.ToString() ?? Kind.ToString();
    }
    private readonly record struct Interval(float Left, float Right);
    private readonly record struct PendingPlacement(BackfillTarget Target, LevelBlock Template, string Source, int Width);

    private sealed record GenerationState(TemplateContext? Context, ConfigurationState? Configuration);

    private sealed class ConfigurationState(LevelConfig config)
    {
        private readonly int _width = config.minLevelWidth;

        internal void Restore() => config.minLevelWidth = _width;
    }

    [HarmonyPatch(typeof(Level), nameof(Level.GenerateInternal), typeof(LevelConfig), typeof(int))]
    private static class GenerateInternalPatch
    {
        private static void Prefix(Level __instance, LevelConfig __0, out GenerationState? __state)
        {
            __state = new GenerationState(_context, null);
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            try
            {
                _context = CreateContext(__instance, __instance._loadedBlocksScene);
            }
            catch (Exception exception)
            {
                RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] phase=Generate failed reason={Describe(exception)}");
            }

            if (!RuntimeServices.IsIsland1SandboxEnabled || !InteropAccessor.IsAlive(__0) ||
                SteedPoolLayoutPatch.ResolveIslandIndex(__0) != 0) return;

            try
            {
                var configuration = new ConfigurationState(__0);
                __state = __state with { Configuration = configuration };
                var originalWidth = __0.minLevelWidth;
                __0.minLevelWidth = Math.Max(originalWidth, 800);
                RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] phase=Generate island=1 sandboxConfig width={originalWidth}->{__0.minLevelWidth}");
            }
            catch (Exception exception)
            {
                RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] phase=Generate island=1 sandboxConfig failed reason={Describe(exception)}");
            }
        }

        private static Exception? Finalizer(Exception? __exception, GenerationState? __state)
        {
            try
            {
                __state?.Configuration?.Restore();
            }
            catch (Exception exception)
            {
                RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] phase=Generate island=1 sandboxConfig restore failed reason={Describe(exception)}");
            }
            finally
            {
                _context = __state?.Context;
            }
            return __exception;
        }
    }
    internal static bool IsSandboxIsland(int island) =>
        island == 0 && RuntimeServices.IsIsland1SandboxEnabled && CampaignPatches.IsClassicBiomeActive();

    [HarmonyPatch(typeof(LevelLayout), nameof(LevelLayout.Generate), typeof(LevelConfig))]
    private static class SandboxLayoutPatch
    {
        private static void Postfix(LevelLayout __instance, LevelConfig __0)
        {
            if (!TryGetGenerationIsland(__instance, __0, out var island) || !IsSandboxIsland(island)) return;
            foreach (var kind in SandboxTerrainBlocks)
                PlaceGenerated(__instance, __0, island, kind, PreferredSide(kind));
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
        if (ResourceCache.TryGetValue(path, out var prefab) && prefab != null) return prefab;
        try
        {
            var loaded = Resources.Load<GameObject>(path);
            if (loaded != null) ResourceCache[path] = loaded;
            return loaded;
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

    private static TechnologyAge? BuildingAge(ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.Quarry => TechnologyAge.Stone,
        ClassicBlockKind.IronMine => TechnologyAge.Iron,
        _ => null
    };

    private static Deity? StatueDeity(ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.StatueArcher => Deity.Archer,
        ClassicBlockKind.StatueWorker => Deity.Worker,
        ClassicBlockKind.StatueFarmer => Deity.Farmer,
        ClassicBlockKind.StatueKnight => Deity.Knight,
        _ => null
    };

    private static HermitType? CabinHermit(ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.HermitHouseBallista => HermitType.Ballista,
        ClassicBlockKind.HermitHouseBaker => HermitType.Baker,
        ClassicBlockKind.HermitHouseKnight => HermitType.Knight,
        ClassicBlockKind.HermitHouseHorsekeeper => HermitType.Horse,
        ClassicBlockKind.HermitHouseHorn => HermitType.Horn,
        ClassicBlockKind.HermitHouseFire => HermitType.Fire,
        _ => null
    };

    private static MonarchType? StatueRuler(ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.UnlockGebelStatue => MonarchType.Gebel,
        ClassicBlockKind.UnlockZangetsuStatue => MonarchType.Zangetsu,
        _ => null
    };

    private static LevelBlockSide PreferredSide(ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.ChangeRulerShop or ClassicBlockKind.ChangeItemOfPowerShop or ClassicBlockKind.Quarry or
            ClassicBlockKind.StatueWorker or ClassicBlockKind.StatueFarmer or ClassicBlockKind.HermitHouseHorsekeeper or
            ClassicBlockKind.HermitHouseHorn or ClassicBlockKind.HermitHouseBaker => LevelBlockSide.Left,
        _ => LevelBlockSide.Right
    };

    private static LevelBlockGroup BlockGroup(ClassicBlockKind kind) => kind switch
    {
        ClassicBlockKind.UnlockNewRulerStatue or ClassicBlockKind.UnlockGebelStatue or ClassicBlockKind.UnlockZangetsuStatue =>
            LevelBlockGroup.UnlockNewRulerStatue,
        ClassicBlockKind.Quarry => LevelBlockGroup.Quarry,
        ClassicBlockKind.IronMine => LevelBlockGroup.Mine,
        ClassicBlockKind.StatueArcher => LevelBlockGroup.StatueArcher,
        ClassicBlockKind.StatueWorker => LevelBlockGroup.StatueWorker,
        ClassicBlockKind.StatueFarmer => LevelBlockGroup.StatueFarmer,
        ClassicBlockKind.StatueKnight => LevelBlockGroup.StatueKnight,
        ClassicBlockKind.HermitHouseBallista => LevelBlockGroup.HermitHouseBallista,
        ClassicBlockKind.HermitHouseBaker => LevelBlockGroup.HermitHouseBaker,
        ClassicBlockKind.HermitHouseKnight => LevelBlockGroup.HermitHouseKnight,
        ClassicBlockKind.HermitHouseHorsekeeper => LevelBlockGroup.HermitHouseHorsekeeper,
        ClassicBlockKind.HermitHouseHorn => LevelBlockGroup.HermitHouseHorn,
        ClassicBlockKind.HermitHouseFire => LevelBlockGroup.HermitHouseFire,
        _ => LevelBlockGroup.Statues
    };

    private static LevelBlockGroup BlockGroupForAge(TechnologyAge age) => age switch
    {
        TechnologyAge.Stone => LevelBlockGroup.Quarry,
        TechnologyAge.Iron => LevelBlockGroup.Mine,
        _ => LevelBlockGroup.Statues
    };

    private static (GameObject? Target, int Rank) Match(GameObject root, ClassicBlockKind kind)
    {
        if (BuildingAge(kind) is { } age)
            return Target(root.GetComponentsInChildren<EraUpgradeBuilding>(true).FirstOrDefault(item =>
                InteropAccessor.IsAlive(item) && item.techAge == age));
        if (StatueDeity(kind) is { } deity)
            return Target(root.GetComponentsInChildren<Statue>(true).FirstOrDefault(item =>
                InteropAccessor.IsAlive(item) && item.deity == deity));
        if (StatueRuler(kind) is { } ruler)
            return Target(root.GetComponentsInChildren<UnlockNewRulerStatue>(true).FirstOrDefault(item =>
                InteropAccessor.IsAlive(item) && item.rulerToUnlock == ruler));
        if (CabinHermit(kind) is { } hermitType)
        {
            var cabin = root.GetComponentsInChildren<Cabin>(true).FirstOrDefault(item =>
                InteropAccessor.IsAlive(item) && item.hermitType == hermitType);
            if (InteropAccessor.IsAlive(cabin) || kind != ClassicBlockKind.HermitHouseFire) return Target(cabin);
        }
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

    internal static IEnumerable<LevelBlock> LoadedSceneBlocks() =>
        SceneBlocks(_context is { BlocksScene: var scene } && scene.IsValid()
            ? scene : SceneManager.GetSceneByName(_context?.BlocksSceneName ?? DefaultBlocksSceneName));

    private static IEnumerable<LevelBlock> SceneBlocks(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) yield break;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var block in root.GetComponentsInChildren<LevelBlock>(true))
                if (IsTemplateSource(block)) yield return block;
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
        var preferred = StatueRuler(kind).HasValue || kind is ClassicBlockKind.UnlockNewRulerStatue or ClassicBlockKind.ChangeRulerShop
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
        ClassicBlockKind.Quarry or ClassicBlockKind.IronMine => Loaded<EraUpgradeBuilding>(),
        _ when StatueDeity(kind).HasValue => Loaded<Statue>(),
        _ when CabinHermit(kind).HasValue => Loaded<Cabin>().Concat(
            kind == ClassicBlockKind.HermitHouseFire ? Loaded<Payable>().Where(IsFireHouseName) : Enumerable.Empty<GameObject>()),
        ClassicBlockKind.ChangeRulerShop => Loaded<ChangeRulerShop>(),
        ClassicBlockKind.ChangeItemOfPowerShop => Loaded<ChangeItemOfPowerShop>(),
        ClassicBlockKind.ThorItem => Loaded<ItemOfPowerReward>().Concat(Loaded<ThorPuzzleHammer>())
            .Concat(Loaded<ThorPuzzleController>()).Concat(Loaded<ThorPuzzleStatue>()),
        ClassicBlockKind.HeimdalItem => Loaded<ItemOfPowerReward>().Concat(Loaded<HeimdallPuzzleHorn>()),
        _ => Loaded<ItemOfPowerReward>()
    };

    private static (LevelBlock? Template, string Source) Resolve(ClassicBlockKind kind, bool scanBlocksScene)
    {
        if (Templates.TryGetValue(kind, out var template) && InteropAccessor.IsAlive(template)) return (template, "Cached");

        var source = "BlocksScene";
        // 涓ゅ骇闆曞儚浣跨敤鍚屼竴鍘熺敓鏉ユ簮锛屽厠闅嗕箣鍚庡啀缁戝畾鍚勮嚜鍚涗富銆?
        var sourceKind = StatueRuler(kind).HasValue ? ClassicBlockKind.UnlockNewRulerStatue : kind;
        var original = scanBlocksScene ? FindBest(LoadedSceneBlocks().Select(block => block.gameObject), sourceKind) : null;
        if (!InteropAccessor.IsAlive(original) && BuildingAge(kind) is { } age)
        {
            // 閲囩煶鍦?閾佺熆甯告潵鑷嫭绔嬪缓绛戦鍒朵綋锛涗紭鍏堟壘甯?Quarry/Mine 鍒嗙粍鐨勫師鐢?LevelBlock銆?
            var group = BlockGroupForAge(age);
            var grouped = Resources.FindObjectsOfTypeAll<LevelBlock>().FirstOrDefault(block => IsTemplateSource(block) &&
                (block.groupOne == group || block.groupTwo == group || block.groupThree == group));
            if (InteropAccessor.IsAlive(grouped))
            {
                source = "GroupScan";
                original = grouped!.gameObject;
            }
        }
        if (!InteropAccessor.IsAlive(original))
        {
            source = "BiomeAssets";
            original = FindBiomeTemplate(sourceKind);
        }
        if (!InteropAccessor.IsAlive(original))
        {
            source = "LoadedMemory";
            original = FindBest(Loaded<LevelBlock>().Concat(LoadedTargets(sourceKind)), sourceKind);
        }
        if (!InteropAccessor.IsAlive(original) && (int)sourceKind < ResourcePaths.Length)
        {
            source = "ResourcesLoad";
            foreach (var path in ResourcePaths[(int)sourceKind])
            {
                var prefab = LoadResource(path);
                if (!IsTemplateSource(prefab)) continue;
                var match = Match(prefab!, sourceKind).Target;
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

    internal static LevelBlock? GetTemplate(ClassicBlockKind kind)
    {
        var (template, _) = Resolve(kind, false);
        return InteropAccessor.IsAlive(template) ? template : null;
    }

    /// <summary>鍥炲～闃舵鍙兘璺宠繃鍒囨崲鍟嗗簵锛岄渶瑕佹椂涓哄師鐗?ShopPlanner 涓诲姩瑙ｆ瀽涓€娆℃ā鏉裤€?/summary>
    internal static LevelBlock? EnsureTemplate(ClassicBlockKind kind)
    {
        var (template, source) = Resolve(kind, scanBlocksScene: true);
        if (!InteropAccessor.IsAlive(template))
        {
            RuntimeServices.Log?.LogWarning(
                $"[ClassicBlockInjector] template unavailable kind={kind} source={source}");
            return null;
        }
        RuntimeServices.Log?.LogInfo(
            $"[ClassicBlockInjector] template ready kind={kind} source={source} name={Ascii(template!.name)}");
        return template;
    }

    /// <summary>鐩存帴鏌ユ壘鍙氦缁?ShopPlanner.Instantiate 鐨勫師鐢熷晢搴楅鍒跺搧銆?/summary>
    internal static GameObject? FindShopPrefab(ClassicBlockKind kind)
    {
        if (kind is not (ClassicBlockKind.ChangeRulerShop or ClassicBlockKind.ChangeItemOfPowerShop)) return null;

        var paths = (int)kind < ResourcePaths.Length ? ResourcePaths[(int)kind] : Array.Empty<string>();
        foreach (var path in paths)
        {
            var prefab = LoadResource(path);
            if (!InteropAccessor.IsAlive(prefab)) continue;
            var shop = FindShopComponent(prefab!.gameObject, kind);
            if (InteropAccessor.IsAlive(shop)) return shop!.gameObject;
        }

        var template = FindBiomeTemplate(kind);
        if (InteropAccessor.IsAlive(template))
        {
            var shop = FindShopComponent(template!, kind);
            if (InteropAccessor.IsAlive(shop)) return shop!.gameObject;
        }

        foreach (var candidate in LoadedTargets(kind))
        {
            var shop = FindShopComponent(candidate, kind);
            if (InteropAccessor.IsAlive(shop)) return shop!.gameObject;
        }
        return null;
    }

    private static Component? FindShopComponent(GameObject root, ClassicBlockKind kind)
    {
        if (!InteropAccessor.IsAlive(root)) return null;
        if (kind == ClassicBlockKind.ChangeRulerShop) return root.GetComponentInChildren<ChangeRulerShop>(true);
        return root.GetComponentInChildren<ChangeItemOfPowerShop>(true);
    }

    private static GameObject TemplateRoot(GameObject candidate, GameObject target)
    {
        var block = target.GetComponentInParent<LevelBlock>(true);
        return IsTemplateSource(block) ? block.gameObject : candidate;
    }

    private static Transform TemplateContainer()
    {
        if (!InteropAccessor.IsAlive(_templateContainer))
        {
            var container = new GameObject("KingdomThreeIslandsBlockTemplates");
            container.SetActive(false);
            container.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(container);
            _templateContainer = container.transform;
        }
        return _templateContainer!;
    }

    private static LevelBlock CreateTemplate(GameObject original, ClassicBlockKind kind)
    {
        var container = TemplateContainer();
        var sourceBlock = original.GetComponentInParent<LevelBlock>(true);
        LevelBlock block;
        if (IsTemplateSource(sourceBlock))
        {
            var clone = UnityEngine.Object.Instantiate(sourceBlock.gameObject, container, false);
            clone.SetActive(true);
            block = clone.GetComponent<LevelBlock>();
        }
        else
        {
            // 淇濈暀鐙珛寤虹瓚鍘熸湁鐨勭鍦伴珮搴﹀拰娓叉煋娣卞害銆?
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] standalone template kind={kind} source={Ascii(original.name)} " +
                $"root={Ascii(original.transform.root.name)} parent={(original.transform.parent ? Ascii(original.transform.parent.name) : "none")}");
            var wrapper = new GameObject(original.name + "Block");
            wrapper.transform.SetParent(container, false);
            var clone = UnityEngine.Object.Instantiate(original, wrapper.transform, false);
            var position = original.transform.localPosition;
            clone.transform.localPosition = new Vector3(0f, position.y, position.z);
            clone.SetActive(true);
            block = wrapper.AddComponent<LevelBlock>();
            block.groupOne = BuildingAge(kind) is { } age ? BlockGroupForAge(age) : BlockGroup(kind);
            StandaloneTemplates.Add(block.GetInstanceID());
        }

        if (StatueRuler(kind) is { } ruler)
        {
            var suffix = "_" + ruler;
            block.gameObject.name += suffix;
            var statue = block.GetComponentInChildren<UnlockNewRulerStatue>(true);
            if (InteropAccessor.IsAlive(statue))
            {
                if (!InteropAccessor.SameNativeObject(statue!.gameObject, block.gameObject)) statue.gameObject.name += suffix;
                statue.rulerToUnlock = ruler;
            }
        }
        CalibrateTemplate(block, kind.ToString());
        return block;
    }

    internal static LevelBlock CloneSteedTemplate(LevelBlock source, SteedType type, Steed? replacement = null)
    {
        var container = TemplateContainer();
        var clone = UnityEngine.Object.Instantiate(source.gameObject, container, false);
        clone.name = source.name + "_" + type;
        clone.SetActive(true);
        var block = clone.GetComponent<LevelBlock>();
        var spawn = block.GetComponentInChildren<SteedSpawn>(true);
        if (InteropAccessor.IsAlive(spawn) && InteropAccessor.IsAlive(spawn!.steeds))
        {
            var sourceSteeds = spawn.steeds;
            var clonedSteeds = new List<Steed>();
            if (InteropAccessor.IsAlive(replacement)) clonedSteeds.Add(replacement!);
            else
                foreach (var steed in sourceSteeds)
                    if (InteropAccessor.IsAlive(steed)) clonedSteeds.Add(steed);

            for (var i = 0; i < clonedSteeds.Count; i++)
            {
                var steed = clonedSteeds[i];
                if (!steed.gameObject.scene.IsValid()) continue;
                clonedSteeds[i] = UnityEngine.Object.Instantiate(steed.gameObject, container, false).GetComponent<Steed>();
            }
            if (InteropAccessor.IsAlive(replacement) || clonedSteeds.Count > 0) spawn.steeds = clonedSteeds.ToArray();
        }
        CalibrateTemplate(block, type.ToString());
        return block;
    }

    private static void CalibrateTemplate(LevelBlock block, string kind)
    {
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

        // 鐙珛寤虹瓚鏂版寕杞界殑 LevelBlock 缂哄皯鍘熺敓搴忓垪鍖栨暟鎹紝鍘熺敓灏哄璁＄畻鍙兘瓒婄晫銆?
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
    }

    private static void ComputeFallbackDimensions(LevelBlock block)
    {
        var root = block.transform;
        var left = float.PositiveInfinity;
        var right = float.NegativeInfinity;

        // 妯℃澘瀹瑰櫒鏈縺娲伙紝Renderer.bounds 鍙兘涓虹┖锛屾敼鐢ㄧ簿鐏佃嚜韬殑灞€閮ㄨ竟鐣屻€?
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
            return PlaceGeneratedTemplate(layout, config, template!, island, kind, source, preferred);
        }
        catch (Exception exception)
        {
            Log("Generate", island, kind, $"failed reason={Describe(exception)}", warning: true);
            return false;
        }
    }

    internal static bool PlaceGeneratedTemplate(LevelLayout layout, LevelConfig config, LevelBlock template, int island,
        BackfillTarget kind, string source, LevelBlockSide preferred)
    {
            if (!TryPlaceInLayout(layout, config, template, island, kind, source, preferred)) return false;
            var blocks = new Il2CppSystem.Collections.Generic.List<LevelBlock>();
            if (InteropAccessor.IsAlive(layout.blocks))
                foreach (var block in layout.blocks) blocks.Add(block);
            blocks.Add(template);
            layout.blocks = blocks;
            return true;
    }

    private static bool TryPlaceInLayout(LevelLayout layout, LevelConfig config, LevelBlock template, int island,
        BackfillTarget kind, string source, LevelBlockSide preferred)
    {
        if (IsSandboxIsland(island))
        {
            // 鐢熸垚鏈?layout 鍧愭爣涓庡湴褰㈡暎甯冮『搴忎笉鍙潬锛氱粺涓€寤跺悗鍒板叧鍗″姞杞藉悗鐨勫洖濉樁娈碉紝
            // 鍦ㄤ笘鐣屽潗鏍囧唴鎶曟斁锛屽苟鍦ㄦ姇鏀惧墠鎸傝捣鏍戞湪銆佹姇鏀惧悗鎭㈠銆?
            Log("Generate", island, kind, $"source={source} deferred reason=BackfillAfterLoad");
            return false;
        }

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

        if (InsertIntoGapFallback(layout, template, island, kind, source, preferred, out var position))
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

    private static bool InsertIntoGapFallback(LevelLayout layout, LevelBlock template, int island, BackfillTarget kind,
        string source, LevelBlockSide preferred, out float position)
    {
        var occupied = new List<Interval>();
        var safeLeftEdge = float.NegativeInfinity;
        var safeRightEdge = float.PositiveInfinity;
        foreach (var placement in layout.layout)
        {
            if (!InteropAccessor.IsAlive(placement) || !InteropAccessor.IsAlive(placement.block)) continue;
            var interval = BlockInterval(placement.block, placement.position);
            occupied.Add(interval);
            var block = placement.block;
            if (HasGroup(block, LevelBlockGroup.EndLeft) || HasGroup(block, LevelBlockGroup.BeachLeft) ||
                HasGroup(block, LevelBlockGroup.CliffLeft) || HasGroup(block, LevelBlockGroup.SkullCliffLeft))
                safeLeftEdge = MathF.Max(safeLeftEdge, interval.Right);
            if (HasGroup(block, LevelBlockGroup.EndRight) || HasGroup(block, LevelBlockGroup.BeachRight) ||
                HasGroup(block, LevelBlockGroup.CliffRight) || HasGroup(block, LevelBlockGroup.SkullCliffRight))
                safeRightEdge = MathF.Min(safeRightEdge, interval.Left);
        }

        if (!float.IsFinite(safeLeftEdge) || !float.IsFinite(safeRightEdge) || safeLeftEdge >= safeRightEdge)
        {
            safeLeftEdge = occupied.Count == 0 ? -MaxSearchReach : occupied.Min(span => span.Left);
            safeRightEdge = occupied.Count == 0 ? MaxSearchReach : occupied.Max(span => span.Right);
        }
        if (!TryFindGapWithPaddings(template, occupied, 0f, safeLeftEdge, safeRightEdge, preferred, out position))
        {
            LogGapFailure("Generate", island, kind, source, template, occupied, safeLeftEdge, safeRightEdge);
            return false;
        }

        var index = 0;
        while (index < layout.layout.Count && layout.layout[index].position <= position) index++;
        layout.layout.Insert(index, new LevelBlockPlacement(template, position, false));
        return true;
    }

    private static bool TryFindGapWithPaddings(LevelBlock template, List<Interval> occupied, float center,
        float leftEdge, float rightEdge, LevelBlockSide preferred, out float position)
    {
        foreach (var padding in GapPaddings)
            if (TryFindGap(template, occupied, center, leftEdge, rightEdge, preferred, padding, out position)) return true;
        position = 0f;
        return false;
    }

    private static bool TryFindGap(LevelBlock template, List<Interval> occupied, float center, float leftEdge,
        float rightEdge, LevelBlockSide preferred, float padding, out float position)
    {
        var offset = template.GetLeft();
        var width = template.GetWidth();
        if (!float.IsFinite(offset) || !float.IsFinite(width) || width <= 0)
        {
            position = 0f;
            return false;
        }

        for (var pass = 0; pass < 2; pass++)
        {
            var right = (preferred == LevelBlockSide.Right) == (pass == 0);
            var reach = (right ? rightEdge - center : center - leftEdge) - EdgeClearance;
            if (!float.IsFinite(reach)) reach = MaxSearchReach - EdgeClearance;
            if (reach <= CenterClearance + padding) continue;
            if (right)
            {
                var from = center + CenterClearance + padding;
                var to = center + reach - padding;
                foreach (var gap in FreeGaps(occupied, from, to, padding))
                {
                    if (gap.Right - gap.Left + 0.01f < width) continue;
                    position = gap.Left - offset;
                    return true;
                }
            }
            else
            {
                var from = center - reach + padding;
                var to = center - CenterClearance - padding;
                foreach (var gap in FreeGaps(occupied, from, to, padding).OrderByDescending(gap => gap.Right))
                {
                    if (gap.Right - gap.Left + 0.01f < width) continue;
                    position = gap.Right - width - offset;
                    return true;
                }
            }
        }

        position = 0f;
        return false;
    }

    private static List<Interval> FreeGaps(List<Interval> occupied, float from, float to, float padding)
    {
        var gaps = new List<Interval>();
        if (!(to > from)) return gaps;
        var spans = occupied
            .Where(span => float.IsFinite(span.Left) && float.IsFinite(span.Right) && span.Right > span.Left)
            .Select(span => new Interval(span.Left - padding, span.Right + padding))
            .Where(span => span.Right > from && span.Left < to)
            .OrderBy(span => span.Left)
            .ToList();
        var cursor = from;
        foreach (var span in spans)
        {
            if (span.Left > cursor) gaps.Add(new Interval(cursor, MathF.Min(span.Left, to)));
            cursor = MathF.Max(cursor, span.Right);
            if (cursor >= to) break;
        }
        if (cursor < to) gaps.Add(new Interval(cursor, to));
        return gaps;
    }

    private static bool TryFindLeastOverlap(LevelBlock template, List<Interval> occupied, float center,
        float leftEdge, float rightEdge, LevelBlockSide preferred, out float position)
    {
        var offset = template.GetLeft();
        var width = template.GetWidth();
        position = 0f;
        if (!float.IsFinite(offset) || !float.IsFinite(width) || width <= 0) return false;
        var minStart = leftEdge + EdgeClearance;
        var maxStart = rightEdge - EdgeClearance - width;
        if (maxStart < minStart) return false;

        var found = false;
        var bestPosition = 0f;
        var bestScore = float.PositiveInfinity;
        var bestDistance = float.PositiveInfinity;
        for (var pass = 0; pass < 2; pass++)
        {
            var right = (preferred == LevelBlockSide.Right) == (pass == 0);
            if (right)
            {
                var start = MathF.Max(minStart, center + CenterClearance);
                for (var x = start; x <= maxStart; x += 1f)
                    Consider(x, x - center);
            }
            else
            {
                var start = MathF.Min(maxStart, center - CenterClearance - width);
                for (var x = start; x >= minStart; x -= 1f)
                    Consider(x, center - (x + width));
            }
        }
        position = bestPosition;
        return found;

        void Consider(float x, float distance)
        {
            var score = 0f;
            foreach (var span in occupied)
            {
                var overlap = MathF.Min(x + width, span.Right) - MathF.Max(x, span.Left);
                if (overlap > 0f) score += overlap + 0.5f;
            }
            if (score > bestScore + 0.01f ||
                (MathF.Abs(score - bestScore) <= 0.01f && distance >= bestDistance)) return;
            bestScore = score;
            bestDistance = distance;
            bestPosition = x - offset;
            found = true;
        }
    }
    private static void LogGapFailure(string phase, int island, BackfillTarget kind, string source,
        LevelBlock template, List<Interval> occupied, float leftEdge, float rightEdge)
    {
        var left = float.IsFinite(leftEdge) ? leftEdge : -MaxSearchReach;
        var right = float.IsFinite(rightEdge) ? rightEdge : MaxSearchReach;
        var gaps = FreeGaps(occupied, left + EdgeClearance, right - EdgeClearance, 0f)
            .OrderByDescending(gap => gap.Right - gap.Left)
            .Take(5)
            .Select(gap => $"{F(gap.Left)}..{F(gap.Right)}:{F(gap.Right - gap.Left)}");
        Log(phase, island, kind,
            $"source={source} template={Ascii(template.name)} failed reason=NoSafeGap width={template.GetWidth()} " +
            $"offset={F(template.GetLeft())} side={template.side} range={F(template.minDistance)}..{F(template.maxDistance)} " +
            $"edges={F(left)}..{F(right)} occupied={occupied.Count} gaps={string.Join(",", gaps)}", warning: true);
    }

    private static string F(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    [HarmonyPatch(typeof(Level), nameof(Level.OnLevelLoaded), typeof(bool))]
    private static class LevelLoadedPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(Level __instance, bool __0)
        {
            if (!CampaignPatches.IsClassicBiomeActive()) return;
            RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] phase=Backfill hook fromSave={__0}");
            if (!TryPrepareBackfill(__instance, out var request)) return;
            QueueBackfill(request);
        }
    }

    /// <summary>涓烘寚瀹氬叧鍗″噯澶囧洖濉姹傦紱鍚屼竴鍦烘櫙鍙鐞嗕竴娆°€?/summary>
    private static bool TryPrepareBackfill(Level level, out BackfillRequest request)
    {
        request = null!;
        try
        {
            // 鍏冲崱灏氬湪鐢熸垚銆佹垨鍦伴潰/杈圭晫杩樻病寤哄ソ鏃朵笉鑳藉洖濉紝鍚﹀垯浼氭寜 0 瀹藉害鎼滅储骞舵彁鍓嶆爣璁板畬鎴愩€?
            if (Level.isGenerating || !IsLevelReady(level)) return false;
            CampaignPatches.SyncFromActiveSave();
            var save = CampaignSaveData.current;
            if (!InteropAccessor.IsAlive(save)) return false;
            var island = ReadIsland(save);
            if (island is not (0 or 1 or 2)) return false;
            var scene = level.gameObject.scene;
            var loadedHandles = LoadedScenes().Select(loaded => loaded.handle).ToHashSet();
            BackfilledScenes.RemoveWhere(handle => !loadedHandles.Contains(handle));
            if (!scene.IsValid() || !scene.isLoaded || !BackfilledScenes.Add(scene.handle)) return false;

            var missing = new List<BackfillTarget> { ArtifactForIsland(island) };
            if (IsSandboxIsland(island))
            {
                missing.Add(ClassicBlockKind.HeimdalItem);
                missing.Add(ClassicBlockKind.HelItem);
                missing.Add(ClassicBlockKind.UnlockGebelStatue);
                missing.Add(ClassicBlockKind.UnlockZangetsuStatue);
                foreach (var kind in SandboxTerrainBlocks) missing.Add(kind);
                foreach (var steed in SteedPoolModel.GetSandboxFeaturedSteeds()) missing.Add(new BackfillTarget(default, steed));
            }
            else
            {
                // 绁炲櫒/鍚涗富鍒囨崲鍟嗗簵璧板師鐗?ShopPlanner锛屽煄澧欐墿寤哄悗鐢卞煄鍫¤嚜琛岀敓鎴愩€?
                missing.Add(ClassicBlockKind.ChangeItemOfPowerShop);
                missing.Add(ClassicBlockKind.ChangeRulerShop);
                if (island > 0) missing.Add(ClassicBlockKind.UnlockNewRulerStatue);
            }
            if (BerserkerPatches.CanPlaceFireHermit(island, fromSave: true)) missing.Add(ClassicBlockKind.HermitHouseFire);
            request = new BackfillRequest(level, save, island, CreateContext(level, default), missing);
            RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] phase=Backfill island={island + 1} prepared targets={missing.Count}");
            return true;
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] phase=Backfill failed reason={Describe(exception)}");
            return false;
        }
    }

    private static void QueueBackfill(BackfillRequest request)
    {
        // 鏂板紑灞€鍦板浘鐢熸垚瀹屾垚鍚庝篃蹇呴』鍥炲～锛屽惁鍒欏彧鏈夎妗ｆ墠浼氭姇鏀俱€?
        if (Level.isGenerating)
        {
            _deferredGeneration = request;
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] phase=Backfill island={request.Island + 1} deferred reason=LevelGenerating");
            return;
        }
        RunBackfill(request);
    }

    private static bool IsLevelReady(Level level)
    {
        if (!InteropAccessor.IsAlive(level)) return false;
        var scene = level.gameObject.scene;
        if (!scene.IsValid() || !scene.isLoaded) return false;
        // 鍦板舰纰版挒浣撻摵濂藉悗鍏冲崱鎵嶇畻灏辩华锛涘姞杞芥棭鏈熷畠鐨勫搴︽帴杩?0銆?
        var ground = level.GroundCollider;
        return InteropAccessor.IsAlive(ground) && ground.bounds.size.x >= 100f;
    }

    /// <summary>鍏滃簳鎵弿锛氬叧鍗″凡缁忓彲鐜╀絾 OnLevelLoaded 鏈Е鍙戝洖濉椂锛屾瘡绉掗噸璇曚竴娆°€?/summary>
    private static void TryAutoBackfill()
    {
        if (_backfillState != BackfillState.Idle || _queued is not null || _deferredGeneration is not null) return;
        if (Time.unscaledTime < _nextAutoBackfill) return;
        _nextAutoBackfill = Time.unscaledTime + 1.5f;
        var level = FindGameplayLevel();
        var classic = CampaignPatches.IsClassicBiomeActive();
        if (!InteropAccessor.IsAlive(level))
        {
            if (Time.unscaledTime >= _nextAutoLog)
            {
                _nextAutoLog = Time.unscaledTime + 5f;
                RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] autoscan classic={classic} level=none");
            }
            return;
        }
        var scene = level!.gameObject.scene;
        if (!scene.IsValid() || !scene.isLoaded || BackfilledScenes.Contains(scene.handle)) return;
        if (Time.unscaledTime >= _nextAutoLog)
        {
            _nextAutoLog = Time.unscaledTime + 5f;
            var ground = level.GroundCollider;
            var edges = level._levelEdges;
            var blocks = CountSceneBlocks(level, out var activeBlocks);
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] autoscan classic={classic} scene={scene.name} width={level.levelWidth} " +
                    $"scale={F(level.transform.localScale.x)} " +
                $"ground={(InteropAccessor.IsAlive(ground) ? F(ground.bounds.size.x) : "none")} " +
                $"edges={edges.min}..{edges.max} blocks={blocks}/{activeBlocks} generating={Level.isGenerating}");
        }
        if (!classic) return;
        if (!TryPrepareBackfill(level, out var request)) return;
        QueueBackfill(request);
    }

    /// <summary>鍥炲～ 6 绉掑悗鍐嶆牳瀵逛竴娆″満鏅紝纭鍏嬮殕浣撴病鏈夎璇绘。娴佺▼娓呮帀銆?/summary>
    private static void RunAudit()
    {
        if (_audited || _auditAt <= 0f || Time.unscaledTime < _auditAt) return;
        _audited = true;
        try
        {
            if (IsSandboxIsland(0)) UnlockSandboxTech();
            var statues = UnityEngine.Object.FindObjectsOfType<UnlockNewRulerStatue>();
            var plainStatues = UnityEngine.Object.FindObjectsOfType<Statue>();
            var cabins = UnityEngine.Object.FindObjectsOfType<Cabin>();
            var mines = UnityEngine.Object.FindObjectsOfType<EraUpgradeBuilding>(true);
            var rulerShops = UnityEngine.Object.FindObjectsOfType<ChangeRulerShop>(true);
            var itemShops = UnityEngine.Object.FindObjectsOfType<ChangeItemOfPowerShop>(true);
            var rewards = UnityEngine.Object.FindObjectsOfType<ItemOfPowerReward>();
            var steedSpawns = UnityEngine.Object.FindObjectsOfType<SteedSpawn>();
            var steeds = UnityEngine.Object.FindObjectsOfType<Steed>(true);
            var castle = CampaignPatches.FindActiveCastle();
            var campaign = RuntimeServices.Campaign;
            var griffins = steeds.Count(steed => InteropAccessor.IsAlive(steed) &&
                SteedPoolModel.Canonicalize(steed.steedType) == SteedType.P1Griffin);
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] audit statues={statues.Length} plainStatues={plainStatues.Length} " +
                $"cabins={cabins.Length} mines={mines.Length} mineAges=" +
                string.Join(",", mines.Select(mine => $"{mine.techAge}:{mine.gameObject.activeInHierarchy}")) +
                $" rulerShops={rulerShops.Length} itemShops={itemShops.Length} " +
                $"rewards={rewards.Length} steedSpawns={steedSpawns.Length} steeds={steeds.Length} griffins={griffins} " +
                $"castle={(InteropAccessor.IsAlive(castle) ? (int)castle!.level : -1)} " +
                $"noWorkshop={(InteropAccessor.IsAlive(castle) ? castle!.noWorkshop : false)} " +
                $"tech={campaign?.FurthestTechAge}");
            RuntimeServices.Log?.LogInfo("[ClassicBlockInjector] audit rulerShopX=" +
                string.Join(",", rulerShops.Select(shop => F(shop.transform.position.x))) +
                " statueX=" + string.Join(",", statues.Select(statue => F(statue.transform.position.x))) +
                " cabinX=" + string.Join(",", cabins.Select(cabin => F(cabin.transform.position.x))));
            foreach (var shop in rulerShops)
                RuntimeServices.Log?.LogInfo("[ClassicBlockInjector] audit rulerShop " +
                    SandboxShopGate.DescribeShop(shop.gameObject));
            foreach (var shop in itemShops)
                RuntimeServices.Log?.LogInfo("[ClassicBlockInjector] audit itemShop " +
                    SandboxShopGate.DescribeShop(shop.gameObject));
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] audit failed reason={Describe(exception)}");
        }
    }

    private static Level? FindGameplayLevel()
    {
        var active = SceneManager.GetActiveScene();
        Level? fallback = null;
        foreach (var level in Resources.FindObjectsOfTypeAll<Level>())
        {
            if (!InteropAccessor.IsAlive(level)) continue;
            var scene = level.gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded || level.hideFlags != HideFlags.None) continue;
            if (scene.handle == active.handle) return level;
            fallback ??= level;
        }
        return fallback;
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
        TryAutoBackfill();
        RunAudit();
        TryGiveGriffin();
        SandboxShopGate.Tick();
        RepairSandboxCabins();
        RepairSandboxShields();
        TickCastleRefresh();
        TickForestSweep();
        if (_backfillState == BackfillState.Idle && _queued is null && _deferredGeneration is null) return;
        try
        {
            if (_deferredGeneration is { } deferred)
            {
                if (Level.isGenerating) return;
                _deferredGeneration = null;
                if (IsCurrent(deferred)) RunBackfill(deferred);
            }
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

    private static void RunBackfill(BackfillRequest request)
    {
        Backfill(request, scanBlocksScene: false, finalAttempt: false);
        if (request.Missing.Count == 0) return;
        if (_backfillState == BackfillState.Idle) BeginLoad(request);
        else _queued = request;
    }

    /// <summary>鍩庡鎵╁缓鍚庡欢杩熸姇鏀惧崟涓厓绱狅紙浠呮祴璇曞矝锛屽晢搴楄蛋鍘熺増澶辫触鏃跺厹搴曪級銆?/summary>
    internal static bool InjectLate(ClassicBlockKind kind)
    {
        var level = FindGameplayLevel();
        if (!InteropAccessor.IsAlive(level)) return false;
        CampaignPatches.SyncFromActiveSave();
        var save = CampaignSaveData.current;
        if (!InteropAccessor.IsAlive(save)) return false;
        var island = ReadIsland(save);
        if (!IsSandboxIsland(island)) return false;
        var request = new BackfillRequest(level!, save, island, CreateContext(level!, default),
            new List<BackfillTarget> { new(kind) });
        RunBackfill(request);
        return true;
    }

    internal static bool HasKind(ClassicBlockKind kind)
    {
        var level = FindGameplayLevel();
        return InteropAccessor.IsAlive(level) &&
            FindBackfillPresent(level!.gameObject.scene.GetRootGameObjects(), new BackfillTarget(kind)) is not null;
    }

    private static void Backfill(BackfillRequest request, bool scanBlocksScene, bool finalAttempt)
    {
        var previous = _context;
        _context = request.Context;
        try
        {
            var level = request.Level;
            var roots = level.gameObject.scene.GetRootGameObjects();
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] phase=Backfill island={request.Island + 1} levelWidth={level.levelWidth} " +
                $"center={F(level.transform.position.x)} final={finalAttempt}");
            var pending = new List<PendingPlacement>();
            var remaining = new List<BackfillTarget>();
            foreach (var kind in request.Missing)
            {
                try
                {
                    var target = FindBackfillPresent(roots, kind);
                    if (target is not null)
                    {
                        if (kind is { Steed: null, Kind: ClassicBlockKind.HermitHouseFire })
                            RuntimeServices.Berserkers?.RecordHermitPlacement(request.Island);
                        Log("Backfill", request.Island, kind, $"skipped reason=AlreadyPresent target={Ascii(target.name)}");
                        continue;
                    }

                    var (template, source) = kind.Steed is { } steed
                        ? SteedPoolLayoutPatch.ResolveSteedTemplate(null, steed, scanBlocksScene, allowSynthetic: finalAttempt)
                        : Resolve(kind.Kind, scanBlocksScene);
                    if (!InteropAccessor.IsAlive(template))
                    {
                        if (finalAttempt)
                            Log("Backfill", request.Island, kind, $"source={source} failed reason=TemplateUnavailable", warning: true);
                        else
                        {
                            Log("Backfill", request.Island, kind, $"source={source} skipped reason=WaitingForBlocksScene");
                            remaining.Add(kind);
                        }
                        continue;
                    }

                    pending.Add(new PendingPlacement(kind, template!, source, template!.GetWidth()));
                }
                catch (Exception exception)
                {
                    Log("Backfill", request.Island, kind, $"failed reason={Describe(exception)}", warning: true);
                    if (!finalAttempt) remaining.Add(kind);
                }
            }

            pending.Sort((left, right) => right.Width.CompareTo(left.Width));
            List<Interval>? occupied = null;
            // 鍚屼竴鍏冲崱浼氬垎澶氳疆鍥炲～锛堝厛鏈湴妯℃澘銆佸啀鍔犺浇 Blocks 鍦烘櫙锛夛紝
            // 宸叉姇鏀剧殑鍗犲湴蹇呴』璺ㄨ疆淇濈暀锛屽惁鍒欑浜岃疆浼氭妸寤虹瓚鍙犲湪绗竴杞笂銆?
            if (_footprintScene != request.Context.GameplaySceneHandle)
            {
                SessionFootprints.Clear();
                _footprintScene = request.Context.GameplaySceneHandle;
            }
            var placedFootprints = SessionFootprints;
            _auditAt = Time.unscaledTime + 6f;
            _audited = false;
            // 鍏堟寕璧峰叏宀涙爲鏈紝缁欏缓绛戣吘鍑哄畬鏁村湴琛紱鎵€鏈夊缓绛戞斁瀹屽悗鍐嶆寜瓒宠抗鎭㈠銆?
            var suspendedForest = pending.Count > 0 ? SuspendForest(roots) : new List<ForestItem>();
            try
            {
                foreach (var item in pending)
                {
                    try
                    {
                        if (occupied is null)
                        {
                            var ground = level.GroundCollider;
                            var halfExtent = InteropAccessor.IsAlive(ground) && ground.bounds.size.x > 0f
                                ? ground.bounds.extents.x : level.levelWidth * 0.5f;
                            occupied = MeasureOccupancy(roots, halfExtent);
                            occupied.AddRange(SessionFootprints);
                            RuntimeServices.Log?.LogInfo(
                                $"[ClassicBlockInjector] phase=Backfill island={request.Island + 1} occupied={occupied.Count}");
                        }
                        if (!PlaceBackfill(level, request.Island, item.Target, item.Template, item.Source, occupied,
                            placedFootprints, finalAttempt && IsSandboxIsland(request.Island)))
                            remaining.Add(item.Target);
                    }
                    catch (Exception exception)
                    {
                        Log("Backfill", request.Island, item.Target, $"failed reason={Describe(exception)}", warning: true);
                        if (!finalAttempt) remaining.Add(item.Target);
                    }
                }
            }
            finally
            {
                RestoreForest(level, suspendedForest, placedFootprints);
            }
            var sceneBlocks = CountSceneBlocks(level, out var activeBlocks);
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] phase=Backfill island={request.Island + 1} sceneBlocks={sceneBlocks} activeBlocks={activeBlocks}");
            if (IsSandboxIsland(request.Island))
            {
                UnlockSandboxTech();
                RequestCastleRefresh();
                if (_griffinScene != request.Context.GameplaySceneHandle)
                {
                    _griffinScene = request.Context.GameplaySceneHandle;
                    _griffinGiven = false;
                    _griffinAttempts = 0;
                    _griffinSpawnRequested = false;
                    _griffinInstance = null;
                    _griffinInstanceAt = 0f;
                }
                _griffinAt = Time.unscaledTime + 2f;
                _griffinDeadline = Time.unscaledTime + 45f;
                if (ShouldRemoveAllForest()) ScheduleForestSweep(request.Context.GameplaySceneHandle);
            }

            request.Missing.Clear();
            request.Missing.AddRange(remaining);
        }
        finally
        {
            _context = previous;
        }
    }
    private static GameObject? FindBackfillPresent(IEnumerable<GameObject> roots, BackfillTarget target)
    {
        if (target.Steed is { } steed)
            return FindMatchingObject<SteedSpawn>(roots, spawn => spawn.gameObject.activeInHierarchy &&
                       SteedPoolLayoutPatch.HasSteedType(spawn, steed)) ??
                FindMatchingObject<Steed>(roots, item => item.gameObject.activeInHierarchy &&
                    SteedPoolModel.Canonicalize(item.steedType) == steed);

        var kind = target.Kind;
        if (BuildingAge(kind) is { } age)
            return FindMatchingObject<EraUpgradeBuilding>(roots, item => item.techAge == age);
        if (StatueDeity(kind) is { } deity)
            return FindMatchingObject<Statue>(roots, item => item.deity == deity);
        if (StatueRuler(kind) is { } ruler)
            return FindMatchingObject<UnlockNewRulerStatue>(roots, item =>
                (RulerPatches.GetSandboxStatueRuler(item) ?? item.rulerToUnlock) == ruler);
        if (CabinHermit(kind) is { } hermit)
        {
            var present = FindMatchingObject<Cabin>(roots, item => item.hermitType == hermit) ??
                FindMatchingObject<Hermit>(roots, item => item.gameObject.activeInHierarchy && item.Type == hermit);
            if (present is not null || kind != ClassicBlockKind.HermitHouseFire) return present;
        }

        return kind switch
        {
        ClassicBlockKind.UnlockNewRulerStatue => FindMatchingObject<UnlockNewRulerStatue>(roots, _ => true),
        ClassicBlockKind.ChangeRulerShop => FindMatchingObject<ChangeRulerShop>(roots, _ => true),
        ClassicBlockKind.ChangeItemOfPowerShop => FindMatchingObject<ChangeItemOfPowerShop>(roots, _ => true),
        ClassicBlockKind.HermitHouseFire => FindMatchingObject<Transform>(roots, node => IsFireHouseName(node.gameObject)),
        _ => FindMatchingObject<ItemOfPowerReward>(roots, reward => reward._rewardType == ArtifactType(kind) && !IsHint(reward.gameObject)) ??
            (kind switch
            {
                ClassicBlockKind.ThorItem => FindMatchingObject<ThorPuzzleHammer>(roots, puzzle => !IsHint(puzzle.gameObject)) ??
                    FindMatchingObject<ThorPuzzleController>(roots, puzzle => !IsHint(puzzle.gameObject)) ??
                    FindMatchingObject<ThorPuzzleStatue>(roots, puzzle => !IsHint(puzzle.gameObject)),
                ClassicBlockKind.HeimdalItem => FindMatchingObject<HeimdallPuzzleHorn>(roots, puzzle => !IsHint(puzzle.gameObject)),
                _ => null
            }) ?? FindMatchingObject<Transform>(roots, node => IsPuzzleName(node.gameObject, kind) && !IsHint(node.gameObject))
        };
    }

    private static GameObject? FindMatchingObject<T>(IEnumerable<GameObject> roots, Func<T, bool> predicate) where T : Component
    {
        foreach (var root in roots)
            foreach (var component in root.GetComponentsInChildren<T>(true))
                if (InteropAccessor.IsAlive(component) && predicate(component) && IsLiveSceneContent(component))
                    return component.gameObject;
        return null;
    }

    private static bool IsLiveSceneContent(Component component)
    {
        var block = component.GetComponentInParent<LevelBlock>(true);
        // 璋滈鏈畬鎴愭椂锛屽凡婵€娲绘柟鍧楀唴鐨勫瓙鐗╀綋鍙兘浠嶆湭婵€娲汇€?
        return InteropAccessor.IsAlive(block) ? block.gameObject.activeInHierarchy : component.gameObject.activeInHierarchy;
    }

    private static List<Interval> MeasureOccupancy(IEnumerable<GameObject> roots, float halfExtent)
    {
        var occupied = new List<Interval>();
        var seen = new HashSet<int>();
        var breakdown = new Dictionary<string, int>(StringComparer.Ordinal);
        var limit = MathF.Max(80f, halfExtent + 32f);
        foreach (var root in roots)
        {
            Add(root.GetComponentsInChildren<Castle>(true), 10f);
            // 鍙繚鎶ょ湡姝ｅ缓鎴愮殑鍩庡锛涙湭寤烘垚鐨勫煄澧欏崰浣嶇偣涓嶅崰鐢ㄥ湴琛ㄣ€?
            Add(root.GetComponentsInChildren<Wall>(true).Where(wall => InteropAccessor.IsAlive(wall) && wall.level > 0), 3f);
            Add(root.GetComponentsInChildren<Portal>(true), 6f);
            Add(root.GetComponentsInChildren<CliffPortalState>(true), 8f);
            Add(root.GetComponentsInChildren<HermesDock>(true), 6f);
            Add(root.GetComponentsInChildren<Shipyard>(true), 6f);
            Add(root.GetComponentsInChildren<Farmhouse>(true), 5f);
            Add(root.GetComponentsInChildren<Statue>(true), 4f);
            Add(root.GetComponentsInChildren<Cabin>(true), 5f);
            Add(root.GetComponentsInChildren<Hermit>(true), 3f);
            Add(root.GetComponentsInChildren<ChangeRulerShop>(true), 4f);
            Add(root.GetComponentsInChildren<ChangeItemOfPowerShop>(true), 4f);
            Add(root.GetComponentsInChildren<EraUpgradeBuilding>(true), 5f);
            Add(root.GetComponentsInChildren<UnlockNewRulerStatue>(true), 4f);
            Add(root.GetComponentsInChildren<ItemOfPowerReward>(true), 3f);
            Add(root.GetComponentsInChildren<ThorPuzzleHammer>(true), 3f);
            Add(root.GetComponentsInChildren<HeimdallPuzzleHorn>(true), 3f);
            Add(root.GetComponentsInChildren<Tower>(true).Where(tower => InteropAccessor.IsAlive(tower) && tower.level > 0), 4f);

            Add(root.GetComponentsInChildren<SteedSpawn>(true), 2f);
            Add(root.GetComponentsInChildren<Steed>(false).Where(steed => InteropAccessor.IsAlive(steed) &&
                !InteropAccessor.IsAlive(steed.Rider)), 1.5f);
        }
        RuntimeServices.Log?.LogInfo("[ClassicBlockInjector] occupancy breakdown: " +
            string.Join(", ", breakdown.Select(pair => pair.Key + "=" + pair.Value)));
        var wallLevels = new SortedDictionary<int, int>();
        var towerLevels = new SortedDictionary<int, int>();
        var forestCount = 0;
        foreach (var root in roots)
        {
            foreach (var wall in root.GetComponentsInChildren<Wall>(true))
                if (InteropAccessor.IsAlive(wall)) wallLevels[wall.level] = wallLevels.TryGetValue(wall.level, out var n) ? n + 1 : 1;
            foreach (var tower in root.GetComponentsInChildren<Tower>(true))
                if (InteropAccessor.IsAlive(tower)) towerLevels[tower.level] = towerLevels.TryGetValue(tower.level, out var n) ? n + 1 : 1;
            forestCount += root.GetComponentsInChildren<ForestItem>(true).Length;
        }
        RuntimeServices.Log?.LogInfo("[ClassicBlockInjector] occupancy detail: walls=" +
            string.Join("/", wallLevels.Select(pair => pair.Key + ":" + pair.Value)) + " towers=" +
            string.Join("/", towerLevels.Select(pair => pair.Key + ":" + pair.Value)) + " forestItems=" + forestCount);
        return occupied;

        void Add<T>(IEnumerable<T> components, float radius) where T : Component
        {
            foreach (var component in components)
            {
                if (!InteropAccessor.IsAlive(component) || !component.gameObject.activeInHierarchy ||
                    !seen.Add(component.gameObject.GetInstanceID())) continue;
                var x = component.transform.position.x;
                if (x < -limit || x > limit) continue;
                var left = x - radius;
                var right = x + radius;
                foreach (var collider in component.GetComponentsInChildren<Collider2D>(false))
                {
                    if (!InteropAccessor.IsAlive(collider) || !collider.enabled || collider.isTrigger) continue;
                    var bounds = collider.bounds;
                    // 鑳屾櫙鍦板舰鍜岃繙鏅鎾炰綋鍙兘妯法鏁村紶鍦板浘锛屽彧淇濈暀鍙俊鐨勫缓绛戝崰鍦般€?
                    if (bounds.size.x > MaxObstacleSpan || bounds.size.y > MaxObstacleHeight) continue;
                    if (bounds.max.x < -limit || bounds.min.x > limit) continue;
                    left = MathF.Min(left, bounds.min.x);
                    right = MathF.Max(right, bounds.max.x);
                }
                left = MathF.Max(left, -limit);
                right = MathF.Min(right, limit);
                if (right <= left) continue;
                occupied.Add(new Interval(left, right));
                var tag = typeof(T).Name;
                breakdown[tag] = breakdown.TryGetValue(tag, out var count) ? count + 1 : 1;
            }
        }
    }
    private static bool ShouldRemoveAllForest()
    {
        if (RuntimeServices.Config?.SandboxRemoveAllForest.Value != true || !RuntimeServices.IsIsland1SandboxEnabled) return false;
        CampaignPatches.SyncFromActiveSave();
        return RuntimeServices.Campaign?.CurrentIslandIndex == 0;
    }

    /// <summary>
    /// Imported hermit houses keep the native clientsideCanPay field at its deserialized
    /// value. In the sandbox that value can remain false forever, even though the cabin is
    /// reachable. Restore the native field and, when acting as a non-authority client, move
    /// a CoinLocked hermit back to the roaming state expected by the native payment gate.
    /// </summary>
    /// <summary>
    /// Imported hermit houses can keep a stale network canPay flag. The authoritative
    /// payable state is the save's hermit position, which SandboxCabinCanPayPatch already
    /// consults. This audit only reports cabins whose save state and gate disagree.
    /// </summary>
    private static void RepairSandboxCabins()
    {
        if (!IsSandboxIsland(0) || Time.unscaledTime < _nextCabinRepairAt) return;
        _nextCabinRepairAt = Time.unscaledTime + 2f;
        try
        {
            var save = CampaignSaveData.current;
            foreach (var cabin in UnityEngine.Object.FindObjectsOfType<Cabin>(true))
            {
                if (!InteropAccessor.IsAlive(cabin) || !cabin.gameObject.activeInHierarchy) continue;
                var hermitStatus = "unavailable";
                var available = false;
                try
                {
                    if (InteropAccessor.IsAlive(save))
                    {
                        var status = save!.GetHermitStatus(cabin.hermitType);
                        hermitStatus = status.position.ToString();
                        available = status.position is Hermit.HermitPosition.GemLocked or Hermit.HermitPosition.CoinLocked;
                    }
                }
                catch (Exception exception)
                {
                    hermitStatus = "error:" + exception.GetType().Name;
                }

                bool canPay;
                try { canPay = cabin.canPay; }
                catch (Exception) { canPay = false; }

                if (available && !canPay && CabinDefectLogs.Add(cabin.GetInstanceID()))
                {
                    RuntimeServices.Log?.LogWarning(
                        $"[CabinSelfTest] defect name={cabin.gameObject.name} type={cabin.hermitType} " +
                        $"available=true canPay=false clientCanPay={cabin.clientsideCanPay} hermit={hermitStatus}");
                }
                else if (CabinRepairLogs.Add(cabin.GetInstanceID()))
                {
                    RuntimeServices.Log?.LogInfo(
                        $"[CabinSelfTest] state name={cabin.gameObject.name} type={cabin.hermitType} " +
                        $"available={available} canPay={canPay} clientCanPay={cabin.clientsideCanPay} hermit={hermitStatus}");
                }
            }
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning($"[CabinSelfTest] audit failed reason={Describe(exception)}");
        }
    }

    /// <summary>
    /// Sandbox shield banners are cloned with the prefab's "Available" shield already
    /// mounted. With no knight to take it the shop can never be paid, so open it once.
    /// A later purchase naturally moves the status back to Available and stays disabled.
    /// </summary>
    private static void RepairSandboxShields()
    {
        if (!IsSandboxIsland(0) || Time.unscaledTime < _nextShieldRepairAt) return;
        _nextShieldRepairAt = Time.unscaledTime + 2f;
        try
        {
            foreach (var shield in UnityEngine.Object.FindObjectsOfType<PayableShield>(true))
            {
                if (!InteropAccessor.IsAlive(shield) || !shield.gameObject.activeInHierarchy) continue;
                if (shield.status != PayableShield.Status.Available) continue;
                if (!ShieldInitialized.Add(shield.GetInstanceID())) continue;
                shield.status = PayableShield.Status.Empty;
                RuntimeServices.Log?.LogInfo(
                    $"[ShieldSelfTest] sandbox shield shop {shield.gameObject.name} reset Available->Empty so it can be purchased");
            }
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning($"[ShieldSelfTest] repair failed reason={Describe(exception)}");
        }
    }

    /// <summary>娴嬭瘯宀涚洿鎺ヨВ閿佸埌閾佸櫒绉戞妧锛岄伩鍏嶉噰鐭冲満/閾佺熆鏈缓鎴愭椂鏃犳硶鍗囩骇銆?/summary>
    internal static void UnlockSandboxTech()
    {
        if (!IsSandboxIsland(0)) return;
        var save = CampaignSaveData.current;
        if (!InteropAccessor.IsAlive(save)) return;
        try
        {
            var changed = false;
            if (save!.FurthestUnlockedTech < TechnologyAge.Iron)
            {
                save.FurthestUnlockedTech = TechnologyAge.Iron;
                changed = true;
            }

            // 娴嬭瘯宀涚洿鎺ヨВ閿佷笁浣嶅悰涓讳笌鍏ㄩ儴绁炲櫒锛岀‘淇濆垏鎹㈠晢搴楀拰绁炲櫒鍟嗗簵鍏峰鍙€夐」銆?
            var rulerStatuses = save.rulerStatuses;
            foreach (var ruler in new[] { MonarchType.Miriam, MonarchType.Gebel, MonarchType.Zangetsu })
            {
                if (!InteropAccessor.IsAlive(rulerStatuses) || (int)ruler >= rulerStatuses!.Length) continue;
                if (save.GetRulerStatus(ruler).lockState == Player.LockState.Unlocked) continue;
                save.SetRulerLockState(ruler, Player.LockState.Unlocked);
                changed = true;
            }

            var artifacts = RuntimeServices.Campaign?.Artifacts;
            var itemStatuses = save.itemOfPowerStatuses;
            var unlockedArtifacts = 0;
            foreach (var item in ArtifactRosterModel.AllArtifacts)
            {
                if (!InteropAccessor.IsAlive(itemStatuses) || (int)item >= itemStatuses!.Length) continue;
                unlockedArtifacts++;
                if (save.GetRulerItemStatus(item).lockState != Player.LockState.Unlocked)
                {
                    save.SetRulerItemLockState(item, Player.LockState.Unlocked);
                    changed = true;
                }
                artifacts?.MarkUnlocked(item);
            }

            if (changed)
            {
                RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] sandbox tech and roster unlocked age=Iron rulers=3 artifacts={unlockedArtifacts}");
                RequestCastleRefresh();
            }
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[ClassicBlockInjector] sandbox tech unlock failed reason={Describe(exception)}");
        }
    }

    /// <summary>绉戞妧涓庨棬鎺т慨姝ｅ悗寤惰繜瑙﹀彂涓€娆″師鐢熷缓绛戦噸鎺掞紝閬垮厤鍟嗗簵闃熷垪鏃╁凡琚竻绌恒€?/summary>
    internal static void RequestCastleRefresh()
    {
        if (!IsSandboxIsland(0) || _castleRefreshRunning) return;
        _castleRefreshPending = true;
        _castleRefreshAt = Time.unscaledTime + 1.5f;
        _castleRefreshDeadline = Time.unscaledTime + 30f;
    }

    private static void TickCastleRefresh()
    {
        if (!_castleRefreshPending || Time.unscaledTime < _castleRefreshAt) return;
        var castle = CampaignPatches.FindActiveCastle();
        if (!InteropAccessor.IsAlive(castle) || (int)castle!.level < (int)Castle.Level.Castle2)
        {
            _castleRefreshPending = Time.unscaledTime < _castleRefreshDeadline;
            _castleRefreshAt = Time.unscaledTime + 1.5f;
            return;
        }

        _castleRefreshPending = false;
        try
        {
            _castleRefreshRunning = true;
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] sandbox castle refresh level={(int)castle.level}");
            var planner = SandboxShopGate.FindPlanner();
            SandboxShopGate.RepairStalePlacedShops(planner);
            castle.ReQueueAllBuildings();
            var queued = InteropAccessor.IsAlive(planner?._queuedShopPlacements)
                ? planner!._queuedShopPlacements.Count : -1;
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] sandbox castle requeue level={(int)castle.level} queued={queued}");
            SandboxShopGate.FlushQueued(planner);
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[ClassicBlockInjector] sandbox castle refresh failed reason={Describe(exception)}");
        }
        finally
        {
            _castleRefreshRunning = false;
        }
    }

    /// <summary>娴嬭瘯宀涢粯璁ゅ潗楠戝垏鍒扮嫯楣紝鏂逛究蹇€熻窇鍥撅紱鏈氨缁椂鎸夐棿闅旈噸璇曘€?/summary>
    private static void TryGiveGriffin()
    {
        if (_griffinGiven || _griffinAt <= 0f || Time.unscaledTime < _griffinAt) return;
        if (RuntimeServices.Config?.SandboxStartWithGriffin.Value != true || !RuntimeServices.IsIsland1SandboxEnabled)
        {
            _griffinGiven = true;
            return;
        }
        if (_griffinDeadline > 0f && Time.unscaledTime > _griffinDeadline)
        {
            _griffinGiven = true;
            RuntimeServices.Log?.LogWarning(
                $"[ClassicBlockInjector] sandbox griffin give up attempts={_griffinAttempts}");
            return;
        }
        try
        {
            if (!CampaignPatches.IsClassicBiomeActive())
            {
                _griffinAt = Time.unscaledTime + 1f;
                return;
            }
            CampaignPatches.SyncFromActiveSave();
            if (RuntimeServices.Campaign?.CurrentIslandIndex != 0)
            {
                _griffinAt = Time.unscaledTime + 1f;
                return;
            }
            var player = AbilityPatches.FindPlayerOne();
            if (!InteropAccessor.IsAlive(player))
            {
                _griffinAt = Time.unscaledTime + 0.5f;
                return;
            }
            if (SteedPoolModel.Canonicalize(player!.SteedType) == SteedType.P1Griffin)
            {
                var steedName = InteropAccessor.IsAlive(player.steed) ? Ascii(player.steed.name) : "none";
                _griffinGiven = true;
                RuntimeServices.Log?.LogInfo(
                    $"[ClassicBlockInjector] sandbox default mount=Griffin already steedType={player.SteedType} steed={steedName}");
                return;
            }
            var level = FindGameplayLevel();
            var griffin = InteropAccessor.IsAlive(level) ? FindGriffinSteed(level!, player) : null;
            if (!InteropAccessor.IsAlive(griffin))
            {
                _griffinAttempts++;
                _griffinAt = Time.unscaledTime + 1f;
                if (_griffinAttempts <= 5)
                    RuntimeServices.Log?.LogInfo(
                        $"[ClassicBlockInjector] sandbox griffin waiting attempt={_griffinAttempts}");
                return;
            }
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] sandbox griffin found name={Ascii(griffin!.name)} " +
                $"active={griffin.gameObject.activeInHierarchy} x={F(griffin.transform.position.x)}");
            player.Ride(griffin, true, true);
            var riding = InteropAccessor.IsAlive(player.steed) &&
                InteropAccessor.SameNativeObject(player.steed, griffin);
            if (riding || SteedPoolModel.Canonicalize(player.SteedType) == SteedType.P1Griffin)
            {
                _griffinGiven = true;
                var steedName = InteropAccessor.IsAlive(player.steed) ? Ascii(player.steed.name) : "none";
                RuntimeServices.Log?.LogInfo(
                    $"[ClassicBlockInjector] sandbox default mount=Griffin steedType={player.SteedType} steed={steedName}");
            }
            else
            {
                _griffinAt = Time.unscaledTime + 1f;
            }
        }
        catch (Exception exception)
        {
            _griffinAt = Time.unscaledTime + 2f;
            RuntimeServices.Log?.LogWarning($"[ClassicBlockInjector] sandbox griffin failed reason={Describe(exception)}");
        }
    }

    private static Steed? FindGriffinSteed(Level level, Player player)
    {
        var scene = level.gameObject.scene;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!InteropAccessor.IsAlive(root)) continue;
            foreach (var steed in root.GetComponentsInChildren<Steed>(true))
                if (IsGriffin(steed) && steed.gameObject.activeInHierarchy &&
                    steed.gameObject.scene.handle == scene.handle) return steed;
        }

        foreach (var spawn in UnityEngine.Object.FindObjectsOfType<SteedSpawn>(true))
        {
            if (!InteropAccessor.IsAlive(spawn) || spawn.gameObject.scene.handle != scene.handle ||
                !SteedPoolLayoutPatch.HasSteedType(spawn, SteedType.P1Griffin)) continue;
            var pool = spawn.steedPool;
            if (InteropAccessor.IsAlive(pool))
                foreach (var steed in pool)
                    if (IsGriffin(steed) && steed!.gameObject.activeInHierarchy) return steed;

            if (!_griffinSpawnRequested)
            {
                _griffinSpawnRequested = true;
                RuntimeServices.Log?.LogInfo(
                    $"[ClassicBlockInjector] sandbox griffin spawn requested name={Ascii(spawn.name)}");
                try
                {
                    spawn.SpawnSteeds();
                }
                catch (Exception exception)
                {
                    RuntimeServices.Log?.LogWarning(
                        $"[ClassicBlockInjector] sandbox griffin spawn failed reason={Describe(exception)}");
                }
                return null;
            }

            if (spawn.isSpawning) return null;
            if (InteropAccessor.IsAlive(_griffinInstance) && IsGriffin(_griffinInstance))
            {
                if (_griffinInstance!.gameObject.activeInHierarchy &&
                    Time.unscaledTime >= _griffinInstanceAt + 0.5f) return _griffinInstance;
                return null;
            }

            var prefab = spawn.steeds.FirstOrDefault(steed => IsGriffin(steed) &&
                !steed!.gameObject.scene.IsValid()) ?? spawn.steeds.FirstOrDefault(IsGriffin);
            if (!InteropAccessor.IsAlive(prefab)) return null;

            // 鎸傜偣娌℃湁鐢熸垚瀹炰綋鏃讹紝瀹炰緥鍖栫嫯楣苟鏀惧埌鐜╁鑴氫笅锛涚瓑瀹冨畬鎴?Awake/Start 鍚庡啀 Ride銆?
            var position = player.transform.position;
            var instance = UnityEngine.Object.Instantiate(prefab!.gameObject,
                new Vector3(position.x, position.y, 0f), Quaternion.identity, level.transform);
            instance.SetActive(true);
            _griffinInstance = instance.GetComponent<Steed>();
            _griffinInstanceAt = Time.unscaledTime;
            if (!InteropAccessor.IsAlive(_griffinInstance)) return null;
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] sandbox griffin instantiated x={F(instance.transform.position.x)} " +
                $"prefabScene={prefab.gameObject.scene.IsValid()}");
            return null;
        }
        return null;

        static bool IsGriffin(Steed? steed) => InteropAccessor.IsAlive(steed) &&
            SteedPoolModel.Canonicalize(steed!.steedType) == SteedType.P1Griffin;
    }

    private static int CountSceneBlocks(Level level, out int active)
    {
        var scene = level.gameObject.scene;
        var count = 0;
        active = 0;
        foreach (var block in UnityEngine.Object.FindObjectsOfType<LevelBlock>())
            if (InteropAccessor.IsAlive(block) && block.gameObject.scene.handle == scene.handle)
            {
                count++;
                if (block.gameObject.activeInHierarchy) active++;
            }
        return count;
    }

    private static List<ForestItem> SuspendForest(IEnumerable<GameObject> roots)
    {
        var suspended = new List<ForestItem>();
        foreach (var root in roots)
            foreach (var item in root.GetComponentsInChildren<ForestItem>(true))
            {
                if (!InteropAccessor.IsAlive(item) || !item.gameObject.activeInHierarchy) continue;
                item.gameObject.SetActive(false);
                suspended.Add(item);
            }
        RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] forest suspended items={suspended.Count}");
        return suspended;
    }

    /// <summary>鎶曟斁鍚庢牳瀵瑰満鏅噷鏄惁鐪熸湁瀵瑰簲瀹炰綋銆佷互鍙婂畠鐨勪笘鐣屽潗鏍囧拰婵€娲荤姸鎬併€?/summary>
    private static void LogAnchor(int island, BackfillTarget kind, Level level)
    {
        try
        {
            var anchor = FindBackfillPresent(level.gameObject.scene.GetRootGameObjects(), kind);
            if (!InteropAccessor.IsAlive(anchor))
            {
                Log("Backfill", island, kind, "anchor=none", warning: true);
                return;
            }
            Log("Backfill", island, kind,
                $"anchor={Ascii(anchor!.name)} anchorX={F(anchor.transform.position.x)} " +
                $"anchorY={F(anchor.transform.position.y)} active={anchor.activeInHierarchy}");
        }
        catch (Exception exception)
        {
            Log("Backfill", island, kind, $"anchor failed reason={Describe(exception)}", warning: true);
        }
    }

    private static void RestoreForest(Level level, List<ForestItem> suspended, List<Interval> footprints)
    {
        if (ShouldRemoveAllForest())
        {
            var cleared = InteropAccessor.IsAlive(level) ? ClearForest(level) : 0;
            RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] forest cleared items={cleared}");
            return;
        }
        if (suspended.Count == 0) return;
        var restored = 0;
        var removed = 0;
        foreach (var item in suspended)
        {
            if (!InteropAccessor.IsAlive(item)) continue;
            var x = item.transform.position.x;
            var overlaps = false;
            foreach (var footprint in footprints)
            {
                if (x + ForestItemHalfWidth <= footprint.Left || x - ForestItemHalfWidth >= footprint.Right) continue;
                overlaps = true;
                break;
            }
            item.gameObject.SetActive(!overlaps);
            if (overlaps) removed++;
            else restored++;
        }
        RuntimeServices.Log?.LogInfo($"[ClassicBlockInjector] forest restored items={restored} removed={removed}");
    }

    private static void ScheduleForestSweep(SceneHandle scene)
    {
        _forestSweepScene = scene;
        _forestSweepUntil = float.MaxValue;
        _forestSweepNextAt = Time.unscaledTime + 1f;
        _forestSweepCleared = 0;
        RuntimeServices.Log?.LogInfo("[ClassicBlockInjector] forest sweep scheduled continuous");
    }

    private static void TickForestSweep()
    {
        if (!ShouldRemoveAllForest() || !IsSandboxIsland(0))
        {
            _forestSweepUntil = 0f;
            return;
        }
        if (_forestSweepUntil <= 0f)
        {
            ScheduleForestSweep(UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle);
            return;
        }
        if (Time.unscaledTime < _forestSweepNextAt) return;
        _forestSweepNextAt = Time.unscaledTime + 2f;
        var cleared = ClearForest(null);
        _forestSweepCleared += cleared;
        if (cleared > 0)
        {
            RuntimeServices.Log?.LogInfo(
                $"[ClassicBlockInjector] forest sweep cleared={cleared} total={_forestSweepCleared}");
        }
    }

    private static int ClearForest(Level? level)
    {
        var cleared = 0;
        var seen = new HashSet<int>();
        foreach (var item in UnityEngine.Object.FindObjectsOfType<ForestItem>(true))
        {
            if (!InteropAccessor.IsAlive(item)) continue;
            if (!seen.Add(item.gameObject.GetInstanceID())) continue;
            UnityEngine.Object.Destroy(item.gameObject);
            cleared++;
        }
        foreach (var tree in UnityEngine.Object.FindObjectsOfType<WorkableTree>(true))
        {
            if (!InteropAccessor.IsAlive(tree)) continue;
            if (!seen.Add(tree.gameObject.GetInstanceID())) continue;
            UnityEngine.Object.Destroy(tree.gameObject);
            cleared++;
        }
        return cleared;
    }
    /// <summary>鐙珛寤虹瓚妯℃澘娌℃湁鍘熺敓鏂瑰潡鏁版嵁锛岀洿鎺ュ疄渚嬪寲鍒板叧鍗★紝閬垮厤 CloneInto 闈欓粯澶辫触銆?/summary>
    private static void PlaceStandalone(Level level, BackfillTarget kind, LevelBlock template, float x)
    {
        var instance = UnityEngine.Object.Instantiate(template.gameObject, level.transform, false);
        instance.name = template.name + "(Clone)";
        instance.SetActive(false);
        var wrapperBlock = instance.GetComponent<LevelBlock>();
        if (InteropAccessor.IsAlive(wrapperBlock)) UnityEngine.Object.DestroyImmediate(wrapperBlock);

        var y = 0f;
        var z = 0f;
        if (template.transform.childCount > 0)
        {
            var child = template.transform.GetChild(0);
            y = child.localPosition.y;
            z = child.localPosition.z;
        }
        instance.transform.position = new Vector3(x, level.transform.position.y + y, z);
        foreach (var upgrade in instance.GetComponentsInChildren<EraUpgradeBuilding>(true))
        {
            if (!InteropAccessor.IsAlive(upgrade)) continue;
            upgrade.gameObject.SetActive(true);
            upgrade.enabled = true;
        }
        var renderers = instance.GetComponentsInChildren<SpriteRenderer>(true);
        foreach (var renderer in renderers)
            if (InteropAccessor.IsAlive(renderer)) renderer.enabled = true;
        instance.SetActive(true);
        SandboxShopGate.RegisterStandalone(kind.Kind, instance);
        RuntimeServices.Log?.LogInfo(
            $"[ClassicBlockInjector] standalone placed kind={kind} x={F(x)} y={F(y)} z={F(z)} " +
            $"renderers={renderers.Length} children={instance.transform.childCount}");
    }

    private static bool PlaceBackfill(Level level, int island, BackfillTarget kind, LevelBlock template, string source,
        List<Interval> occupied, List<Interval> placedFootprints, bool allowOverlap)
    {
        var ground = level.GroundCollider;
        var center = level.transform.position.x;
        var bounds = InteropAccessor.IsAlive(ground) ? ground.bounds : default;
        var halfWidth = level.levelWidth * 0.5f;
        var left = bounds.size.x > 0f ? bounds.min.x : center - halfWidth;
        var right = bounds.size.x > 0f ? bounds.max.x : center + halfWidth;
        if (halfWidth > 0f)
        {
            left = MathF.Max(left, center - halfWidth);
            right = MathF.Min(right, center + halfWidth);
        }
        var edges = level._levelEdges;
        if (InteropAccessor.IsAlive(edges) && edges.min < 0 && edges.max > 0)
        {
            left = MathF.Max(left, edges.min);
            right = MathF.Min(right, edges.max);
        }
        var preferred = kind.Steed is { } steed ? SteedPoolLayoutPatch.SandboxSide(steed) : PreferredSide(kind.Kind);
        var forced = false;
        if (!TryFindGapWithPaddings(template, occupied, center, left, right, preferred, out var x))
        {
            if (!allowOverlap || !TryFindLeastOverlap(template, occupied, center, left, right, preferred, out x))
            {
                LogGapFailure("Backfill", island, kind, source, template, occupied, left, right);
                return false;
            }
            forced = true;
        }

        ClassicVfxPoolHelper.PrewarmStatue(template);
        var oldStatues = kind is { Steed: null, Kind: ClassicBlockKind.UnlockNewRulerStatue }
            ? SceneStatues(level).Select(statue => statue.GetInstanceID()).ToHashSet() : null;
        var statuesBeforeClone = SceneStatues(level).Select(statue => statue.GetInstanceID()).ToHashSet();
        if (kind.Steed.HasValue) SteedPoolLayoutPatch.PrewarmSteedTemplate(template);
        var childrenBefore = level.transform.childCount;
        if (StandaloneTemplates.Contains(template.GetInstanceID())) PlaceStandalone(level, kind, template, x);
        else template.CloneInto(level, x);
        var worldX = level.transform.childCount > childrenBefore
            ? level.transform.GetChild(level.transform.childCount - 1).position.x : float.NaN;
        LogAnchor(island, kind, level);
        var footprint = BlockInterval(template, x);
        occupied.Add(footprint);
        placedFootprints.Add(footprint);
        if (kind is { Steed: null, Kind: ClassicBlockKind.HermitHouseFire })
            RuntimeServices.Berserkers?.RecordHermitPlacement(island);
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
        else if (StatueRuler(kind.Kind) is { } ruler)
        {
            foreach (var statue in SceneStatues(level))
            {
                if (statuesBeforeClone.Contains(statue.GetInstanceID()) || GetStatueRuler(statue) != ruler) continue;
                ClassicVfxPoolHelper.EnsurePool(statue.swapRulerEffect);
                ClassicVfxPoolHelper.EnsurePool(statue.swapRulerEffectPlayer);
                statue.SetRuler(ruler == MonarchType.Gebel ? statue.GebelLevelIndex : statue.ZangetsuLevelIndex);
            }
        }
        LogPlacement("Backfill", island, kind, source, template, forced ? "OverlapFallback" : "CloneInto", x, worldX);
        return true;
    }
    private static MonarchType? GetStatueRuler(UnlockNewRulerStatue statue) =>
        RulerPatches.GetSandboxStatueRuler(statue) ?? statue.rulerToUnlock;

    private static IEnumerable<UnlockNewRulerStatue> SceneStatues(Level level)
    {
        foreach (var root in level.gameObject.scene.GetRootGameObjects())
            foreach (var statue in root.GetComponentsInChildren<UnlockNewRulerStatue>(true))
                if (InteropAccessor.IsAlive(statue)) yield return statue;
    }

    private static string Describe(Exception exception) => $"{exception.GetType().Name} {Ascii(exception.Message)}";

    private static void LogPlacement(string phase, int island, BackfillTarget kind, string source,
        LevelBlock template, string method, float x, float worldX = float.NaN) =>
        Log(phase, island, kind,
            $"source={source} template={Ascii(template.name)} method={method} posX={x.ToString("0.##", CultureInfo.InvariantCulture)}" +
            (float.IsFinite(worldX) ? $" worldX={worldX.ToString("0.##", CultureInfo.InvariantCulture)}" : string.Empty));

    private static void Log(string phase, int island, BackfillTarget kind, string detail, bool warning = false)
    {
        var message = $"[ClassicBlockInjector] phase={phase} island={island + 1} kind={kind} {detail}";
        if (warning) RuntimeServices.Log?.LogWarning(message);
        else RuntimeServices.Log?.LogInfo(message);
    }
}
