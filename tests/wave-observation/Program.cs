using System;
using System.Linq;
using KingdomThreeIslands.Core;
using static KingdomThreeIslands.Core.WaveObservation;
using static KingdomThreeIslands.Core.WaveObservation.Signal;

int checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    checks++;
}

Key K(int n) => new(7, n);
var w = new WaveObservation(7, 3);
int day = 4;
Key Add(Signal kind, Key owner = default, Key link = default, Side side = Side.Left,
    Origin source = Origin.Main, long instance = 0, int count = 0, bool? value = null)
{
    var key = K(w.Recorded + 1);
    Check(w.Append(new(key, day, kind, owner, link, side, source, instance, count, value,
        EventType: 2, WaveId: 15)), $"{kind} #{key.Sequence}");
    return key;
}

var stock = Add(Stock, source: Origin.Stock, instance: 99);
Add(CensusComplete);
var a = Add(Open);
var b = Add(Open);
var first = Add(SpawnWave, a);
var second = Add(SpawnWave, b);
Add(Returned, b, second, value: true);
Add(Returned, a, first, value: false);
var retry = Add(SpawnWave, a);
Add(Returned, a, retry, value: true);
Add(Verdict, a, value: true);
Add(Verdict, b, value: false);
var outer = Add(OuterPlan, a, count: 5);
Add(NestedPlan, a, outer, count: 5);
Add(OuterPlan, a, side: Side.Right, count: 3);
Add(OuterPlan, b, count: 0);
Add(Portal, a, count: 3);
Add(Portal, a, side: Side.Right, count: 2);
var one = Add(Registered, a, instance: 1);
Add(Registered, a, instance: 1);
var two = Add(Registered, a, instance: 2);
Add(Removed, link: one, instance: 1);
Add(Removed, link: two, instance: 2);
Add(Removed, link: stock, instance: 99);
day++;
Add(Registered, a, side: Side.Right, instance: 1);
Add(Registered, a, side: Side.Right, instance: 3, source: Origin.Child);
Check(w.Total == null, "unsealed");
Check(w.Finish(K(w.Recorded), true), "seal");
var all = w.Total!.Value;
var wave = w.ForEvent(a)!.Value;
Check(all.Attempts == 3 && all.TrueReturns == 2 && all.FalseReturns == 1, "raw calls");
Check(all.Triggers == 1 && w.ForEvent(b) is { Triggers: 0, TrueReturns: 1 }, "not a verdict");
Check(w.ForEvent(b)!.Value.Blueprint.Total == 0 && wave.Blueprint == new Pair(5, 3), "same day/id");
Check(wave.Delivered == new Pair(3, 2), "portal");
Check(wave.Main == new Pair(2, 1) && wave.Children == new Pair(0, 1), "lifetimes");
Check(wave.OrdinaryMain == null && wave.Unclassified == wave.Main, "unknown main blocks an ordinary count");
Check(wave.SidePeaks == new Pair(2, 2) && wave.ConcurrentPeak == 2, "asynchronous");
Check(all.Initial.Total == 1 && all.ConcurrentPeak == 3 && all.Active.Total == 2, "stock");
Check(w.Appearances().Count() == 4 && w.Appearances().Count(x => x.Day == 5 && w.Read(x.Event).Day == 4) == 2, "days");
Check(w.ForEvent(new(8, a.Sequence)) == null, "foreign key");
Check(!w.Append(new(K(w.Recorded + 1), day, Lost)), "sealed");

