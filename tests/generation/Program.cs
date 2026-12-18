using KingdomThreeIslands.Adapters;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using G = LevelBlockGroup;
using Object = UnityEngine.Object;

int checks = 0;
void Require(bool ok)
{
    checks++;
    if (!ok) throw new InvalidOperationException($"Failed check {checks}");
}

static G Start(int n) => n switch { 1 => G.StartingAreaMovedCutTreeTutorial, 2 or 3 => G.StartingAreaWide, _ => G.StartingAreaTight };
static G Player(int n) => n == 1 ? G.PlayerSpawnTitle : G.PlayerSpawn;
static IntRange Exact(int n) => new() { min = n, max = n };
static LevelConfig Original(int n)
{
    var source = new LevelConfig { islandMonumentID = n - 1, gemCount = n switch { 1 => 0, 2 => 8, _ => 10 },
        minLevelWidth = 450 + n, _counts = new() };
    foreach (var group in Enum.GetValues<G>())
    {
        var value = group == Start(n) || group == Player(n) ? Exact(1) : group switch {
            G.Forest => new IntRange { min = 0, max = 9999 }, G.GemChest => Exact(n == 1 ? 0 : 3),
            G.Boat => Exact(n == 1 ? 1 : 0), G.EndLeft or G.EndRight or G.Cliff or G.Beach => Exact(1),
            G.BeggarCamp => Exact(n < 3 ? 2 : 3), G.HermitHouseBallista or G.SteedMeadow => Exact(1),
            G.Chest => Exact(3), _ => Exact(0)
        };
        source.groupCounts.Add(new() { group = group, count = value });
        source._counts.Add((int)group, value);
    }
    return source;
}

static LevelLayout Layout(int n, LevelConfig c)
{
    var result = new LevelLayout();
    foreach (var entry in c.groupCounts)
    {
        G group = entry.group;
        if (group is G.Statues or G.Steeds or G.Hermits) continue;
        var family = group switch {
            G.StatueArcher or G.StatueWorker or G.StatueFarmer or G.StatueKnight => G.Statues,
            G.SteedGriffin or G.SteedSwamp => G.Steeds,
            G.HermitHouseHorsekeeper or G.HermitHouseBallista or G.HermitHouseBaker or
                G.HermitHouseKnight or G.HermitHouseHorn => G.Hermits,
            _ => G.None
        };
        bool start = group == Start(n);
        var block = new LevelBlock(group, family, G.None,
            group == G.BeggarCamp || start && n <= 3 ? 1 : 0, group == G.Merchant || start && n == 1 ? 1 : 0);
        for (int i = 0; i < entry.count.min; i++)
            result.layout.Add(new(block, start ? 0 : group == G.Portal ? (i % 2 == 0 ? -1 : 1) * (200 + i) : 1 + result.layout.Count));
    }
    return result;
}

var holder = BiomeHolder.inst;
holder.configs = Enumerable.Range(1, 5).Select(Original).ToArray();
var level = Managers._Inst._level;
var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, long.MinValue, "baseline");
var start = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
foreach (var order in new[] { new[] { 1, 2, 3, 4, 5 }, new[] { 1, 3, 2, 4, 5 } })
{
    var game = start;
    foreach (int n in order)
    {
        if (n != 1) game = game.Sail(owner, game.Current, n, true, V.Outcome.Arrived);
        var source = holder.configs[n - 1];
        var before = source.groupCounts.Select(e => (e.group, e.count)).ToArray();
        var config = source;
        using var attempt = new FiveIslandGeneration(game, () => true);
        Require(attempt.TryPrepare(level, ref config));
        Require(source != config && !attempt.TryPrepare(level, ref config) && !attempt.Accepted);
        Require(config.minLevelWidth == source.minLevelWidth + 48 * attempt.Deferred.Count &&
            source.minLevelWidth == 450 + n && config.gemCount == source.gemCount + new[] { 3, 3, 4, 4, 5 }[n-1]);
        Require(attempt.Deferred.Count == new[] { 2, 4, 4, 3, 2 }[n-1]);
        void Count(G group, int count) => Require(config.GetCount(group).Equals(Exact(count)) &&
            config.groupCounts.Single(e => e.group == group).count.Equals(Exact(count)));
        Count(G.BeggarCamp, n <= 3 ? 2 : 3);
        Count(G.Clearing, attempt.Deferred.Count);
        Require(config.GetCount(G.Forest).Equals(source.GetCount(G.Forest)));
        Count(G.Merchant, n == 2 ? 1 : 0);
        Count(G.GemChest, n == 1 ? 1 : 4);
        Count(G.SteedGriffin, n == 1 ? 1 : 0);
        Count(G.SteedSwamp, n == 2 ? 1 : 0);
        Count(G.SteedMeadow, 0);
        Count(G.Statues, n == 5 ? 0 : 1);
        Count(G.Hermits, 1);
        Count(new[] { G.HermitHouseHorsekeeper, G.HermitHouseBallista, G.HermitHouseBaker,
            G.HermitHouseKnight, G.HermitHouseHorn }[n-1], 1);
        Count(G.Portal, new[] { 0, 2, 4, 6, 6 }[n-1]);
        Count(G.Quarry, game.VisitedCount == 2 ? 1 : 0);
        Count(G.Mine, game.VisitedCount == 4 ? 1 : 0);
        foreach (var group in new[] { G.Forest, G.Chest, Start(n), Player(n), G.Boat })
            Require(source.GetCount(group).Equals(config.GetCount(group)));
        Require(attempt.CheckLayout(Layout(n, config), config) && attempt.Accepted);
        attempt.Dispose();
        Require(before.SequenceEqual(source.groupCounts.Select(e => (e.group, e.count))) &&
            before.All(p => source.GetCount(p.group).Equals(p.count)) && source.gemCount < config.gemCount);
    }
}

