using static KingdomThreeIslands.Models.FiveIslandVoyage;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Layout = KingdomThreeIslands.Models.FiveIslandLayout;
using Budget = KingdomThreeIslands.Models.FiveIslandWaveBudget;
using Window = KingdomThreeIslands.Models.FiveIslandWaveBudget.Window;
using KingdomThreeIslands.Presenters;

int checks = 0;
void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
    checks++;
}
void Reject<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { checks++; return; }
    throw new Exception($"Expected {typeof(T).Name}: {action.Method.Name}");
}

var owner = new Context(ModeId, Guid.NewGuid(), 1, 12345, "synthetic-baseline");
var p = new Progress(Technology.Wood, owner.CursedBaseline);
var start = Start(owner, 1, p);
var initial = start.Capture();
LayoutBaseline.Verify(owner, p);
TerrainTests.Run(start);
BackfillTests.Run(start, owner);
var timed = start.SailAt(owner, 1, 2, true, Outcome.Arrived, 10, 11, out var firstInterval);
Check(firstInterval == null, "no first visit decay");
foreach (var outcome in new[] { Outcome.Cancelled, Outcome.Failed, Outcome.Unknown })
    Reject<InvalidOperationException>(() => timed.SailAt(owner, 2, 1, true, outcome, 19, 20, out _));
foreach (double invalid in new[] { 10.5, double.PositiveInfinity, double.NaN, -1 })
{
    Reject<ArgumentOutOfRangeException>(() => timed.SailAt(owner, 2, 1, true, Outcome.Arrived, invalid, 30, out _));
    Reject<ArgumentOutOfRangeException>(() => timed.SailAt(owner, 2, 1, true, Outcome.Arrived, 20, invalid, out _));
}
Reject<InvalidOperationException>(() => timed.Sail(owner, 2, 1, true, Outcome.Arrived));
foreach (var (index, value) in new (int, double?)[] { (0, null), (0, 12), (0, -1), (0, double.NaN), (1, 0), (2, 0) })
{
    var invalid = timed.Capture();
    invalid.Islands[index] = invalid.Islands[index] with { AwaySince = value };
    Reject<ArgumentException>(() => Restore(owner, invalid));
}
Check(timed.At(1).AwaySince == 10 && timed.Current == 2 && timed.ArrivalDay == 11, "invalid trips preserve clock");
V Go(V game, int to) => game.Sail(owner, game.Current, to, true, Outcome.Arrived);
foreach (var other in new[] {
    owner with { Mode = "classic" }, owner with { Mode = "vanilla" },
    owner with { Mode = "challenge" }, owner with { Mode = "DLC" },
    owner with { Mode = "" }, owner with { RunId = Guid.Empty },
    owner with { UiSlot = 0 }, owner with { UiSlot = 2 }, owner with { CursedBaseline = "" }, null!
})
{
    Reject<ArgumentException>(() => Start(other, 1, p));
    Reject<ArgumentException>(() => Restore(other, initial with { Owner = other }));
    Reject<ArgumentException>(() => start.Sail(other, 1, 2, true, Outcome.Arrived));
    Reject<ArgumentException>(() => start.Settle(other, CampaignVerdict.Completed));
}
foreach (var switched in new[] { owner with { RunId = Guid.NewGuid() }, owner with { Seed = 987 },
    owner with { CursedBaseline = "other" } })
{
    Reject<ArgumentException>(() => Restore(switched, initial));
    Reject<ArgumentException>(() => start.ObserveIsland(switched, 1, "foreign", true));
}
foreach (var n in new[] { -1, 0, 6, int.MaxValue })
{
    Reject<ArgumentOutOfRangeException>(() => Start(owner, n, p));
    Reject<ArgumentOutOfRangeException>(() => Restore(owner, initial with { Current = n }));
    Reject<ArgumentOutOfRangeException>(() => Go(start, n));
    Reject<ArgumentOutOfRangeException>(() => start.Sail(owner, n, 2, true, Outcome.Arrived));
    Reject<ArgumentOutOfRangeException>(() => start.At(n));
}
var wrong = p with { DifficultyRules = "different" };
Reject<ArgumentException>(() => Start(owner, 1, wrong));
Reject<ArgumentException>(() => Start(owner, 4, p));
Reject<ArgumentException>(() => Restore(owner, initial with { Progress = wrong }));
Reject<ArgumentException>(() => Restore(owner, initial with { Current = 4 }));
Reject<ArgumentException>(() => Restore(owner, initial with { Islands = initial.Islands[..3] }));
Reject<ArgumentException>(() => Restore(owner, initial with { Verdict = CampaignVerdict.Unknown }));
Reject<ArgumentException>(() => Restore(owner, initial with { Verdict = CampaignVerdict.Completed }));
Reject<ArgumentException>(() => Restore(owner, initial with { Progress = p with { Purchased = Technology.Iron } }));
foreach (var visits in new[] { "12020", "12200", "10040", "13000", "12305", "12354", "21345", "00000" })
    Reject<ArgumentException>(() => Restore(owner, initial with {
        Islands = visits.Select(c => new Island(c - '0', false, "")).ToArray() }));
