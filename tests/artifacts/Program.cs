using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Reserve = KingdomThreeIslands.Adapters.FiveIslandArtifactsReservation;

int checks = 0;
void Require(bool result, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!result) throw new InvalidOperationException($"Failed check {checks + 1} at line {line}");
    checks++;
}
void Reject(V voyage)
{
    try { _ = new FiveIslandArtifactsPlan(voyage); }
    catch (Exception e) when (e is InvalidDataException or NotSupportedException)
    {
        checks++;
        return;
    }
    throw new InvalidOperationException("Unexpected artifact eligibility");
}

var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 314159, "baseline");
var initial = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
Reject(initial.ObserveIsland(owner, 1, "existing", false));
Reject(initial.ObserveIsland(owner, 1, "", true));
var opened = initial;
V.OpenBonus(ref opened, owner, 1);
Reject(opened);
var directions = new HashSet<string>();
foreach (var order in new[] { new[] { 1, 2, 3, 4, 5 }, new[] { 1, 3, 2, 4, 5 } })
for (int seed = 0; seed < 16; seed++)
{
    var context = owner with { Seed = seed };
    var voyage = V.Start(context, 1, new(V.Technology.Wood, context.CursedBaseline));
    foreach (var n in order)
    {
        if (n != 1) voyage = voyage.Sail(context, voyage.Current, n, true, V.Outcome.Arrived);
        var batch = new FiveIslandArtifactsPlan(voyage);
        string[] ids = n switch {
#if RA_SITE_DRILL
            1 => ["extras.thor", "extras.ra-site", "extras.ra-mirror", "extras.ra-mirror", "extras.ra-statue"],
#else
            1 => ["extras.thor", "extras.ra"],
#endif
            2 => ["extras.gebel", "extras.cat-cart"],
            3 => ["extras.heimdall", "extras.alfred", "extras.fire", "extras.day-night"],
            4 => ["extras.hel", "extras.zangetsu", "extras.sleipnir"], 5 => ["extras.anubis", "extras.cerberus"],
            _ => throw new InvalidOperationException()
        };
        var points = batch.Layout.Points;
        Require(batch.Island == n && points.Select(p => p.Item.Id).Order().SequenceEqual(ids.Order()));
        Require(batch.Norse == (n != 5) && batch.Egyptian == (n is 1 or 5));
        Require(batch.Greek == (n is 3 or 5) && batch.Deadlands == (n is 2 or 3 or 4));
        Require(points.All(p => batch.Key(p) == $"{context.RunId:N}/{n}/{p.Id}"));
        Require(batch.Pairs == Math.Min(3, n - 1));
        var gates = Enumerable.Range(0, batch.Pairs).SelectMany(i => new[] { 150f + 5*i, -150f - 5*i }).ToArray();
        var edges = new B.Span(-210, 210);
        var sites = points.ToDictionary(p => p.Id, _ => (B.Site)new B.Pending(-8, 16));
        B.Span[] obstacles = [new(-31, -25), new(27, 48)];
        Require(batch.TryPlan(edges, 0, obstacles, gates, sites, out var placements));
        Require(!batch.TryPlan(new(float.NaN, 210), 0, obstacles, gates, sites, out _));
        Require(batch.TryPlan(edges, 0, obstacles.Reverse().ToArray(), gates.Reverse().ToArray(), sites, out var again)
            && placements.SequenceEqual(again));
        Require(placements.Length == ids.Length && placements.All(p => !obstacles.Any(b =>
            b.Left < p.Bounds.Right && b.Right > p.Bounds.Left) && p.Bounds.Left > -150 && p.Bounds.Right < 150));
        if (n == 1)
        {
            directions.Add(string.Join(",", points.Select(p => $"{p.Item.Id}/{Math.Sign(p.X)}")));
            Require(!batch.TryPlan(edges, 0, obstacles, [50], sites, out _));
        }
        else
        {
            Require(!batch.TryPlan(edges, 0, obstacles, gates.Select(Math.Abs).ToArray(), sites, out _));
            Require(!batch.TryPlan(edges, 0, obstacles, gates[1..], sites, out _));
            Require(batch.TryPlan(edges, 0, obstacles, gates.Select(x => x > 0 ? 145f : -145f).ToArray(), sites, out _)
                == (batch.Pairs == 1));
            Require(!batch.TryPlan(edges, 0, obstacles, gates.Select(x => x / 6).ToArray(), sites, out _));
        }
        Require(!batch.TryPlan(edges, 0, [edges], gates, sites, out var rejected) && rejected.Length == 0);
        sites[points[0].Id] = new B.Present(new(-75, -65));
        Require(!batch.TryPlan(edges, 0, [], gates, sites, out _));
        sites.Remove(points[0].Id);
        Require(!batch.TryPlan(edges, 0, [], gates, sites, out _));
    }
    Reject(voyage.Sail(context, 5, 1, true, V.Outcome.Arrived));
}
Require(directions.Count > 1);

