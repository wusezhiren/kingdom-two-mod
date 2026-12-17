#nullable enable
using System;
using System.Collections.Generic;

namespace KingdomThreeIslands.Core;

// One ordered, single-writer capture window per scene generation. Never reuse a
// generation, including after reload. Sequence numbers start at 1 BEFORE transport.
internal sealed class WaveObservation
{
    internal readonly record struct Key(long Generation, int Sequence);
    internal enum Side { Unknown, Left, Right }
    internal enum Origin { Unknown, Main, Child, Stock }
    internal enum UnitClass { Unknown, Ordinary, Elite, HighSpread }
    internal enum Signal
    {
        Unknown, Stock, CensusComplete, Open, SpawnWave, Returned,
        OuterPlan, NestedPlan, Portal, Registered, Removed, Verdict, Lost
    }
    internal enum Fault { None, Sequence, Capacity, Missing, Association, Lifecycle, Invalid }

    // Open is a candidate event, not a trigger. Event references its Open key.
    // Link references a SpawnWave for Returned, an outer plan for a nested
    // sample (normalize after capture), or the first registration for Removed.
    // Value is the raw return or an INDEPENDENTLY established trigger verdict.
    // Type codes are caller-defined positive IDs; zero means unknown.
    internal readonly record struct Sample(Key Id, int Day, Signal Kind,
        Key Event = default, Key Link = default, Side Side = Side.Unknown,
        Origin Source = Origin.Unknown, long Instance = 0, int? Count = null,
        bool? Value = null, int EventType = 0, int WaveId = 0, UnitClass Class = UnitClass.Unknown);

    internal readonly record struct Pair(long Left, long Right)
    {
        public long Total => Left + Right;
        internal Pair Add(Side side, int n) => side == Side.Left
            ? new(Left + n, Right) : new(Left, Right + n);
    }

    internal readonly record struct Metrics(int Attempts, int TrueReturns, int FalseReturns,
        int Triggers, Pair Blueprint, Pair Delivered, Pair Main, Pair Children,
        Pair Initial, Pair Active, Pair SidePeaks, long ConcurrentPeak,
        Pair Ordinary, Pair Elite, Pair HighSpread, Pair Unclassified)
    {
        internal Pair? OrdinaryMain => Unclassified.Total == 0 ? Ordinary : null;
    }

    private sealed class Bucket
    {
        internal Metrics Data;
        internal bool Decided;

        internal void Change(Sample entry, int delta)
        {
            var live = Data.Active.Add(entry.Side, delta);
            Data = Data with
            {
                Active = live,
                SidePeaks = new(Math.Max(live.Left, Data.SidePeaks.Left),
                                Math.Max(live.Right, Data.SidePeaks.Right)),
                ConcurrentPeak = Math.Max(live.Total, Data.ConcurrentPeak)
            };
            if (delta < 0) return;
            Data = entry.Source switch
            {
                Origin.Stock => Data with { Initial = Data.Initial.Add(entry.Side, 1) },
                Origin.Child => Data with { Children = Data.Children.Add(entry.Side, 1) },
                _ => Data with { Main = Data.Main.Add(entry.Side, 1) }
            };
            if (entry.Source != Origin.Main) return;
            Data = entry.Class switch
            {
                UnitClass.Ordinary => Data with { Ordinary = Data.Ordinary.Add(entry.Side, 1) },
                UnitClass.Elite => Data with { Elite = Data.Elite.Add(entry.Side, 1) },
                UnitClass.HighSpread => Data with { HighSpread = Data.HighSpread.Add(entry.Side, 1) },
                _ => Data with { Unclassified = Data.Unclassified.Add(entry.Side, 1) }
            };
        }
    }

    private readonly int limit;
    private readonly List<Sample> log = new();
    private readonly Dictionary<Key, Bucket> events = new();
    private readonly Dictionary<long, Sample> active = new();
    private readonly HashSet<Key> pending = new();
    private readonly Bucket window = new();
    private bool ready, finished;
    private int lastDay;

    internal long Generation { get; }
    internal int Island { get; }
    internal Fault Error { get; private set; }
    internal int Recorded => log.Count;
    internal WaveObservation(long generation, int island, int capacity = 16384)
    {
        if (generation <= 0) throw new ArgumentOutOfRangeException(nameof(generation));
        if (island <= 0) throw new ArgumentOutOfRangeException(nameof(island));
        if (capacity is < 1 or > 1000000) throw new ArgumentOutOfRangeException(nameof(capacity));
        Generation = generation;
        Island = island;
        limit = capacity;
    }

    // Raw evidence remains inspectable on failure. Only first admissions are
    // yielded as appearances; Day is actual day, Read(Event).Day is owner day.
    internal Sample Read(Key key) => key.Generation == Generation && key.Sequence > 0 && key.Sequence <= Recorded
        ? log[key.Sequence - 1] : default;
    private readonly List<Key> admissions = new();
    internal IEnumerable<Sample> Appearances()
    {
        foreach (var id in admissions) yield return Read(id);
    }

    private bool Fail(Fault reason)
    {
        if (Error == Fault.None) Error = reason;
        return false;
    }