foreach (var result in new[] { Outcome.Unknown, Outcome.Failed, Outcome.Cancelled, (Outcome)99 })
    Reject<InvalidOperationException>(() => start.Sail(owner, 1, 2, true, result));
foreach (bool? route in new bool?[] { false, null })
    Reject<InvalidOperationException>(() => start.Sail(owner, 1, 2, route, Outcome.Arrived));
foreach (int n in new[] { 1, 4, 5 }) Reject<InvalidOperationException>(() => Go(start, n));
Reject<InvalidOperationException>(() => start.Sail(owner, 3, 2, true, Outcome.Arrived));
Check(start.Current == 1 && start.VisitedCount == 1 && start.Capture().Islands.SequenceEqual(initial.Islands), "atomic rejection");

foreach (int second in new[] { 2, 3 })
{
    int third = 5 - second;
    int[] order = { 1, second, third, 4, 5 };
    var game = Go(start, second);
    Reject<InvalidOperationException>(() => Go(game, 4));
    game = Go(game, 1);
    Check(game.VisitedCount == 2 && game.FurthestUnlocked == 3, "return does not open 4");
    Reject<InvalidOperationException>(() => game.RecordPurchase(owner, Technology.Stone));
    game = Go(game, third);
    Check(game.CanSail(4) && !game.CanSail(5), "4 only");
    Reject<InvalidOperationException>(() => Go(game, 5));
    game = Go(game, 4);
    Check(game.CanSail(5) && game.Capture().Progress.Purchased == Technology.Wood, "no payment gate");
    Reject<InvalidOperationException>(() => game.RecordPurchase(owner, Technology.Iron));
    game = Go(game, second).RecordPurchase(owner, Technology.Stone);
    Reject<InvalidOperationException>(() => game.RecordPurchase(owner, Technology.Stone));
    game = Go(Restore(owner, game.Capture()), 4).RecordPurchase(owner, Technology.Iron);
    game = Go(Go(game, 1), 5);
    Check(!game.ReadyToSettle && !game.Completed, "arrival is not victory");
    Reject<InvalidOperationException>(() => game.Settle(owner, CampaignVerdict.Completed));
    foreach (var last in order)
    {
        var run = game;
        foreach (int i in order.Reverse().Where(i => i != last).Append(last))
        {
            if (run.Current != i) run = Go(run, i);
            Check(!run.ReadyToSettle, "no early finish");
            run = run.ObserveIsland(owner, i, "cleared", true).ObserveIsland(owner, i, "saved", false);
            var snapshot = run.Capture();
            run = Restore(owner, snapshot);
            snapshot.Islands[0] = new Island(0, false, "tampered");
            Check(run.At(i).ObjectiveMet && run.At(i).State == "saved" && run.VisitedCount == 5, "persistent clear");
            Check(run.Capture().Progress.Purchased == Technology.Iron, "purchase persists");
            int rank = Array.IndexOf(order, i) + 1;
            Check(run.At(i).FirstVisit == rank && run.At(i).Mixed == (rank >= 3), "mixed from third");
            Check(run.At(i).OrdinaryPercent == new[] { 120, 135, 150, 165, 180 }[rank - 1], "wave multiplier");
            Check(run.At(i).Facility == (i == second ? Technology.Stone : i == 4 ? Technology.Iron : (Technology?)null), "facility");
        }
        Check(run.ReadyToSettle && !run.Completed, "last cave");
        Reject<InvalidOperationException>(() => run.Settle(owner, CampaignVerdict.Unknown));
        Reject<InvalidOperationException>(() => run.Settle(owner, CampaignVerdict.Continuing));
        var finished = Restore(owner, run.Settle(owner, CampaignVerdict.Completed).Capture());
        Check(finished.Completed && !finished.ReadyToSettle, "completion persists");
        Reject<InvalidOperationException>(() => finished.Settle(owner, CampaignVerdict.Completed));
    }
}
Check(!Start(owner with { RunId = Guid.NewGuid() }, 1, p).Completed, "new run isolation");
Console.WriteLine($"PASS: {checks} synthetic checks");