#if RA_SITE_DRILL
Dictionary<string, B.Site> Measured(FiveIslandArtifactsPlan batch) => batch.Layout.Points.ToDictionary(
    p => p.Id, p => (B.Site)FiveIslandArtifactsPlan.Reserve(p.Item.Id switch
    {
        "extras.thor" => new(-5f, 10.09f),
        FiveIslandArtifactsPlan.Altar => new(-6.25f, 12.5f),
        FiveIslandArtifactsPlan.Mirror or FiveIslandArtifactsPlan.Statue => new(-2, 4),
        _ => throw new InvalidDataException()
    }));
Dictionary<string, B.Site> NativeSizes(FiveIslandArtifactsPlan batch)
{
    var result = Measured(batch);
    foreach (var point in batch.Layout.Points.Where(p => p.Item.Id is FiveIslandArtifactsPlan.Mirror or FiveIslandArtifactsPlan.Statue))
        result[point.Id] = FiveIslandArtifactsPlan.Reserve(
            FiveIslandArtifactsPlan.CargoFootprint(new(-.5f, .95f), 0, 1, 0, 1.1f));
    return result;
}
Require(FiveIslandArtifactsPlan.CargoFootprint(new(-.5f, .95f), 0, 1, 0, 1.1f) == new B.Pending(-1.1f, 2.2f));
Require(FiveIslandArtifactsPlan.CargoFootprint(new(-2, 4), 0, 1, 0, 1.1f) == new B.Pending(-2, 4));
Require(FiveIslandArtifactsPlan.CargoFootprint(new(-.5f, .95f), -1, 2, 1, 1.5f) == new B.Pending(-3, 5.5f));
foreach (int seed in Enumerable.Range(0, 16))
{
    var context = owner with { Seed = seed };
    var voyage = V.Start(context, 1, new(V.Technology.Wood, context.CursedBaseline));
    var batch = new FiveIslandArtifactsPlan(voyage);
    var points = batch.Layout.Points;
    Require(batch.FreeRa && batch.Pairs == 0 && points.Length == 5 &&
        points.Select(p => batch.Key(p)).Distinct().Count() == 5);
    var original = KingdomThreeIslands.Models.FiveIslandLayout.Generate(voyage, 1);
    Require(original.Points.Count(p => p.Item.Id == "extras.ra") == 1 &&
        original.Points.All(p => p.Item.Id != FiveIslandArtifactsPlan.Altar));
    Require(points.Single(p => p.Item.Id == "extras.thor") == original.Points.Single(p => p.Item.Id == "extras.thor"));
    Require(points.All(p => p.Marker == 0 && p.Diamonds == 0 && p.Item.Kind == "artifact"));
    var mirrors = points.Where(p => p.Item.Id == FiveIslandArtifactsPlan.Mirror).ToArray();
    Require(mirrors.Length == 2 && mirrors[0].Id != mirrors[1].Id && mirrors[0].Item.Key == mirrors[1].Item.Key);
    var all = batch.Arrangements().ToArray();
    string Shape(CampaignLayout l) => string.Join("/", l.Points.OrderBy(p => p.X)
        .Select(p => $"{Math.Sign(p.X)}{p.Item.Id}"));
    Require(all[0] == batch.Layout && all.Length == 360 && all.Select(Shape).Distinct().Count() == 360);
    Require(all.All(a => a.Points.Select(p => p.Id).Order().SequenceEqual(points.Select(p => p.Id).Order())));
    Require(all.All(a => a.Points.Where(p => p.Item.Id == FiveIslandArtifactsPlan.Mirror)
        .Select(p => p.Id).SequenceEqual(mirrors.Select(p => p.Id))));
    var sizes = Measured(batch);
    B.Span edges = new(-180, 180);
    B.Span[] tight = [new(-180, -61.1f), new(-55.8f, -35.3f), new(-21, 21),
        new(32.75f, 50), new(55.1f, 75), new(80.1f, 180)];
    Require(batch.TryPlan(edges, 0, tight, [], sizes, out var plan) && plan.Length == 5);
    Require(plan.Single(p => p.Point.Item.Id == FiveIslandArtifactsPlan.Altar).Point.X < 0 &&
        plan.Single(p => p.Point.Item.Id == "extras.thor").Point.X > 0);
    Require(batch.TryPlan(edges, 0, tight.Reverse().ToArray(), [], sizes, out var reverse) && plan.SequenceEqual(reverse));
    var actual = batch.Layout with { Points = plan.Select(p => p.Point).ToArray() };
    var entries = plan.Select(p => new SiteInventory.Entry(batch.Key(p.Point), p.Point.Item.Id, p.Anchor, p.Bounds)).ToArray();
    Require(SiteInventory.TryRestore(actual, owner.RunId, 1, entries, entries.Reverse().ToArray(),
        new HashSet<string>(), edges, 0, tight, out _));
    Require(!batch.TryPlan(edges, 0, tight.Append(new B.Span(54, 56)).ToArray(), [], sizes, out var none) && none.Length == 0);
    sizes[mirrors[0].Id] = new B.Pending(-1, 2);
    Require(!batch.TryPlan(edges, 0, [], [], sizes, out _));
}
#else
// Trial 6a794fcb reported 879 obstacles and two left-hand sites, 4.47 and 10.09.
// The coordinates were not recorded. Exercise deterministic synthetic gaps at those widths.
foreach (int seed in Enumerable.Range(0, 64))
{
    var context = owner with { Seed = seed };
    var batch = new FiveIslandArtifactsPlan(V.Start(context, 1, new(V.Technology.Wood, context.CursedBaseline)));
    var sites = batch.Layout.Points.ToDictionary(p => p.Id, p => (B.Site)FiveIslandArtifactsPlan.Reserve(
        p.Item.Id == "extras.ra" ? new(-1.75f, 4.47f) : new(-5f, 10.09f)));
    var arrangements = batch.Arrangements().ToArray();
    string Shape(CampaignLayout candidate) => string.Join("/", candidate.Points.OrderBy(p => p.X)
        .Select(p => $"{Math.Sign(p.X)}{p.Item.Id}"));
    Require(arrangements.Length == 6 && arrangements.Select(Shape).Distinct().Count() == 6);
    Require(arrangements[0] == batch.Layout);
    Require(arrangements.All(candidate => candidate.Points.All(p =>
        p with { X = 0 } == batch.Layout.Points.Single(s => s.Id == p.Id) with { X = 0 })));

    B.Span edges = new(-270, 270);
    B.Span[] crowded = Enumerable.Range(0, 879)
        .Select(i => new B.Span(-269 + i * .28f, -266 + i * .28f)).ToArray();
    Require(batch.TryPlan(edges, 0, crowded, [], sites, out var plan));
    Require(plan.All(p => p.Bounds.Left >= 22 && p.Bounds.Right <= 254) &&
        plan[1].Bounds.Left >= plan[0].Bounds.Right + .5f);
    Require(batch.TryPlan(edges, 0, crowded.Reverse().ToArray(), [], sites, out var repeat) &&
        plan.SequenceEqual(repeat));
    var saved = plan.Select(p => new SiteInventory.Entry(batch.Key(p.Point), p.Point.Item.Id, p.Anchor, p.Bounds)).ToArray();
    var effective = arrangements.Single(a => Shape(a) == Shape(batch.Layout with { Points = plan.Select(p => p.Point).ToArray() }));
    Require(SiteInventory.TryRestore(effective, owner.RunId, 1, saved, saved.Reverse().ToArray(),
        new HashSet<string>(), edges, 0, crowded, out _));
    foreach (int mirror in new[] { 1, -1 })
    {
        B.Span Orient(float left, float right) => mirror == 1 ? new(left, right) : new(-right, -left);
        // Exactly one short and one long gap. Only a split with the long site on the right fits.
        B.Span[] split = [Orient(-270, -27.1f), Orient(32.7f, 270)];
        Require(batch.TryPlan(edges, 0, split, [], sites, out var two));
        Require(two.Single(p => p.Point.Item.Id == "extras.thor").Bounds.Left * mirror > 0 &&
            two.Single(p => p.Point.Item.Id == "extras.ra").Bounds.Left * mirror < 0);
        // Two separate gaps on one side, only one viable order.
        B.Span[] ordered = [Orient(-270, 0), Orient(32.7f, 45), Orient(50.55f, 270)];
        Require(batch.TryPlan(edges, 0, ordered, [], sites, out var orderedPair));
        Require(orderedPair[0].Point.Item.Id == "extras.thor" && orderedPair[1].Point.Item.Id == "extras.ra");
        B.Span[] tooSmall = [Orient(-270, -27.1f), Orient(32.5f, 270)];
        Require(!batch.TryPlan(edges, 0, tooSmall, [], sites, out var none) && none.Length == 0);
    }
    Require(batch.TryPlan(edges, 0, [], [], sites, out var native) &&
        B.TryPlan(batch.Layout, edges, 0, [], sites, out var original) && native.SequenceEqual(original));
    foreach (var p in native)
    {
        var size = (B.Pending)sites[p.Point.Id];
        Require(FiveIslandArtifactsPlan.Contains(p.Bounds, new(p.Bounds.Left + .001f, size.Width - .003f)));
        Require(!FiveIslandArtifactsPlan.Contains(p.Bounds, new(p.Bounds.Left - .001f, size.Width)));
        Require(!FiveIslandArtifactsPlan.Contains(p.Bounds, new(p.Bounds.Left, size.Width + .001f)));
        Require(!FiveIslandArtifactsPlan.Contains(p.Bounds, new(float.NaN, size.Width)));
    }
}
#endif
bool Eligible(V v, int slot = 0, int? challenge = 0, bool restore = false, bool sailing = false, int writes = 0,
    bool accepted = true, bool local = true, int expected = 1, int actual = 1, V.Context? other = null) =>
    Reserve.Eligible(v, other ?? owner, slot, challenge, restore, sailing, writes, accepted, local, expected, actual);
