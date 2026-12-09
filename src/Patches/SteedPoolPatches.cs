using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using BlockPlacements = Il2CppSystem.Collections.Generic.List<LevelBlockPlacement>;

namespace KingdomThreeIslands.Patches;

/// <summary>在原生地图生成后调整坐骑地块。</summary>
[HarmonyPatch(typeof(LevelLayout), nameof(LevelLayout.Generate), typeof(LevelConfig))]
internal static class SteedPoolLayoutPatch
{
    private static readonly Dictionary<SteedType, (LevelBlock Block, string Source)> SandboxTemplates = new();

    private readonly record struct Candidate(LevelBlock Block, int PoolOrder)
    {
        public bool FromSharedPool => PoolOrder > 0;
    }

    private static void Postfix(LevelLayout __instance, LevelConfig __0)
    {
        if (!CampaignPatches.IsClassicBiomeActive()) return;
        var islandIndex = ResolveIslandIndex(__0);
        if (ClassicBlockInjector.IsSandboxIsland(islandIndex))
        {
            ConcentrateSandboxSteeds(__instance, __0, islandIndex);
            return;
        }
        var restrict = SteedPoolModel.ShouldRestrictToBasicHorses(islandIndex);
        if (!restrict && !SteedPoolModel.ShouldConcentrateFeaturedSteeds(islandIndex))
        {
            RuntimeServices.Log?.LogInfo($"Steed pool layout skipped for island index {islandIndex}.");
            return;
        }

        var pool = RuntimeServices.Campaign?.SteedPool;
        if (pool is null || !InteropAccessor.IsAlive(__instance) || !InteropAccessor.IsAlive(__0)) return;
        var layout = __instance.layout;
        if (!InteropAccessor.IsAlive(layout)) return;

        var placed = new HashSet<SteedType>();
        var replacementSlots = new List<int>();
        for (var i = 0; i < layout.Count; i++)
        {
            var placement = layout[i];
            if (!InteropAccessor.IsAlive(placement) || GetBlockSteedType(placement.block) is not { } type) continue;
            if (SteedPoolModel.IsIsland1BasicSteed(type) == restrict) placed.Add(type);
            else replacementSlots.Add(i);
        }

        if (restrict && replacementSlots.Count == 0) return;
        if (!restrict && placed.Count >= SteedPoolModel.Island2TargetFeaturedCount)
        {
            LogIsland2Result(placed, 0);
            return;
        }

        var candidates = CollectCandidates(__instance, restrict);
        var needsPrefabs = restrict ? candidates.Count == 0 :
            placed.Count + candidates.Keys.Count(type => !placed.Contains(type)) < SteedPoolModel.Island2TargetFeaturedCount;
        if (needsPrefabs) AddPrefabCandidates(__instance, restrict, candidates);

        if (restrict) RestrictIsland1(pool, layout, placed, replacementSlots, candidates);
        else ConcentrateIsland2(pool, __instance, __0, layout, placed, replacementSlots, candidates);
    }

    internal static int ResolveIslandIndex(LevelConfig config)
    {
        var holder = BiomeHolder.inst;
        if (InteropAccessor.IsAlive(holder) && InteropAccessor.IsAlive(config))
        {
            for (var i = 0; i < CampaignIslandModel.MaxIslandCount; i++)
            {
                if (InteropAccessor.SameNativeObject(holder.GetConfigFromIndex(i), config)) return i;
            }
        }

        CampaignPatches.SyncFromActiveSave();
        return RuntimeServices.Campaign?.CurrentIslandIndex ?? -1;
    }