var locations = new Dictionary<(int, string), HashSet<int>>();
var inventories = new Dictionary<int, string[]>();
foreach (long seed in Enumerable.Range(-63, 126).Select(i => (long)i).Append(long.MinValue).Append(long.MaxValue))
{
    var context = owner with { Seed = seed, RunId = Guid.NewGuid() };
    var fresh = Start(context, 1, p);
    var run = fresh;
    foreach (int dest in new[] { 3, 1, 2, 4, 5 }) run = run.Sail(context, run.Current, dest, true, Outcome.Arrived);
    for (int i = 1; i <= Count; i++)
    {
        var map = Layout.Generate(run, i);
        var points = map.Points;
        if (i == 2)
        {
            var mounts = points.Where(a => a.Item.Kind == "mount").ToDictionary(a => a.Item.Key);
            Check(mounts.Count == 2 && mounts["CatCart"].Label == "猫车" && mounts["Lizard"].Label == "火蜥蜴", "island 2 mounts");
        }
        var before = Layout.Generate(fresh, i);
        var replay = Layout.Generate(Restore(context, run.Capture()), i);
        Check(map.Radius == replay.Radius && points.SequenceEqual(replay.Points), "same seed replay");
        Check(map.Radius == before.Radius && points.Where(a => a.Item.Kind != "tech").SequenceEqual(before.Points), "tech must not relocate resources");
        Check(points.Count(a => a.Item.Id == "core.stone") == (i == 3 ? 1 : 0) && points.Count(a => a.Item.Id == "core.iron") == (i == 4 ? 1 : 0), "facility placement");
        Check(points.All(a => a.Width > 0 && a.X >= -map.Radius && a.X + a.Width <= map.Radius && (a.X >= 4 || a.X + a.Width <= -4)), "bounds");
        Check(points.Zip(points.Skip(1)).All(pair => pair.First.X + pair.First.Width < pair.Second.X), "spacing");
        Check(points.Count(a => a.Item.Id == "core.camp") == 3 && points.Count(a => a.Item.Id == "core.merchant") == (i <= 2 ? 1 : 0), "camps/trader");
        Check(points.Sum(a => a.Diamonds) == new[] { 3, 3, 4, 4, 5 }[i - 1], "one-off diamond budget");
        int gates = new[] { 0, 1, 2, 3, 3 }[i - 1];
        Check(points.Count(a => a.Id.StartsWith("core.portal:left:") && a.X < 0) == gates && points.Count(a => a.Id.StartsWith("core.portal:right:") && a.X > 0) == gates, "gate sides");
        string[] ids = points.Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        inventories.TryAdd(i, ids);
        Check(ids.Distinct().Count() == ids.Length && ids.SequenceEqual(inventories[i]), "stable inventory");
        foreach (var point in points)
        {
            if (!locations.TryGetValue((i, point.Id), out var xs)) locations[(i, point.Id)] = xs = new();
            xs.Add(point.X);
        }
    }
}
Check(locations.Values.All(xs => xs.Count > 1), "every point moves across seeds");
Console.WriteLine($"PASS: 128 seeds x 5 layouts, {locations.Count} randomized points");
var preview = new FiveIslandRoutePreview(12345);
var original = preview.Lines;
string? islandTwoMounts = null;
for (int step = 0; step < 14; step++)
{
    if (step is 2 or 5 or 7 or 12) Check(preview.Lines[2] == original[2], "same home on return");
    if (step is 3 or 9) Check(preview.Lines[2].Contains("150% · 混编"), "preview mix trigger");
    if (step is 3 or 8)
    {
        islandTwoMounts ??= preview.Lines[3];
        Check(preview.Lines[3] == islandTwoMounts && islandTwoMounts.Contains("猫车") && islandTwoMounts.Contains("火蜥蜴"), "both routes show same mounts and positions");
    }
    preview.Next();
}
Check(preview.Lines.SequenceEqual(original), "preview loop");
Console.WriteLine("PASS: F8 preview route cycle");

