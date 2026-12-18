using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using UnityEngine;
using Group = LevelBlockGroup;
using Object = UnityEngine.Object;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// A single synchronous Level.GenerateInternal call. The caller verifies the actual session,
// virgin island and scene before arming the prefix, then disposes the clone in the finalizer.
// Do not install this as a general biome override or reuse it to repair a restored island.
internal sealed class FiveIslandGeneration(V voyage, Func<bool> verified) : IDisposable
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private LevelConfig? original, copy, observedOverride;
    private Level? level;
    private FiveIslandGenerationPlan? plan;
    private bool attempted, inspected, disposed;
    internal string Stage { get; private set; } = "idle";
    internal string Summary { get; private set; } = "";
    internal bool Accepted { get; private set; }
    internal IReadOnlyList<CampaignLayout.Point> Deferred => plan?.Deferred ?? Array.Empty<CampaignLayout.Point>();

    private bool Current()
    {
        if (disposed || thread != Environment.CurrentManagedThreadId || !verified() || disposed ||
            level == null || original == null || Managers._Inst?._level != level) return false;
        var holder = BiomeHolder.inst;
        int land = voyage.Current - 1;
        return holder != null && holder.BiomeIndex == BiomeHolder.OakAndBirchBiomeIndex &&
            holder.overrideLevelConfig == observedOverride &&
            holder.curBiomeData?.levelConfigs is { } configs && land >= 0 && land < configs.Length &&
            configs[land] == original &&
            holder.GetConfigFromIndex(land) == original;
    }

    // Prefix passes ref __0. Nothing is published before both the table and GetCount agree.
    internal bool TryPrepare(Level active, ref LevelConfig config)
    {
        if (attempted || disposed || thread != Environment.CurrentManagedThreadId) return false;
        attempted = true;
        try
        {
            Stage = "session";
            original = config;
            level = active;
            // The native loader can leave an override assigned even on normal starts.
            // Both the raw biome table and the effective lookup must agree on the actual argument.
            observedOverride = BiomeHolder.inst?.overrideLevelConfig;
            if (!Current()) return false;
            Stage = "groups";
            if (config.sharedBlocksConfigs is { Length: > 0 }) return false;
            var source = config.groupCounts;
            var ranges = new Dictionary<Group, IntRange>();
            foreach (var entry in source)
                if (entry == null || !ranges.TryAdd(entry.group, entry.count)) return false;
            Stage = "plan";
            plan = FiveIslandGenerationPlan.Create(voyage, ranges, config.gemCount);
            Summary = $"island={voyage.Current} gems={plan.Gems} deferred={plan.Deferred.Length} clearings={plan.Ranges[Group.Clearing].min}";
            Stage = "clone";
            var clone = Object.Instantiate(config);
            if (clone == null || clone == config) return false;
            copy = clone;
            var entries = new Il2CppSystem.Collections.Generic.List<LevelGroupCount>();
            var counts = new Il2CppSystem.Collections.Generic.Dictionary<int, IntRange>();
            foreach (var entry in source)
            {
                var range = plan.Ranges[entry.group];
                entries.Add(new LevelGroupCount { group = entry.group, count = range });
                counts.Add((int)entry.group, range);
            }
            clone.groupCounts = entries;
            clone._counts = counts;
            clone.gemCount = plan.Gems;
            clone.minLevelWidth = plan.Width(config.minLevelWidth);
            Summary += $" width={config.minLevelWidth}->{clone.minLevelWidth}";
            Stage = "readback";
            if (clone.groupCounts.Pointer == source.Pointer || clone._counts.Pointer == config._counts?.Pointer ||
                clone.gemCount != plan.Gems || clone.minLevelWidth != plan.Width(config.minLevelWidth)) return false;
            foreach (var (group, range) in plan.Ranges)
            {
                var effective = clone.GetCount(group);
                if (effective.min != range.min || effective.max != range.max) return false;
            }
            Stage = "recheck";
            if (!Current() || config != original) return false;
            config = clone;
            Stage = "prepared";
            return true;
        }
        catch (Exception) { return false; }
        finally { if (Stage != "prepared") Dispose(); }
    }

    // LevelLayout.Generate postfix, before the generator clones its chosen blocks.
    // This checks template selection only. Scene contents and chest payments need separate checks.
    internal bool CheckLayout(LevelLayout layout, LevelConfig config)
    {
        if (thread != Environment.CurrentManagedThreadId || disposed) return false;
        if (inspected || Stage != "prepared")
        {
            Stage = "unexpected-layout";
            return Accepted = false;
        }
        inspected = true;
        try
        {
            Stage = "layout";
            if (!Current() || copy == null || copy != config || layout?.layout == null || plan == null) return false;
            var placements = new List<FiveIslandGenerationPlan.Placement>();
            int camps = 0, merchants = 0;
            foreach (var placement in layout.layout)
            {
                var block = placement?.block;
                if (placement == null || block == null || !float.IsFinite(placement.position)) return false;
                placements.Add(new(block.groupOne, block.groupTwo, block.groupThree, placement.position));
                camps += block.GetComponentsInChildren<BeggarCamp>(true).Length;
                merchants += block.GetComponentsInChildren<MerchantSpawner>(true).Length;
            }
            Summary += $" blocks={placements.Count} camps={camps} merchants={merchants} clear={placements.Count(p => p.Has(Group.Clearing))} forest={placements.Count(p => p.Has(Group.Forest))}";
            Stage = plan.Check(placements, camps, merchants);
            if (Stage != "matched") return false;
            Stage = "layout-session";
            if (!Current()) return false;
            Stage = "matched";
            return Accepted = true;
        }
        catch (Exception) { return false; }
    }

    public void Dispose()
    {
        if (disposed) return;
        if (Environment.CurrentManagedThreadId != thread) throw new InvalidOperationException();
        disposed = true;
        if (copy != null) Object.Destroy(copy);
        original = copy = observedOverride = null;
        level = null;
    }
}