    private static Dictionary<SteedType, Candidate> CollectCandidates(LevelLayout level, bool basic)
    {
        var matches = new List<(SteedType Type, Candidate Candidate)>();
        var blocks = level.blocks;
        if (InteropAccessor.IsAlive(blocks))
        {
            for (var i = 0; i < blocks.Count; i++)
            {
                var block = blocks[i];
                if (GetBlockSteedType(block) is not { } type || SteedPoolModel.IsIsland1BasicSteed(type) != basic) continue;
                matches.Add((type, new Candidate(block, GetPoolOrder(level, block))));
            }
        }

        // 共享池字典按地块组保存规则，具体预制体仍来自地块列表。
        var candidates = new Dictionary<SteedType, Candidate>();
        foreach (var match in matches.OrderBy(match => match.Candidate.PoolOrder))
            candidates.TryAdd(match.Type, match.Candidate);
        return candidates;
    }

    private static int GetPoolOrder(LevelLayout level, LevelBlock block)
    {
        if (ContainsBlockGroup(level.perCampaignSharedBlocks, block)) return 1;
        if (ContainsBlockGroup(level.perIslandSharedBlocks, block)) return 2;
        return 0;
    }

    private static bool ContainsBlockGroup<T>(Il2CppSystem.Collections.Generic.Dictionary<LevelBlockGroup, T> pool,
        LevelBlock block) => InteropAccessor.IsAlive(pool) &&
        (pool.ContainsKey(block.groupOne) || pool.ContainsKey(block.groupTwo) || pool.ContainsKey(block.groupThree));

    private static void AddPrefabCandidates(LevelLayout level, bool basic, Dictionary<SteedType, Candidate> candidates)
    {
        Add(ClassicBlockInjector.LoadedSceneBlocks());
        Add(Resources.FindObjectsOfTypeAll<LevelBlock>());

        void Add(IEnumerable<LevelBlock> blocks)
        {
            foreach (var block in blocks)
            {
                if (!ClassicBlockInjector.IsTemplateSource(block) || GetBlockSteedType(block) is not { } type ||
                    SteedPoolModel.IsIsland1BasicSteed(type) != basic) continue;
                candidates.TryAdd(type, new Candidate(block, GetPoolOrder(level, block)));
            }
        }
    }

    private static void ConcentrateSandboxSteeds(LevelLayout level, LevelConfig config, int island)
    {
        if (!InteropAccessor.IsAlive(level.layout)) return;
        foreach (var type in SteedPoolModel.GetSandboxFeaturedSteeds())
        {
            try
            {
                var alreadyPlaced = false;
                foreach (var placement in level.layout)
                    if (InteropAccessor.IsAlive(placement) && HasSteedType(placement.block, type))
                    {
                        alreadyPlaced = true;
                        break;
                    }
                if (alreadyPlaced) continue;
                var (template, source) = ResolveSteedTemplate(level, type, scanBlocksScene: true, allowSynthetic: true);
                if (!InteropAccessor.IsAlive(template))
                {
                    RuntimeServices.Log?.LogWarning($"Classic sandbox steed template unavailable: {type}.");
                    continue;
                }
                PrewarmSteedTemplate(template!);
                ClassicBlockInjector.PlaceGeneratedTemplate(level, config, template!, island,
                    new ClassicBlockInjector.BackfillTarget(default, type), source, SandboxSide(type));
            }
            catch (Exception exception)
            {
                RuntimeServices.Log?.LogWarning($"Could not place classic sandbox steed {type} ({exception.GetType().Name}).");
            }
        }
    }

    internal static LevelBlockSide SandboxSide(SteedType type) =>
        type is SteedType.Stag or SteedType.Lizard or SteedType.Bear ? LevelBlockSide.Left : LevelBlockSide.Right;