var mapStart = FiveIslandRoutePreview.Project(start);
Check(mapStart[0].Current && mapStart[0].Torch && !mapStart[0].Lighthouse, "initial torch");
Check(mapStart[1].CanSail && !mapStart[1].Torch && !mapStart[3].CanSail && !mapStart[4].CanSail, "open vs visited");
Check(mapStart.Select(row => row.Markers.Length).SequenceEqual(new[] { 3, 4, 4, 3, 2 }), "individual map entries");
var partial = Go(start, 2).ObserveMap(owner, 2, Layout.Site.Mount, true);
var home = Restore(owner, Go(partial, 1).Capture());
var islandTwo = FiveIslandRoutePreview.Project(home)[1];
Check(islandTwo.Torch && islandTwo.Lighthouse && islandTwo.CanSail, "lighthouse and return");
Check(islandTwo.Markers.Single(m => m.Lit).Name == "猫车" && !islandTwo.Markers.Single(m => m.Name == "火蜥蜴").Lit, "partial mount progress");
var damaged = Go(home, 2).ObserveMap(owner, 2, Layout.Site.Statue, false);
Check(!damaged.At(2).Lighthouse && damaged.At(2).Visited && damaged.At(2).Unlocked == (Layout.Site.Statue | Layout.Site.Mount), "independent lighthouse loss");
Check(partial.At(2).LighthouseTech == null && FiveIslandRoutePreview.Project(partial)[1].LighthouseLabel == "灯塔",
    "legacy presence does not imply wood");