    // Fail closed on the first gap or ambiguity. All collections are bounded
    // by the same log limit; never evict a live identity or silently wrap.
    internal bool Append(Sample s)
    {
        if (finished || Error != Fault.None) return false;
        if (Recorded >= limit) return Fail(Fault.Capacity);
        if (s.Id != new Key(Generation, Recorded + 1)) return Fail(Fault.Sequence);
        log.Add(s);
        if (s.Kind == Signal.Lost) return Fail(Fault.Missing);
        if (s.Day < lastDay) return Fail(Fault.Invalid);
        lastDay = s.Day;
        if (s.Kind == Signal.CensusComplete)
        {
            if (ready) return Fail(Fault.Invalid);
            ready = true;
            return true;
        }
        if (s.Kind == Signal.Stock)
        {
            if (ready || s.Event != default || s.Source != Origin.Stock) return Fail(Fault.Invalid);
            return Enter(s, null);
        }
        if (!ready) return Fail(Fault.Missing);
        if (s.Kind == Signal.Open)
        {
            if (s.EventType <= 0 || s.Event != default) return Fail(Fault.Association);
            events.Add(s.Id, new Bucket());
            return true;
        }
        if (s.Kind == Signal.Removed)
        {
            if (!active.TryGetValue(s.Instance, out var entry) || entry.Id != s.Link ||
                (s.Event != default && s.Event != entry.Event)) return Fail(Fault.Lifecycle);
            active.Remove(s.Instance);
            window.Change(entry, -1);
            if (entry.Event != default) events[entry.Event].Change(entry, -1);
            return true;
        }
        if (!events.TryGetValue(s.Event, out var bucket)) return Fail(Fault.Association);
        switch (s.Kind)
        {
            case Signal.Registered:
                if (s.Source is not (Origin.Main or Origin.Child)) return Fail(Fault.Association);
                return Enter(s, bucket);
            case Signal.SpawnWave:
                pending.Add(s.Id);
                break;
            case Signal.Returned:
                if (s.Value == null || Read(s.Link).Event != s.Event || !pending.Remove(s.Link))
                    return Fail(Fault.Association);
                break;
            case Signal.Verdict:
                if (s.Value == null || bucket.Decided) return Fail(Fault.Association);
                bucket.Decided = true;
                break;
            case Signal.NestedPlan:
                var outer = Read(s.Link);
                if (outer.Kind != Signal.OuterPlan || outer.Event != s.Event || outer.Side != s.Side)
                    return Fail(Fault.Association);
                return s.Count is >= 0 || Fail(Fault.Invalid);
            case Signal.OuterPlan:
            case Signal.Portal:
                if (s.Count is not >= 0 || s.Side is not (Side.Left or Side.Right)) return Fail(Fault.Invalid);
                break;
            default: return Fail(Fault.Invalid);
        }
        bucket.Data = CountSignal(bucket.Data, s);
        window.Data = CountSignal(window.Data, s);
        return true;
    }

    private static Metrics CountSignal(Metrics m, Sample s) => s.Kind switch
    {
        Signal.SpawnWave => m with { Attempts = m.Attempts + 1 },
        Signal.Returned when s.Value == true => m with { TrueReturns = m.TrueReturns + 1 },
        Signal.Returned => m with { FalseReturns = m.FalseReturns + 1 },
        Signal.Verdict when s.Value == true => m with { Triggers = m.Triggers + 1 },
        Signal.OuterPlan => m with { Blueprint = m.Blueprint.Add(s.Side, s.Count!.Value) },
        Signal.Portal => m with { Delivered = m.Delivered.Add(s.Side, s.Count!.Value) },
        _ => m
    };

    private bool Enter(Sample s, Bucket? bucket)
    {
        if (s.Class is < UnitClass.Unknown or > UnitClass.HighSpread) return Fail(Fault.Invalid);
        if (s.Instance == 0 || s.Side is not (Side.Left or Side.Right)) return Fail(Fault.Association);
        if (active.TryGetValue(s.Instance, out var prior))
        {
            if (prior.Event != s.Event || prior.Side != s.Side || prior.Source != s.Source || prior.Class != s.Class)
                return Fail(Fault.Lifecycle);
            return true;
        }
        active.Add(s.Instance, s);
        window.Change(s, 1);
        bucket?.Change(s, 1);
        if (bucket != null) admissions.Add(s.Id);
        return true;
    }

    // Producer must attest complete coverage (including zero observations)
    // and provide its own final watermark, not the receiver's log length.
    internal bool Finish(Key watermark, bool complete)
    {
        if (finished || Error != Fault.None) return false;
        finished = true;
        if (!complete || !ready || watermark != new Key(Generation, Recorded) || pending.Count != 0)
            return Fail(Fault.Missing);
        foreach (var bucket in events.Values)
            if (!bucket.Decided) return Fail(Fault.Missing);
        return true;
    }

    internal Metrics? Total => finished && Error == Fault.None ? window.Data : null;
    internal Metrics? ForEvent(Key id) => Total.HasValue && events.TryGetValue(id, out var bucket)
        ? bucket.Data : null;
}