var census = new Sample(K(1), 1, CensusComplete);
var open = new Sample(K(2), 1, Open, EventType: 1);
var entry = new Sample(K(3), 1, Registered, K(2), Instance: 4, Source: Origin.Main, Side: Side.Left);
void Reject(Fault reason, params Sample[] items)
{
    var model = new WaveObservation(7, 1);
    foreach (var item in items) model.Append(item);
    Check(!model.Finish(K(items.Length), true) && model.Total == null && model.Error == reason,
        $"reject {reason}: {items.LastOrDefault()}");
}
var plans = new[] {
    new Sample(K(3), 1, OuterPlan, K(2), Side: Side.Left),
    new Sample(K(4), 1, NestedPlan, K(2), K(3), Side: Side.Left),
    new Sample(K(5), 1, Portal, K(2), Side: Side.Left)
};
foreach (var missing in new[] { OuterPlan, NestedPlan, Portal, (Signal?)null })
{
    var model = new WaveObservation(7, 1);
    model.Append(census);
    model.Append(open);
    foreach (var plan in plans) model.Append(plan.Kind == missing ? plan : plan with { Count = 0 });
    model.Append(new Sample(K(6), 1, Verdict, K(2), Value: true));
    var ok = model.Finish(K(6), true);
    Check(missing == null ? ok && model.Total != null : !ok && model.Total == null && model.Error == Fault.Invalid,
        $"missing vs explicit zero: {missing}");
}
Reject(Fault.Missing);
Reject(Fault.Sequence, census, open with { Id = K(3) });
Reject(Fault.Sequence, census, census);
Reject(Fault.Sequence, census with { Id = new(6, 1) });
Reject(Fault.Missing, census, open, new Sample(K(3), 1, SpawnWave, K(2)),
    new Sample(K(4), 1, Returned, K(2), K(3), Value: true));
Reject(Fault.Missing, census, open, new Sample(K(3), 1, SpawnWave, K(2)),
    new Sample(K(4), 1, Verdict, K(2), Value: true));
Reject(Fault.Missing, census, open with { Kind = Lost });
Reject(Fault.Association, census, open, entry with { Event = default });
Reject(Fault.Association, census, open, entry with { Source = Origin.Unknown });
Reject(Fault.Association, census, open, entry with { Event = new(6, 2) });
Reject(Fault.Association, census, open, entry with { Kind = NestedPlan });
Reject(Fault.Invalid, census, open, entry with { Kind = Portal, Count = -1 });
Reject(Fault.Lifecycle, census, open, entry, entry with { Id = K(4), Side = Side.Right });
Reject(Fault.Lifecycle, census, open, entry, entry with { Id = K(4), Class = UnitClass.Elite });
Reject(Fault.Invalid, census, open, entry with { Class = (UnitClass)99 });
var classified = new WaveObservation(7, 1);
var ordinary = entry with { Class = UnitClass.Ordinary };
foreach (var sample in new[] { census, open, ordinary, ordinary with { Id = K(4) },
    entry with { Id = K(5), Instance = 5, Class = UnitClass.Elite },
    entry with { Id = K(6), Instance = 6, Side = Side.Right, Class = UnitClass.HighSpread },
    entry with { Id = K(7), Instance = 7, Source = Origin.Child },
    new Sample(K(8), 1, Removed, Link: K(3), Instance: 4),
    ordinary with { Id = K(9), Side = Side.Right },
    new Sample(K(10), 1, Verdict, K(2), Value: true) }) Check(classified.Append(sample), "classified admission");
Check(classified.Finish(K(10), true) && classified.ForEvent(K(2)) is { } counted &&
    counted.OrdinaryMain == new Pair(1, 1) && counted.Elite == new Pair(1, 0) && counted.HighSpread == new Pair(0, 1) &&
    counted.Main == new Pair(2, 2) && counted.Children.Total == 1, "only ordinary main counts after pooled reuse");
var exit = new Sample(K(4), 1, Removed, Link: K(3), Instance: 4);
Reject(Fault.Lifecycle, census, open, entry, exit, entry with { Id = K(5) }, exit with { Id = K(6) });
var tiny = new WaveObservation(7, 1, 1);
Check(tiny.Append(census) && !tiny.Append(open) && tiny.Error == Fault.Capacity && tiny.Recorded == 1, "bounded");
var tail = new WaveObservation(7, 1);
Check(tail.Append(census) && !tail.Finish(K(2), true) && tail.Total == null, "lost tail");
var empty = new WaveObservation(7, 1);
Check(empty.Append(census) && empty.Finish(K(1), true) && empty.Total == default(Metrics), "observed zero");
Console.WriteLine($"PASS {checks} checks");