foreach (var (tier, label) in new[] { (LighthouseTier.Wood, "木灯塔"), (LighthouseTier.Stone, "石灯塔"), (LighthouseTier.Iron, "铁灯塔") })
{
    var built = start.ObserveLighthouse(owner, 1, tier).ObserveMap(owner, 1, Layout.Site.Statue);
    var away = built.SailAt(owner, 1, 2, true, Outcome.Arrived, 10, 10.5, out _);
    Check(FiveIslandRoutePreview.Project(away)[0].LighthouseLabel == label + "?", "away is last known tier");
    Reject<InvalidOperationException>(() => away.ObserveLighthouse(owner, 1, LighthouseTier.None));
    var returned = away.SailAt(owner, 2, 1, true, Outcome.Arrived, 29.75, 30, out var span);
    var pending = Restore(owner, returned.Capture());
    var stale = FiveIslandRoutePreview.Project(pending)[0];
    Check(span?.DaysAway == 20 && !stale.Lighthouse && stale.LighthouseLabel == "待确认", "return requires fresh lighthouse observation");
    foreach (var observed in new[] { tier, LighthouseTier.None })
    {
        var confirmed = pending.ObserveLighthouse(owner, 1, observed);
        var row = FiveIslandRoutePreview.Project(Restore(owner, confirmed.Capture()))[0];
        Check(row.Lighthouse == (observed != LighthouseTier.None) && row.LighthouseLabel == (row.Lighthouse ? label : "灯塔") &&
            row.Torch && row.Markers.Any(m => m.Lit) && !confirmed.At(1).AwaitingLighthouse, "post-decay map and discoveries");
    }
}
Reject<ArgumentException>(() => start.ObserveLighthouse(owner, 1, (LighthouseTier)4));
var wrongTier = start.Capture();
wrongTier.Islands[0] = wrongTier.Islands[0] with { LighthouseTech = LighthouseTier.Iron };
Reject<ArgumentException>(() => Restore(owner, wrongTier));
Console.WriteLine("PASS: wood/stone/iron, stale map, return with surviving or lost lighthouse and independent discoveries");
Reject<InvalidOperationException>(() => home.ObserveMap(owner, 2, Layout.Site.Hermit));
Reject<ArgumentException>(() => partial.ObserveMap(owner, 2, Layout.Site.SecondHermit));
var invalidMap = start.Capture();
invalidMap.Islands[1] = invalidMap.Islands[1] with { Lighthouse = true };
Reject<ArgumentException>(() => Restore(owner, invalidMap));
var expedition = start;
var total = 0;
foreach (int n in new[] { 1, 3, 1, 2, 4, 5, 1, 5 })
{
    if (expedition.Current != n) expedition = Go(expedition, n);
    total += OpenBonus(ref expedition, owner, n);
    expedition = Restore(owner, expedition.Capture());
    Check(OpenBonus(ref expedition, owner, n) == 0, "no repeat after reload");
}
Check(total == 19 && !start.At(1).BonusReleased, "19 diamonds and independent runs");
Reject<InvalidOperationException>(() => OpenBonus(ref expedition, owner, 4));
Console.WriteLine("PASS: map discoveries, independent lighthouse, 19 one-time diamonds");

for (int round = 0; round < 100; round++)
{
    var shared = start;
    Check(!CollectBonus(ref shared, owner, 1, 0), "closed chest");
    var releases = new int[2];
    Parallel.For(0, 2, player => releases[player] = OpenBonus(ref shared, owner, 1));
    Check(releases.Sum() == 3 && releases.Contains(0), "one release for both players");
    var pickups = new bool[2];
    Parallel.For(0, 2, player => pickups[player] = CollectBonus(ref shared, owner, 1, 1));
    Check(pickups[0] != pickups[1], "single winner");
    shared = Restore(owner, Go(Go(shared, 3), 1).Capture());
    Check(shared.PendingDrops(1).SequenceEqual(new[] { 0, 2 }), "remaining drop identity");
    Parallel.For(0, 2, player => pickups[player] = CollectBonus(ref shared, owner, 1, player * 2));
    Check(pickups.All(x => x) && !shared.PendingDrops(1).Any(), "concurrent distinct drops retained");
    Check(!CollectBonus(ref shared, owner, 1, 1), "no repeated pickup");
}
Reject<ArgumentOutOfRangeException>(() => CollectBonus(ref expedition, owner, 5, 5));
Reject<ArgumentException>(() => CollectBonus(ref expedition, owner with { RunId = Guid.NewGuid() }, 5, 1));
var corrupt = start.Capture();
corrupt.Islands[0] = corrupt.Islands[0] with { CollectedMask = 1 };
Reject<ArgumentException>(() => Restore(owner, corrupt));
corrupt.Islands[0] = corrupt.Islands[0] with { BonusReleased = true, CollectedMask = 8 };
Reject<ArgumentException>(() => Restore(owner, corrupt));
Console.WriteLine("PASS: 100 two-player chest and drop races, partial pickup restore and invalid state rejection");

