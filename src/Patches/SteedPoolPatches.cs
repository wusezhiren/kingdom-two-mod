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
    private readonly record struct Candidate(LevelBlock Block, int PoolOrder)
    {
        public bool FromSharedPool => PoolOrder > 0;
    }

    private static void Postfix(LevelLayout __instance, LevelConfig __0)
    {
        if (!CampaignPatches.IsClassicBiomeActive()) return;
        var islandIndex = ResolveIslandIndex(__0);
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
        var biomeSteeds = basic ? null : GetBiomeSteedTypes();
        var blocks = Resources.FindObjectsOfTypeAll<LevelBlock>();
        if (!InteropAccessor.IsAlive(blocks)) return;
        for (var i = 0; i < blocks.Length; i++)
        {
            var block = blocks[i];
            if (!InteropAccessor.IsAlive(block)) continue;
            var gameObject = block.gameObject;
            if (!InteropAccessor.IsAlive(gameObject) || gameObject.scene.IsValid()) continue;
            if (GetBlockSteedType(block) is not { } type || SteedPoolModel.IsIsland1BasicSteed(type) != basic) continue;
            if (biomeSteeds is not null && !biomeSteeds.Contains(type)) continue;
            if (!candidates.ContainsKey(type)) candidates.Add(type, new Candidate(block, GetPoolOrder(level, block)));
        }
    }

    private static HashSet<SteedType> GetBiomeSteedTypes()
    {
        var types = new HashSet<SteedType>();
        var holder = BiomeHolder.inst;
        if (!InteropAccessor.IsAlive(holder)) return types;
        var assets = holder.curBiomeAssets;
        if (!InteropAccessor.IsAlive(assets)) return types;
        var steeds = assets.biomeSteeds;
        if (!InteropAccessor.IsAlive(steeds)) return types;

        for (var i = 0; i < steeds.Count; i++)
        {
            if (GetSteedType(steeds[i]) is { } type) types.Add(type);
        }

        return types;
    }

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