    internal static (LevelBlock? Template, string Source) ResolveSteedTemplate(LevelLayout? layout, SteedType type,
        bool scanBlocksScene, bool allowSynthetic)
    {
        if (SandboxTemplates.TryGetValue(type, out var cached) && InteropAccessor.IsAlive(cached.Block) &&
            (allowSynthetic || cached.Source != "SteedPrefab")) return cached;

        var layoutBlocks = InteropAccessor.IsAlive(layout) ? ToManaged(layout!.blocks) : null;
        var sceneBlocks = scanBlocksScene ? ClassicBlockInjector.LoadedSceneBlocks().ToArray() : Array.Empty<LevelBlock>();
        var memoryBlocks = Resources.FindObjectsOfTypeAll<LevelBlock>();
        var source = "Layout";
        var block = FindBlock(layoutBlocks, templateOnly: false);
        if (!InteropAccessor.IsAlive(block))
        {
            source = "BlocksScene";
            block = FindBlock(sceneBlocks, templateOnly: true);
        }
        if (!InteropAccessor.IsAlive(block))
        {
            source = "LoadedMemory";
            block = FindBlock(memoryBlocks, templateOnly: true);
        }

        Steed? replacement = null;
        if (!InteropAccessor.IsAlive(block) && allowSynthetic)
        {
            source = "SteedPrefab";
            replacement = FindSteedPrefab(type);
            if (!InteropAccessor.IsAlive(replacement)) return (null, "None");

            block = BasicTemplate(layoutBlocks) ?? BasicTemplate(sceneBlocks) ?? BasicTemplate(memoryBlocks);
        }

        if (!InteropAccessor.IsAlive(block)) return (null, "None");
        // 旧档异步卸载模板场景前，复制需要持久保留的模板和场景坐骑引用。
        var template = ClassicBlockInjector.CloneSteedTemplate(block!, type, replacement);
        return SandboxTemplates[type] = (template, source);

        LevelBlock? FindBlock(IEnumerable<LevelBlock>? blocks, bool templateOnly) =>
            blocks?.FirstOrDefault(candidate => (!templateOnly || ClassicBlockInjector.IsTemplateSource(candidate)) &&
                HasSteedType(candidate, type));

        static LevelBlock? BasicTemplate(IEnumerable<LevelBlock>? blocks) =>
            blocks?.FirstOrDefault(candidate => ClassicBlockInjector.IsTemplateSource(candidate) &&
                GetBlockSteedType(candidate) is { } basic && SteedPoolModel.IsIsland1BasicSteed(basic) &&
                InteropAccessor.IsAlive(candidate.GetComponentInChildren<SteedSpawn>(true)));

        static LevelBlock[]? ToManaged(Il2CppSystem.Collections.Generic.List<LevelBlock>? blocks)
        {
            if (!InteropAccessor.IsAlive(blocks)) return null;
            var result = new LevelBlock[blocks!.Count];
            for (var i = 0; i < result.Length; i++) result[i] = blocks[i];
            return result;
        }
    }

    private static Steed? FindSteedPrefab(SteedType type)
    {
        var holder = BiomeHolder.inst;
        var biomes = InteropAccessor.IsAlive(holder) ? holder.biomeData : null;
        Steed? canonicalMatch = null;
        if (InteropAccessor.IsAlive(biomes))
            foreach (var biome in biomes!)
            {
                var assets = InteropAccessor.IsAlive(biome) ? biome.biomeSpecificAssets : null;
                var steeds = InteropAccessor.IsAlive(assets) ? assets!.biomeSteeds : null;
                if (!InteropAccessor.IsAlive(steeds)) continue;
                foreach (var steed in steeds!)
                    if (Matches(steed)) return steed;
            }

        foreach (var steed in Resources.FindObjectsOfTypeAll<Steed>())
            if (Matches(steed)) return steed;
        return canonicalMatch;

        bool Matches(Steed steed)
        {
            if (!ClassicBlockInjector.IsTemplateSource(steed)) return false;
            if (steed.steedType == type) return true;
            if (SteedPoolModel.Canonicalize(steed.steedType) == type) canonicalMatch ??= steed;
            return false;
        }
    }

    internal static void PrewarmSteedTemplate(LevelBlock template)
    {
        foreach (var spawn in template.GetComponentsInChildren<SteedSpawn>(true))
        {
            if (!InteropAccessor.IsAlive(spawn) || !InteropAccessor.IsAlive(spawn.steeds)) continue;
            foreach (var steed in spawn.steeds)
                if (InteropAccessor.IsAlive(steed)) ClassicVfxPoolHelper.EnsurePool(steed.gameObject);
        }
    }

