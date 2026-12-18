using KingdomThreeIslands.Adapters;
using UnityEngine;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Object = UnityEngine.Object;

int checks = 0;
void Require(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!condition) throw new InvalidOperationException($"Check {checks + 1} line {line}");
    checks++;
}

var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 123, "baseline");
var first = V.Start(owner, 1, new(V.Technology.Wood, "baseline"));
var level = new Level();
var source = new LevelConfig();
bool valid = true;
FiveIslandChests Begin(V voyage)
{
    Object.All.Clear();
    valid = true;
    Time.frameCount++;
    Managers._Inst = new() { game = (voyage.Current - 1, false) };
    level = Managers._Inst._level;
    ProgramDirector.state = ProgramDirector.State.BuildingLevel;
    ProgramDirector.reloadingAfterLoadFailure = false;
    IslandSaveData.poppingObjectsToScene = IslandSaveData.isSavingGame = false;
    IslandSaveData._currentlySavingIsland = null;
    BiomeHolder.inst = new();
    int boxes = voyage.Current == 1 ? 0 : 3;
    source = new()
    {
        gemCount = boxes == 0 ? 0 : 8,
        groupCounts = [new() { group = LevelBlockGroup.GemChest, count = (boxes, boxes) }]
    };
    BiomeHolder.inst.levelConfigs[voyage.Current - 1] = source;
    return new(voyage, () => valid);
}
static Chest Add(int amount)
{
    var chest = new Chest(amount);
    Object.All.Add(chest);
    return chest;
}
static void Play()
{
    Time.frameCount++;
    ProgramDirector.state = ProgramDirector.State.RunningGame;
    Managers._Inst.game.InPlayableState = true;
}

foreach (var order in new[] { new[] { 1, 2, 3, 4, 5 }, new[] { 1, 3, 2, 4, 5 } })
{
    var voyage = first;
    int extra = 0;
    foreach (int island in order)
    {
        if (island != 1) voyage = voyage.Sail(owner, voyage.Current, island, true, V.Outcome.Arrived);
        int bonus = new[] { 3, 3, 4, 4, 5 }[island - 1];
        foreach (bool paid in new[] { true, false })
        {
            var test = Begin(voyage);
            Require(test.TryArm(level, source) && !test.TryArm(level, source));
            var coins = Add(11);
            coins.currencyType = CurrencyType.Coins;
            var outside = Add(90);
            outside.gameObject.scene = new(2);
            var originals = island == 1 ? Array.Empty<Chest>() : new[] { Add(2), Add(3), Add(3) };
            var added = Add(paid ? bonus : 0);
            added.transform.position.x = -10;
            Require(test.TryApply(level) && test.BonusChest == added && !test.Accepted);
            Require(!test.TryApply(level) && added.currencyAmount == bonus && added.Writes == (paid ? 0 : 1));
            Require(originals.All(c => c.Writes == 0) && originals.Sum(c => c.currencyAmount) == source.gemCount);
            Require(coins.Writes == 0 && outside.Writes == 0 && !test.CheckVisible(level));
            Play();
            Require(test.CheckVisible(level) && test.Accepted);
            if (paid) extra += added.currencyAmount;
            added._wasTriggered = true;
            Require(!test.CheckVisible(level) && !test.Accepted && !test.TryApply(level));
        }
    }
    Require(extra == 19);
}

var second = first.Sail(owner, 1, 2, true, V.Outcome.Arrived);
var returned = second.Sail(owner, 2, 1, true, V.Outcome.Arrived);
var opened = first;
V.OpenBonus(ref opened, owner, 1);
foreach (var stale in new[] { returned, opened })
{
    var session = Begin(stale);
    Require(!session.TryArm(level, source) && !session.TryApply(level));
}
foreach (Action change in new Action[] {
    () => valid = false, () => Time.frameCount++, () => Managers._Inst._level = new(),
    () => level.gameObject.scene = new(2), () => Managers._Inst.game.currentLand = 1,
    () => source.gemCount++, () => BiomeHolder.inst.BiomeIndex++,
    () => BiomeHolder.inst.levelConfigs[0] = new(), () => ProgramDirector.reloadingAfterLoadFailure = true,
    () => IslandSaveData.poppingObjectsToScene = true, () => IslandSaveData.isSavingGame = true,
    () => IslandSaveData._currentlySavingIsland = new(), Play
})
{
    var session = Begin(first);
    Require(session.TryArm(level, source));
    var box = Add(1);
    change();
    Require(!session.TryApply(level) && box.Writes == 0 && !session.TryApply(level));
}
foreach (Action<Chest> change in new Action<Chest>[] {
    c => c.isFixedAmount = true, c => c._wasTriggered = true, c => c.isActiveAndEnabled = false,
    c => c.persistence.path = "untrusted", c => c.persistence.mode = PersistMode.Other,
    c => c.persistence.persistObject = false, c => c.persistence.cachedPersistentParent = new(),
    c => c.Recorded = 8, c => c.transform.position.x = float.NaN, c => Add(3),
    c => c.currencyType = CurrencyType.Coins, c => c.gameObject.activeInHierarchy = false
})
{
    var session = Begin(first);
    Require(session.TryArm(level, source));
    var box = Add(1);
    change(box);
    Require(!session.TryApply(level) && box.Writes == 0);
}
foreach (Action<Chest> change in new Action<Chest>[] {
    c => c._collider.isActiveAndEnabled = false, c => c._collider.gameObject = new(),
    c => c._spriteFX._renderer.enabled = false, c => c._spriteFX._renderer.sprite = null,
    c => c._spriteFX._renderer.gameObject = new(), c => c.Recorded = 2,
    c => { Object.All.Remove(c); Add(3); }
})
{
    var session = Begin(first);
    Require(session.TryArm(level, source));
    var box = Add(3);
    Require(session.TryApply(level));
    Play();
    change(box);
    Require(!session.CheckVisible(level) && !session.Accepted && box.Writes == 0);
}
var old = Begin(first);
var hidden = Add(0);
hidden.gameObject.activeInHierarchy = false;
Require(old.TryArm(level, source));
hidden.gameObject.activeInHierarchy = true;
Require(!old.TryApply(level) && hidden.Writes == 0);

var ambiguous = Begin(second);
Require(ambiguous.TryArm(level, source));
Add(2); Add(2); Add(3); Add(3);
Require(!ambiguous.TryApply(level) && Object.All.All(c => c.Writes == 0));

var surplus = Begin(second);
Require(surplus.TryArm(level, source));
Add(2); Add(3); Add(3); Add(5);
Require(!surplus.TryApply(level) && Object.All.All(c => c.Writes == 0));

var stalled = Begin(first);
Require(stalled.TryArm(level, source));
var stuck = Add(1);
stuck.Recorded = 1;
Require(!stalled.TryApply(level) && stuck.currencyAmount == 1 && stuck.Writes == 2);
Require(!stalled.TryApply(level) && !stalled.CheckVisible(level));

Begin(first);
int guardCalls = 0;
var revoked = new FiveIslandChests(first, () => ++guardCalls < 3);
Require(revoked.TryArm(level, source));
var untouched = Add(0);
Require(!revoked.TryApply(level) && untouched.Writes == 0 && !revoked.TryApply(level));
Console.WriteLine($"{checks} chest checks passed");
