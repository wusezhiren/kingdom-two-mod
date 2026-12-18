using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using G = LevelBlockGroup;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// Classic biome groups from build 27444405. Keep unrelated native ranges, including
// forests, bridges, coins, the tutorial, starting area, player, boat and both ends.
internal sealed record FiveIslandGenerationPlan(Dictionary<G, IntRange> Ranges, int Gems,
    CampaignLayout.Point[] Deferred, int Camps, int Merchants, G Start, G Spawn)
{
    private static readonly Dictionary<string, G> Classic = new(StringComparer.Ordinal) {
        ["core.camp"] = G.BeggarCamp, ["core.merchant"] = G.Merchant, ["core.chest"] = G.GemChest,
        ["core.portal"] = G.Portal, ["core.stone"] = G.Quarry, ["core.iron"] = G.Mine,
        ["core.archer"] = G.StatueArcher, ["core.builder"] = G.StatueWorker,
        ["core.farmer"] = G.StatueFarmer, ["core.knight"] = G.StatueKnight,
        ["core.stable"] = G.HermitHouseHorsekeeper, ["core.ballista"] = G.HermitHouseBallista,
        ["core.baker"] = G.HermitHouseBaker, ["core.knight-hermit"] = G.HermitHouseKnight,
        ["core.horn"] = G.HermitHouseHorn, ["core.griffin"] = G.SteedGriffin, ["core.lizard"] = G.SteedSwamp
    };
    private static readonly G[] Controlled = Classic.Values.Concat(new[] {
        G.Statues, G.Hermits, G.Steeds, G.SteedMeadow, G.SteedCave, G.SteedSakura, G.SteedGrave, G.SteedWaterfall
    }).ToArray();

    // Reserve terrain for additions before the native generator fills the remaining width with forest.
    internal int Width(int baseline)
    {
        if (baseline <= 0 || baseline > 10000) throw new InvalidDataException();
        return checked(baseline + Deferred.Length * 48);
    }

    internal static FiveIslandGenerationPlan Create(V voyage, Dictionary<G, IntRange> source, int gems)
    {
        int island = voyage.Current;
        voyage.RequireActiveIsland(voyage.Capture().Owner, island);
        if (voyage.At(island) != new V.Island(voyage.VisitedCount, false, "") || gems < 0 ||
            source.Any(p => p.Value.min < 0 || p.Value.max < p.Value.min)) throw new InvalidDataException();

        // The tutorial has its own camp and merchant. Each classic wide variant contains a camp.
        var start = island switch { 1 => G.StartingAreaMovedCutTreeTutorial, 2 or 3 => G.StartingAreaWide, _ => G.StartingAreaTight };
        var spawn = island == 1 ? G.PlayerSpawnTitle : G.PlayerSpawn;
        foreach (var group in new[] { start, spawn, G.EndLeft, G.EndRight, G.Beach, G.Cliff })
            if (source[group] is not { min: 1, max: 1 }) throw new InvalidDataException();
        if (island == 1 && source[G.Boat] is not { min: 1, max: 1 }) throw new InvalidDataException();
        var counts = Controlled.ToDictionary(g => g, g => source.ContainsKey(g) ? 0 : throw new InvalidDataException());
        var deferred = new List<CampaignLayout.Point>();
        int bonus = 0;
        foreach (var point in FiveIslandLayout.Generate(voyage, island).Points)
        {
            if (point.Item.Id.StartsWith("extras.", StringComparison.Ordinal)) { deferred.Add(point); continue; }
            var group = Classic[point.Item.Id];
            counts[group]++;
            if (group == G.GemChest) bonus = point.Diamonds;
            if (point.Item.Kind is "statue" or "hermit" or "mount")
                counts[point.Item.Kind switch { "statue" => G.Statues, "hermit" => G.Hermits, _ => G.Steeds }]++;
        }
        int camps = counts[G.BeggarCamp], merchants = counts[G.Merchant];
        counts[G.BeggarCamp] -= start == G.StartingAreaTight ? 0 : 1;
        counts[G.Merchant] -= island == 1 ? 1 : 0;
        var chests = source[G.GemChest];
        if (counts.Values.Any(n => n < 0) || counts[G.GemChest] != 1 || bonus <= 0 ||
            counts[G.Portal] % 2 != 0 || chests.max != chests.min) throw new InvalidDataException();
        counts[G.GemChest] = checked(chests.min + 1);
        var ranges = new Dictionary<G, IntRange>(source);
        foreach (var (group, count) in counts) ranges[group] = new IntRange { min = count, max = count };
        var clear = source[G.Clearing];
        ranges[G.Clearing] = new IntRange { min = checked(clear.min + deferred.Count),
            max = checked(clear.max + deferred.Count) };
        return new(ranges, checked(gems + bonus), deferred.ToArray(), camps, merchants, start, spawn);
    }

    internal readonly record struct Placement(G First, G Second, G Third, float Position)
    {
        internal bool Has(G group) => First == group || Second == group || Third == group;
    }

    internal string Check(List<Placement> blocks, int camps, int merchants)
    {
        if (camps != Camps || merchants != Merchants) return "population";
        foreach (var g in Controlled.Concat(new[] { Start, Spawn, G.Boat, G.Chest, G.EndLeft, G.EndRight, G.Beach, G.Cliff }))
        {
            int count = blocks.Count(b => b.Has(g));
            if (count < Ranges[g].min || count > Ranges[g].max) return $"group-{g}-{count}";
        }
        var center = blocks.Single(b => b.Has(Start)).Position;
        var portals = blocks.Where(b => b.Has(G.Portal)).ToArray();
        int pairs = portals.Length / 2;
        if (portals.Count(b => b.Position < center) != pairs || portals.Count(b => b.Position > center) != pairs)
            return "portal-sides";
        if (pairs > 0)
        {
            float left = portals.Where(b => b.Position < center).Max(b => b.Position);
            float right = portals.Where(b => b.Position > center).Min(b => b.Position);
            foreach (var block in blocks)
                if (!block.Has(G.Portal) && (block.Has(G.Chest) || Classic.Values.Any(block.Has)) &&
                    (block.Position <= left || block.Position >= right)) return "portal-order";
        }
        return "matched";
    }
}