    internal static bool HasSteedType(SteedSpawn spawn, SteedType type) =>
        InteropAccessor.IsAlive(spawn.steeds) && spawn.steeds.Any(steed => GetSteedType(steed) == type);

    private static bool HasSteedType(LevelBlock? block, SteedType type) =>
        InteropAccessor.IsAlive(block) &&
        (block!.GetComponentsInChildren<SteedSpawn>(true).Any(spawn => InteropAccessor.IsAlive(spawn) && HasSteedType(spawn, type)) ||
         block.GetComponentsInChildren<Steed>(true).Any(steed => GetSteedType(steed) == type));

    private static SteedType? GetBlockSteedType(LevelBlock? block)
    {
        if (!InteropAccessor.IsAlive(block)) return null;
        var spawns = block!.GetComponentsInChildren<SteedSpawn>(true);
        if (InteropAccessor.IsAlive(spawns))
        {
            for (var i = 0; i < spawns.Length; i++)
            {
                var spawn = spawns[i];
                if (!InteropAccessor.IsAlive(spawn)) continue;
                var steeds = spawn.steeds;
                if (!InteropAccessor.IsAlive(steeds)) continue;
                for (var j = 0; j < steeds.Length; j++)
                {
                    if (GetSteedType(steeds[j]) is { } type) return type;
                }
            }
        }

        var children = block.GetComponentsInChildren<Steed>(true);
        if (!InteropAccessor.IsAlive(children)) return null;
        for (var i = 0; i < children.Length; i++)
        {
            if (GetSteedType(children[i]) is { } type) return type;
        }

        return null;
    }

    private static SteedType? GetSteedType(object? entry)
    {
        if (!InteropAccessor.IsAlive(entry)) return null;
        var steed = entry is GameObject gameObject ? gameObject.GetComponent<Steed>() : entry as Steed;
        if (!InteropAccessor.IsAlive(steed)) return null;
        var type = SteedPoolModel.Canonicalize(steed!.steedType);
        return SteedPoolModel.IsIsland1BasicSteed(type) || SteedPoolModel.IsFeaturedSteed(type) ? type : null;
    }

    private static void RestrictIsland1(SteedPoolModel pool, BlockPlacements layout, HashSet<SteedType> placed,
        List<int> replacementSlots, Dictionary<SteedType, Candidate> candidates)
    {
        var replaced = 0;
        foreach (var index in replacementSlots)
        {
            if (pool.SelectIsland1Replacement(candidates.Keys, placed) is not { } type) break;
            ReplaceBlock(layout, index, candidates[type].Block, false);
            placed.Add(type);
            replaced++;
        }

        RuntimeServices.Log?.LogInfo($"Island 1 replaced {replaced} of {replacementSlots.Count} featured steed blocks with basic horses.");
    }

    private static void ConcentrateIsland2(SteedPoolModel pool, LevelLayout level, LevelConfig config,
        BlockPlacements layout, HashSet<SteedType> placed, List<int> replacementSlots,
        Dictionary<SteedType, Candidate> candidates)
    {
        var nextSlot = 0;
        var nextSide = LevelBlockSide.Left;
        var blocked = 0;
        while (placed.Count < SteedPoolModel.Island2TargetFeaturedCount)
        {
            var missing = pool.SelectIsland2MissingFeatured(placed, candidates.Keys);
            if (missing.Count == 0) break;

            var type = missing[0];
            var candidate = candidates[type];
            if (nextSlot < replacementSlots.Count)
            {
                ReplaceBlock(layout, replacementSlots[nextSlot++], candidate.Block, candidate.FromSharedPool);
            }
            else if (TryAddBlock(level, config, layout, candidate, nextSide))
            {
                nextSide = OppositeSide(nextSide);
            }
            else if (!TryAddBlock(level, config, layout, candidate, OppositeSide(nextSide)))
            {
                // 两侧都无法放置时，继续尝试剩余特色坐骑。
                candidates.Remove(type);
                blocked++;
                continue;
            }

            placed.Add(type);
        }

        LogIsland2Result(placed, blocked);
    }