Require(Eligible(initial));
Require(!Eligible(initial, slot: 1) && !Eligible(initial, slot: -1));
Require(!Eligible(initial, challenge: 1) && !Eligible(initial, challenge: null));
Require(!Eligible(initial, restore: true) && !Eligible(initial, sailing: true));
Require(!Eligible(initial, writes: 1) && !Eligible(initial, accepted: false));
Require(!Eligible(initial, local: false) && !Eligible(initial, expected: 0, actual: 0) && !Eligible(initial, actual: 2));
Require(!Eligible(initial, other: owner with { UiSlot = 2 }) && !Eligible(initial, other: owner with { RunId = Guid.NewGuid() }));
var third = initial.Sail(owner, 1, 3, true, V.Outcome.Arrived);
Require(!Eligible(third) && !Eligible(third.Sail(owner, 3, 1, true, V.Outcome.Arrived)));
Require(!Eligible(opened) && !Eligible(initial.ObserveIsland(owner, 1, "restored", false)));
foreach (var field in new[] { "scatterTree", "scatterShrub", "scatterTreeBG", "scatterMoss", "scatterRoots" })
    Require(Reserve.Vegetation(field));
foreach (var field in new[] { "scatterWall", "scatterFarmhouse", "scatterTower", "scatterWaterStatue",
    "scatterEggMound", "scatterBackdropNear", "noGround", "scatterTreeExtra", "", null })
    Require(!Reserve.Vegetation(field));
