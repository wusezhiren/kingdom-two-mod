using UnityEngine;
using W = KingdomThreeIslands.Adapters.FiveIslandWaves;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using QueueList = Il2CppSystem.Collections.Generic.List<EnemyBlueprint>;

int checks = 0;
void Require(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!ok) throw new InvalidOperationException($"Failed {checks} at {line}");
    checks++;
}
var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 987, "selected");
var first = V.Start(owner, 1, new(V.Technology.Wood, "selected"));
var second = first.Sail(owner, 1, 3, true, V.Outcome.Arrived);
var third = second.Sail(owner, 3, 2, true, V.Outcome.Arrived);
var fourth = third.Sail(owner, 2, 4, true, V.Outcome.Arrived);
var fifth = fourth.Sail(owner, 4, 5, true, V.Outcome.Arrived);
var back = fifth.Sail(owner, 5, 3, true, V.Outcome.Arrived);
bool valid = true;
var manager = new EnemyManager();
var world = new Managers();
var left = new Portal();
var right = new Portal();
var wave = new Wave();
var messages = new List<string>();
W Reset(V v, WaveType kind = WaveType.Regular)
{
    valid = true;
    NetworkBigBoss.IsOnline = NetworkBigBoss.IsClientPresent = false;
    world = Managers._Inst = new();
    manager = world.enemies;
    manager.lurkerPrefab = manager.resolved = new() { _type = EnemyType.Lurker };
    manager.resolved.gameObject.scene = new(0);
    world.game.currentLand = v.Current - 1;
    world.kingdom._portals.Add(left = new());
    world.kingdom._portals.Add(right = new());
    left.transform.position.x = -120;
    right.transform.position.x = 135;
    wave = new() { type = kind };
    messages.Clear();
    Time.frameCount++;
    BiomeHolder.inst = new();
    IslandSaveData.poppingObjectsToScene = IslandSaveData.isSavingGame = false;
    IslandSaveData._currentlySavingIsland = null;
    Level.isGenerating = false;
    ProgramDirector.reloadingAfterLoadFailure = false;
    var session = new W(v, () => valid, messages.Add);
    Require(session.Activate() && !session.Activate());
    return session;
}
QueueList Fill(Portal portal, int ordinary, uint id)
{
    var items = new QueueList(ordinary + 2);
    for (int i = 0; i < ordinary; i++)
        items.Add(new(i % 2 == 0 ? EnemyType.TrollWeak : EnemyType.TrollMedium, id)
            { waveType = wave.type, trollRetreatAtDawn = i % 2 == 0 });
    items.Add(new(EnemyType.Boss, id) { waveType = wave.type });
    items.Add(new(EnemyType.ToughTroll, id) { waveType = wave.type });
    return portal._spawnQueue = items;
}
void Dispatch(Action submit, bool success = true)
{
    W.Begin(manager, wave, out var state);
    try
    {
        submit();
        W.End(manager, wave, success, state);
    }
    finally { W.Release(state); }
}
foreach (var (v, add) in new[] { (first, 4), (second, 7), (third, 10), (fourth, 13), (fifth, 16), (back, 7) })
foreach (var kind in new[] { WaveType.Regular, WaveType.BossWave, WaveType.Retaliation })
foreach (uint id in new uint[] { 0, 1, uint.MaxValue })
{
    using var session = Reset(v, kind);
    QueueList a = new(0), b = new(0);
    Dispatch(() => { a = Fill(left, 10, id); b = Fill(right, 10, id); });
    Require(session.Expanded == 1);
    int leftExtra = (add + (id % 2 == 0 ? 1 : 0)) / 2;
    foreach (var (portal, native, extra) in new[] { (left, a, leftExtra), (right, b, add - leftExtra) })
    {
        var output = portal._spawnQueue;
        Require(native.Count == 12 && output.Take(12).SequenceEqual(native) && output.Count == 12 + extra);
        Require(output.Count(e => e.type == EnemyType.Lurker) == (v.At(v.Current).Mixed ? 1 : 0));
        Require(output.Count(e => e.type == EnemyType.Boss) == 1 && output.Count(e => e.type == EnemyType.ToughTroll) == 1);
        Require(output.All(e => e.waveID == id && e.waveType == kind));
        Require(output.Skip(12).Select(e => e.trollRetreatAtDawn).SequenceEqual(native.Take(extra).Select(e => e.trollRetreatAtDawn)));
    }
    left._spawnQueue.Clear();
    right._spawnQueue.Clear();
    Dispatch(() => Fill(left, 10, id));
    Require(session.Expanded == 1 && left._spawnQueue.Count == 12);
}
foreach (var kind in new[] { WaveType.Recovery, WaveType.PortalDefence, WaveType.PortalProximity, WaveType.EventWave, WaveType.None })
{
    using var session = Reset(first, kind);
    Dispatch(() => Fill(left, 10, 1));
    Require(session.Expanded == 0 && left._spawnQueue.Count == 12);
}
foreach (Action mutate in new Action[] {
    () => valid = false, () => IslandSaveData.isSavingGame = true,
    () => IslandSaveData._currentlySavingIsland = new(), () => IslandSaveData.poppingObjectsToScene = true,
    () => ProgramDirector.reloadingAfterLoadFailure = true, () => world.game.currentLand++,
    () => NetworkBigBoss.IsOnline = true, () => NetworkBigBoss.IsClientPresent = true,
    () => world.kingdom.playerOne.hasLocalAuthority = false,
    () => world._level = new(), () => world.enemies = new(), () => world.kingdom = new(),
    () => Level.isGenerating = true, () => BiomeHolder.inst.BiomeIndex++, () => Time.frameCount++,
    () => wave.type = WaveType.EventWave, () => left._spawnQueue[2].waveID++,
    () => left._spawnQueue[2].waveType = WaveType.None, () => left.transform.position.x = 0,
    () => left.isActiveAndEnabled = false, () => left.gameObject.scene = new(4),
    () => left.transform.position.x = float.NaN, () => world.kingdom._portals.Remove(right),
    () => Dispatch(() => Fill(right, 10, 2))
})
{
    using var session = Reset(first);
    Dispatch(() => { Fill(left, 10, 1); mutate(); });
    Require(session.Expanded == 0 && left._spawnQueue.Count == 12);
}
foreach (Action before in new Action[] {
    () => world.tutorial.TutorialsEnabled = true, () => manager.isEndlessNight = true,
    () => manager.debugWave = wave, () => Fill(left, 1, 22)
})
{
    using var session = Reset(first);
    before();
    Dispatch(() => Fill(left, 10, 1));
    Require(session.Expanded == 0 && left._spawnQueue.Count == 12);
}
foreach (Action unavailable in new Action[] {
    () => manager.lurkerPrefab = null, () => manager.resolved = null,
    () => manager.lurkerPrefab!.gameObject.scene = new(1), () => manager.lurkerPrefab!._type = EnemyType.Knight,
    () => manager.lurkerPrefab!.lurker = null
})
{
    using var session = Reset(third);
    unavailable();
    Dispatch(() => { Fill(left, 0, 2); Fill(right, 10, 2); });
    Require(session.Expanded == 1 && left._spawnQueue.Count == 2 && right._spawnQueue.Count == 17);
    Require(right._spawnQueue.All(e => e.type != EnemyType.Lurker));
}
using (var session = Reset(first))
{
    Dispatch(() => Fill(left, 10, 1), false);
    Require(session.Expanded == 0 && left._spawnQueue.Count == 12);
    left._spawnQueue.Clear();
    Dispatch(() => { Fill(left, 10, 2); Fill(right, 10, 2); right.Fail = true; });
    Require(session.Expanded == 0 && left._spawnQueue.Count == 12 && right._spawnQueue.Count == 12);
    left._spawnQueue.Clear();
    right._spawnQueue.Clear();
    right.Fail = false;
    Dispatch(() => { Fill(left, 10, 3); Fill(right, 10, 3); right.Ignore = true; });
    Require(session.Expanded == 0 && left._spawnQueue.Count == 12 && right._spawnQueue.Count == 12);
}
using (var session = Reset(first))
{
    Dispatch(() => { Fill(left, 0, 3); Fill(right, 0, 3); });
    Require(session.Expanded == 0 && left._spawnQueue.Count == 2 && right._spawnQueue.Count == 2);
    session.Dispose();
    Dispatch(() => Fill(left, 10, 2));
    Require(!session.Activate() && left._spawnQueue.Count == 12);
}
Console.WriteLine($"{checks} runtime wave checks passed");