    private static void ReplaceBlock(BlockPlacements layout, int index, LevelBlock block, bool fromSharedPool)
    {
        var placement = layout[index];
        placement.block = block;
        placement.fromSharedPool = fromSharedPool;
        layout[index] = placement;
    }

    private static bool TryAddBlock(LevelLayout level, LevelConfig config, BlockPlacements layout, Candidate candidate,
        LevelBlockSide side)
    {
        var count = layout.Count;
        level.AddBlock(config, candidate.Block, candidate.FromSharedPool, new Il2CppSystem.Nullable<LevelBlockSide>(side));
        return layout.Count > count;
    }

    private static LevelBlockSide OppositeSide(LevelBlockSide side) =>
        side == LevelBlockSide.Left ? LevelBlockSide.Right : LevelBlockSide.Left;

    private static void LogIsland2Result(HashSet<SteedType> placed, int blocked)
    {
        var steeds = placed.Count == 0 ? "none" : string.Join(", ", placed);
        RuntimeServices.Log?.LogInfo($"Island 2 featured steeds ({placed.Count}/{SteedPoolModel.Island2TargetFeaturedCount}): {steeds}. " +
            $"Native placement rejected {blocked} candidates on both sides.");
    }
}

/// <summary>在第一岛的原生坐骑生成入口执行基础战马兜底。</summary>
[HarmonyPatch(typeof(SteedSpawn), nameof(SteedSpawn.SpawnSteed))]
internal static class SteedPoolSpawnPatch
{
    private static bool _warnedMissingBasicHorse;

    private static bool Prefix(ref Steed __0)
    {
        if (!CampaignPatches.IsClassicBiomeActive()) return true;
        var campaign = RuntimeServices.Campaign;
        if (campaign is null || !campaign.IsClassicCampaign || !SteedPoolModel.ShouldRestrictToBasicHorses(campaign.CurrentIslandIndex) ||
            !InteropAccessor.IsAlive(__0) || SteedPoolModel.IsIsland1BasicSteed(__0.steedType)) return true;

        var prefabs = new Dictionary<SteedType, Steed>();
        var steeds = Resources.FindObjectsOfTypeAll<Steed>();
        if (InteropAccessor.IsAlive(steeds))
        {
            for (var i = 0; i < steeds.Length; i++)
            {
                var steed = steeds[i];
                if (!InteropAccessor.IsAlive(steed) || !SteedPoolModel.IsIsland1BasicSteed(steed.steedType)) continue;
                var gameObject = steed.gameObject;
                if (InteropAccessor.IsAlive(gameObject) && !gameObject.scene.IsValid()) prefabs.TryAdd(steed.steedType, steed);
            }
        }

        if (campaign.SteedPool.SelectIsland1Replacement(prefabs.Keys, new HashSet<SteedType>()) is { } type)
        {
            __0 = prefabs[type];
        }
        else if (!_warnedMissingBasicHorse)
        {
            _warnedMissingBasicHorse = true;
            RuntimeServices.Log?.LogWarning("No loaded basic horse prefab was found for Island 1. The original steed will spawn.");
        }
        return true;
    }
}

[HarmonyPatch(typeof(Steed), nameof(Steed.BecomeTired))]
internal static class InfiniteSteedStaminaPatch
{
    private static bool Prefix(Steed __instance)
    {
        if (!RuntimeServices.IsInfiniteResourcesEnabled || !CampaignPatches.IsClassicBiomeActive() ||
            AbilityPatches.IsCoopTransitioning || !AbilityPatches.IsManagedLocalPlayer(__instance.Rider)) return true;
        __instance.Stamina = MathF.Max(1f, __instance.Stamina);
        __instance._tiredTimer = 0f;
        return false;
    }
}