foreach (int width in new[] { 1, 2, 4, 8, 12, 16 })
{
    var cells = Enumerable.Range(0, 512 / width).Select(i =>
        new Reserve.Ground(i + 1, new(i * width - 256, (i + 1) * width - 256), i % 29 != 0)).ToArray();
    var before = cells.ToArray();
    B.Span[] occupied = [new(-142, -118), new(-88, -64), new(26, 51), new(105, 129)];
    Require(Reserve.TryReserve(cells, 0, occupied, out var reserved));
    Require(Reserve.TryReserve(cells.Reverse().ToArray(), 0, occupied.Reverse().ToArray(), out var again) &&
        reserved.SetEquals(again) && cells.SequenceEqual(before));
    var selected = cells.Where(g => reserved.Contains(g.Tile)).ToArray();
    Require(selected.Length == reserved.Count && selected.Length * width is >= 32 and <= 96);
    Require(selected.All(g => g.Available && (g.Range.Right <= -22 || g.Range.Left >= 22) &&
        g.Range.Left >= cells[0].Range.Left + 16 && g.Range.Right <= cells[^1].Range.Right - 16 &&
        !occupied.Any(o => g.Range.Left < o.Right + .5f && g.Range.Right > o.Left - .5f)));
    var batch = new FiveIslandArtifactsPlan(initial);
#if RA_SITE_DRILL
    Require(selected.Length * width is >= 36 and <= 96);
    var sites = NativeSizes(batch);
#else
    var sites = batch.Layout.Points.ToDictionary(p => p.Id, p => (B.Site)FiveIslandArtifactsPlan.Reserve(
        p.Item.Id == "extras.ra" ? new(-1.75f, 4.47f) : new(-5f, 10.09f)));
#endif
    // All unreserved cells contain dense forest. Adjacent objects extend inward 1.2 units.
    var forest = cells.Where(c => !reserved.Contains(c.Tile))
        .Select(c => new B.Span(c.Range.Left - 1.2f, c.Range.Right + 1.2f)).Concat(occupied).ToArray();
    Require(batch.TryPlan(new(cells[0].Range.Left, cells[^1].Range.Right), 0, forest, [], sites, out var pair));
    Require(pair.Length == batch.Layout.Points.Length && pair.All(p => !forest.Any(o =>
        p.Bounds.Left < o.Right + .5f && p.Bounds.Right > o.Left - .5f)));
    Require(!Reserve.TryReserve(cells, 0, [new(-900, 900)], out var empty) && empty.Count == 0);
    Require(!Reserve.TryReserve(cells, float.NaN, occupied, out _));
    Require(!Reserve.TryReserve(cells, 0, [new(float.NaN, 0)], out _));
    Require(!Reserve.TryReserve(cells.Select(c => c with { Available = false }).ToArray(), 0, [], out _));
    Require(!Reserve.TryReserve(cells.Select(c => c with { Tile = 1 }).ToArray(), 0, [], out _));
    Require(!Reserve.TryReserve(cells.Select(c => c with { Range = new(80, 88) }).ToArray(), 0, [], out _));
    Require(!Reserve.TryReserve(cells.Where((_, i) => i % 2 == 0).ToArray(), 0, [], out _));
    var layered = cells.Append(new Reserve.Ground(999, new(-120, -30), true))
        .Append(new Reserve.Ground(1000, new(80, 86), false)).ToArray();
    Require(Reserve.TryReserve(layered, 0, occupied, out var free));
    Require(layered.Where(t => free.Contains(t.Tile)).All(t =>
        layered.All(l => t.Tile == l.Tile || t.Range.Left >= l.Range.Right || t.Range.Right <= l.Range.Left)));
    Require(Reserve.TryReserve(layered.Reverse().ToArray(), 0, occupied, out var reversed) && free.SetEquals(reversed));
}
#if RA_SITE_DRILL
// Three isolated wide tiles must fit all five objects without consuming the gaps.
Reserve.Ground[] wide = [new(1, new(-150, -130), false), new(2, new(-110, -90), true),
    new(3, new(-62, -42), true), new(4, new(40, 60), true), new(5, new(130, 150), false)];