void Reject(V game, Func<bool> verified, int land = 0)
{
    using var attempt = new FiveIslandGeneration(game, verified);
    var config = holder.configs[land];
    Require(!attempt.TryPrepare(level, ref config) && config == holder.configs[land] && !attempt.Accepted);
}
Reject(start, () => false);
Reject(start, () => throw new InvalidOperationException());
int calls = 0;
Reject(start, () => ++calls == 1);
Reject(start, () => true, 1);
var second = start.Sail(owner, 1, 2, true, V.Outcome.Arrived);
Reject(second.Sail(owner, 2, 1, true, V.Outcome.Arrived), () => true);
Reject(start.ObserveIsland(owner, 1, "existing", false), () => true);
Reject(start.ObserveMap(owner, 1, KingdomThreeIslands.Models.FiveIslandLayout.Site.Mount), () => true);
var opened = start;
V.OpenBonus(ref opened, owner, 1);
Reject(opened, () => true);
holder.BiomeIndex++;
Reject(start, () => true);
holder.BiomeIndex--;
holder.overrideLevelConfig = holder.configs[1];
Reject(start, () => true);
holder.overrideLevelConfig = holder.configs[0];
Reject(second, () => true);
using (var attempt = new FiveIslandGeneration(start, () => true))
{
    var config = holder.configs[0];
    Require(attempt.TryPrepare(level, ref config));
    holder.overrideLevelConfig = null;
    Require(!attempt.CheckLayout(Layout(1, config), config));
}
holder.overrideLevelConfig = null;
holder.configs[0].sharedBlocksConfigs = [new object()];
Reject(start, () => true);
holder.configs[0].sharedBlocksConfigs = [];
holder.configs[0].groupCounts.Add(new() { group = G.GemChest });
Reject(start, () => true);
holder.configs[0] = Original(1);

foreach (var group in new[] { G.GemChest, G.BeggarCamp, G.PlayerSpawn, G.StartingAreaWide, G.Portal, G.HermitHouseBallista, G.Chest })
{
    using var attempt = new FiveIslandGeneration(second, () => true);
    var config = holder.configs[1];
    Require(attempt.TryPrepare(level, ref config));
    var layout = Layout(2, config);
    int at = layout.layout.FindIndex(p => p.block.groupOne == group);
    if (group == G.Portal) layout.layout[at] = layout.layout[at] with { position = 200 };
    else if (group == G.Chest) layout.layout[at] = layout.layout[at] with { position = 210 };
    else layout.layout.RemoveAt(at);
    Require(!attempt.CheckLayout(layout, config) && !attempt.Accepted && !attempt.CheckLayout(Layout(2, config), config));
}
using (var attempt = new FiveIslandGeneration(start, () => true))
{
    var config = holder.configs[0];
    Require(attempt.TryPrepare(level, ref config));
    var layout = Layout(1, config);
    Require(attempt.CheckLayout(layout, config));
    Require(!attempt.CheckLayout(layout, config) && !attempt.Accepted);
}
using (var attempt = new FiveIslandGeneration(start, () => ++calls < 4))
{
    calls = 0;
    var config = holder.configs[0];
    Require(attempt.TryPrepare(level, ref config));
    Require(!attempt.CheckLayout(Layout(1, config), config) && !attempt.Accepted);
}
Require(Object.Created > 0 && Object.Created == Object.Destroyed);
Console.WriteLine($"PASS {checks} checks, both first-visit routes, native counts, detached configuration and cleanup");