var sample = new Budget.Baseline(owner, 1, Window.Night, 0, 12, 8);
Check(Budget.Calculate(start, sample) == new Budget.Plan(14, 10, false), "first island sample");
Check(original[4].Contains("左12→14  右8→10  合计20→24"), "preview budget");
Reject<ArgumentException>(() => Budget.Calculate(start, sample with { Owner = owner with { CursedBaseline = "wrong" } }));
Reject<ArgumentException>(() => Budget.Calculate(start, sample with { Owner = owner with { RunId = Guid.NewGuid() } }));
Reject<InvalidOperationException>(() => Budget.Calculate(start, sample with { Island = 2 }));
Reject<ArgumentException>(() => Budget.Calculate(start, sample with { Kind = Window.Unknown }));
Reject<ArgumentOutOfRangeException>(() => Budget.Calculate(start, sample with { OrdinaryRight = -1 }));
Reject<ArgumentOutOfRangeException>(() => Budget.Calculate(start, sample with { WaveOrdinal = -1 }));
var thirdIsland = Go(Go(start, 3), 2);
var tie = sample with { Island = 2, OrdinaryLeft = 1, OrdinaryRight = 1 };
Check(Budget.Calculate(thirdIsland, tie) == new Budget.Plan(2, 1, true) &&
      Budget.Calculate(thirdIsland, tie with { WaveOrdinal = 1 }) == new Budget.Plan(1, 2, true), "one extra, alternate tie");
foreach (var kind in new[] { Window.NonCombat, Window.Tutorial })
    Check(Budget.Calculate(thirdIsland, tie with { Kind = kind }) == new Budget.Plan(1, 1, false), "no tutorial or non-combat expansion");
Check(Budget.Calculate(expedition, sample with { Island = 5, OrdinaryLeft = int.MaxValue, OrdinaryRight = int.MaxValue }).Total == 7730941129L,
    "large totals must not wrap or cap");

int waveCases = 0;
foreach (int difficulty in Enumerable.Range(0, 5))
foreach (int second in new[] { 2, 3 })
{
    var campaign = owner with { RunId = Guid.NewGuid(), CursedBaseline = $"test-rules-{difficulty}" };
    var run = Start(campaign, 1, new(Technology.Wood, campaign.CursedBaseline));
    int third = 5 - second;
    foreach (var (island, factor) in new[] { (1, 1.20m), (second, 1.35m), (1, 1.20m), (third, 1.50m),
             (4, 1.65m), (5, 1.80m), (second, 1.35m), (third, 1.50m) })
    {
        if (run.Current != island) run = run.Sail(campaign, run.Current, island, true, Outcome.Arrived);
        var reload = Restore(campaign, run.Capture());
        foreach (var kind in new[] { Window.Night, Window.BloodMoon, Window.Retaliation })
        foreach (var (l, r) in new[] { (0, 0), (0, 1), (1, 0), (1, 1), (12, 8), (difficulty * 11, difficulty * 6), (271, 943) })
        {
            var baseline = new Budget.Baseline(campaign, island, kind, 1, l, r);
            var plan = Budget.Calculate(run, baseline);
            Check(plan.Total == decimal.Round((l + r) * factor, MidpointRounding.AwayFromZero), "round once per event");
            Check(plan.Left >= l && plan.Right >= r && (l != 0 || plan.Left == 0) && (r != 0 || plan.Right == 0), "preserve both sides");
            Check(Math.Abs(plan.Left * (l + r) - plan.Total * l) * 2 <= l + r, "closest proportional allocation");
            Check(plan.AllowMix == (factor >= 1.50m && l + r > 0), "mix uses visited island, not total visits");
            Check(Budget.Calculate(reload, baseline) == plan, "unchanged plan after reload");
            waveCases++;
        }
    }
}
Console.WriteLine($"PASS: {waveCases} synthetic wave budgets, 5 rule sets, both routes, reload and side allocation");
CampaignContentTests.Run(start, owner);