Require(Reserve.TryReserve(wide, 0, [], out var three) && three.SetEquals(new IntPtr[] { 2, 3, 4 }));
Require(Reserve.TryReserve(wide, 0, [new(-61, -59)], out var two) && two.SetEquals(new IntPtr[] { 2, 4 }));
Require(!Reserve.TryReserve(wide, 0, [new(-61, -59), new(41, 43)], out var noRoom) && noRoom.Count == 0);
var dense = new FiveIslandArtifactsPlan(initial);
Require(dense.TryPlan(new(-150, 150), 0, [new(-150, -108.8f), new(-91.2f, 41.2f),
    new(58.8f, 150)], [], NativeSizes(dense), out var divided) && divided.Length == 5);
Require(dense.TryPlan(new(-150, 150), 0, [new(-150, -108.8f), new(-91.2f, -60.8f),
    new(-43.2f, 41.2f), new(58.8f, 150)], [], Measured(dense), out var five) && five.Length == 5);
// Model the failed 548-unit trial. The original obstacle positions were not logged.
// Leave only a 32-unit opening to the left after imported trees and collision padding.
var strip = Enumerable.Range(0, 137).Select(i => new Reserve.Ground(i + 1,
    new(-274 + 4 * i, -270 + 4 * i), true)).ToArray();
B.Span[] blocked = [new(-274, -155), new(-105, 274)];
Require(Reserve.TryReserve(strip, 0, blocked, out var cleared));
var leftOnly = strip.Where(cell => cleared.Contains(cell.Tile)).ToArray();
Require(leftOnly.Length == 12 && leftOnly.All(c => c.Range.Left >= -154 && c.Range.Right <= -106));
float leftBoundary = leftOnly.First().Range.Left + 5.5f;
float rightBoundary = leftBoundary + 33;
var forestTrial = Enumerable.Range(0, 695).Select(i => new B.Span(-95 + i * .5f, -94 + i * .5f))
    .Append(new(-274, leftBoundary)).Append(new(rightBoundary, 274)).ToArray();
Require(FiveIslandArtifactsPlan.FreeSpace(new(-274, 274), 0, forestTrial) == " freeLeft=[32.00] freeRight=[]");
Require(!dense.TryPlan(new(-274, 274), 0, forestTrial, [], Measured(dense), out _));
Require(dense.TryPlan(new(-274, 274), 0, forestTrial, [], NativeSizes(dense), out var fit));
Require(fit.Length == 5 && fit.All(p => p.Point.X < 0 && p.Bounds.Left >= leftBoundary + .5f &&
    p.Bounds.Right <= rightBoundary - .5f));
Require(!dense.TryPlan(new(-274, 274), 0, forestTrial.Append(new B.Span(leftBoundary, leftBoundary + 3)).ToArray(),
    [], NativeSizes(dense), out var impossible) && impossible.Length == 0);
// 551-unit, 743-obstacle trial. Preserve two complete openings so one shore
// can be lost to late objects. The exact trial positions were not recorded.
var both = strip.Append(new Reserve.Ground(138, new(274, 277), false))
    .Append(new Reserve.Ground(139, new(270, 272), false))
    .Append(new Reserve.Ground(140, new(-274, -272), false)).ToArray();
Require(Reserve.TryReserve(both, 0, [], out var backups) && backups.Count == 24);
var backupTiles = both.Where(c => backups.Contains(c.Tile)).ToArray();
Require(backupTiles.Count(g => g.Range.Left < 0) >= 11 && backupTiles.Count(g => g.Range.Left > 0) >= 11);
Require(Reserve.TryReserve(both.Reverse().ToArray(), 0, [], out var rerun) && backups.SetEquals(rerun));
foreach (float width in new[] { 2.7f, 3.85f, 4.01f, 4.125f, 5.6f, 7.8f })
{
    var irregular = Enumerable.Range(0, 100).Select(i =>
        new Reserve.Ground(i + 1, new((i - 50) * width, (i - 49) * width), true)).ToArray();
    Require(Reserve.TryReserve(irregular, 0, [], out var reserved));
    double used = irregular.Where(g => reserved.Contains(g.Tile))
        .Sum(g => (double)g.Range.Right - g.Range.Left);
    Require(used is > 84 and <= 96);
}
foreach (int side in new[] { -1, 1 })
{
    var occupiedShore = side == -1 ? new B.Span(-274, 0) : new B.Span(0, 277);
    var clutter = strip.Where(c => !backups.Contains(c.Tile))
        .Select(c => new B.Span(c.Range.Left - 4.5f, c.Range.Right + 4.5f)).Append(occupiedShore).ToList();
    while (clutter.Count < 743) clutter.Add(occupiedShore);
    Require(dense.TryPlan(new(-274, 277), 0, clutter.ToArray(), [], NativeSizes(dense), out var survives));
    Require(survives.Length == 5 && survives.All(p => Math.Sign(p.Anchor) != side));
}
#endif
Console.WriteLine($"PASS {checks} checks, artifact sites, scatter reservations, two routes, ownership, portal bounds and rejected batches");
