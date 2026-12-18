using E = KingdomThreeIslands.Core.FirstSlotPanelEvidence;
using Trace = KingdomThreeIslands.Core.FirstSlotRequestTrace;
using P = KingdomThreeIslands.Models.FirstSlotWritePolicy;

internal static class PanelTests
{
    private static readonly E.Source Source = new(11, 12, 13, 4, 0, 14, 9);
    private static readonly E.Window Window = new(15, 7, 11);
    private const int All = (1 << E.Count) - 1;
    private static E.Panel Id(int i) => new(100 + i, 200 + i, i);
    private static nint Campaign(int i) => 300 + i;

    private static E.Row[] Rows(int mask = All, int first = 0) => Enumerable.Range(0, E.Count)
        .Select(i => new E.Row(Id(i), Campaign(i), i,
            (mask & (1 << i)) != 0 ? (i + E.Count - first) % E.Count + 1 : null)).ToArray();

    private static E Bind(int first = 0, int count = E.Count, Guid? module = null, Guid? operation = null)
    {
        var evidence = new E(module ?? typeof(E).Module.ModuleVersionId, operation ?? Guid.NewGuid());
        var source = Source with { Current = first };
        for (int i = 0; i < count; i++)
        {
            evidence.Begin(source, Id(i));
            evidence.Lookup(source.Root, i, 0, true, Campaign(i));
            evidence.End(source, Id(i), Campaign(i));
        }
        return evidence;
    }

    internal static void Run()
    {
        int checks = 0;
        void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception(reason);
            checks++;
        }
        void Refuse(E state, string reason)
        {
            Check(!state.TryConfirm(out var panel) && panel == default && state.Reason != null &&
                !state.Matches(panel, Source.Revision), reason);
            Check(!state.Observe(Source, Window, Rows(), 0, All) && !state.TryConfirm(out _), "no retry");
        }
        // 合成排列只验证从实测标签和原生返回推出索引，不能为游戏预设下标。
        foreach (int first in Enumerable.Range(0, E.Count))
        {
            var state = Bind(first);
            foreach (int select in new[] { 0, 2, 4, 6, 8, 9, first })
            {
                int mask = (3 << select) & All;
                Check(state.Observe(Source with { Current = first }, Window, Rows(mask, first), select, mask),
                    "window");
            }
            Check(state.TryConfirm(out var panel) && panel.Mapping?.NativeSlot == first && !state.TryConfirm(out _),
                "derive visible first once");
            Check(panel is { Label: 1, Mapping: { UiSlot: 1, Evidence: { Purpose: P.EvidencePurpose.SlotMapping,
                Binding: { Selection: not null, Read: not null } binding } } } && binding.OperationId != Guid.Empty &&
                binding.Read != binding.Selection && panel.Menu == Source.Menu && panel.Instance == Id(first).Address &&
                panel.PanelBatch == Window.Batch && panel.SelectionRevision == Source.Revision &&
                panel.SetupArg == first && panel.SlotIndex == first && panel.ListIndex == first, "mapping evidence");
            Check(state.Matches(panel, Source.Revision) && !state.Matches(panel, Source.Revision + 1) &&
                state.Reason == "revision" && !state.Matches(panel, Source.Revision), "back invalidation");
        }
        foreach (var invalid in new[] { Bind(module: Guid.Empty), Bind(operation: Guid.Empty) })
        {
            invalid.Observe(Source, Window, Rows(), 0, All);
            Refuse(invalid, "missing module or operation");
        }
        E Snapshot(out Trace.Panel panel)
        {
            var state = Bind();
            if (!state.Observe(Source, Window, Rows(), 0, All) || !state.TryConfirm(out panel))
                throw new Exception("snapshot");
            return state;
        }
        var current = Snapshot(out var one);
        Snapshot(out var another);
        Check(one.Mapping!.Evidence.ContextId != another.Mapping!.Evidence.ContextId &&
            !current.Matches(another, Source.Revision) && !current.Matches(one, Source.Revision), "cross-session snapshot");
        foreach (Action<E> interrupt in new Action<E>[] {
            s => s.Observe(Source, Window, Rows(), 1, All),
            s => s.Observe(Source, Window with { Batch = 20 }, Rows(), 0, All),
            s => s.Observe(Source with { Revision = 20 }, Window, Rows(), 0, All),
            s => s.Observe(Source, Window, Rows(1), 0, 1),
            s => s.Begin(Source, Id(0)),
            s => s.Reject("unloaded")
        })
        {
            var state = Snapshot(out var panel);
            interrupt(state);
            Check(!state.Matches(panel, Source.Revision), "retired snapshot");
        }
        foreach (bool back in new[] { false, true })
        {
            // 合成其余请求字段，检查请求跟踪器二次读取时会拒绝旧的面板。
            var state = Snapshot(out var panel);
            var fixture = new Fixture();
            var ctx = fixture.Current;
            var target = ctx.Save.Candidate!.Value with { Root = Source.Root, List = Source.List, Items = Source.Items,
                Version = Source.Version, First = Campaign(0), Later = new(301, 302, 303, 304, 305, 306, 307, 308, 309) };
            fixture = new Fixture(ctx with { Panel = panel, EnvironmentId = panel.Mapping!.Evidence.ContextId,
                ActiveCampaign = Campaign(0), Save = ctx.Save with { Candidate = target } });
            fixture.Job = fixture.Job with { Call = fixture.Job.Call with { Global = Source.Root } };
            long revision = Source.Revision;
            fixture.Read = () => state.Matches(panel, revision) ? fixture.Current : null;
            fixture.Start();
            if (back) revision++;
            fixture.Complete();
            fixture.Wrapper();
            Check(fixture.Finish() == (back ? Trace.Observation.Unknown : Trace.Observation.MatchedLocalApiReturn),
                "request snapshot matches live selection");
        }

        foreach (var bad in new[] { Source with { Root = 88 }, Source with { List = 88 },
            Source with { Items = 88 }, Source with { Version = 5 }, Source with { Current = 1 },
            Source with { Menu = 88 }, Source with { Revision = 10 } })
        {
            var state = Bind();
            state.Observe(bad, Window, Rows(), 0, All);
            Refuse(state, "switched before window");
            state = Bind(count: 9);
            state.Begin(Source, Id(9));
            state.Lookup(Source.Root, 9, 0, true, Campaign(9));
            state.End(bad, Id(9), Campaign(9));
            state.Observe(Source, Window, Rows(), 0, All);
            Refuse(state, "switched during lookup");
        }
        foreach (var bad in new[] { Window with { Panels = 17 }, Window with { Version = 2 },
            Window with { Batch = 12 } })
        {
            var state = Bind();
            state.Observe(Source, Window, Rows(3), 0, 3);
            state.Observe(Source, bad, Rows(), 0, All);
            Refuse(state, "mixed batches");
        }
        foreach (Action<E> action in new Action<E>[] {
            _ => { }, s => s.Begin(Source, Id(9)), s => s.End(Source, Id(9), Campaign(9)),
            s => s.Lookup(Source.Root, 9, 0, true, Campaign(0)),
            s => s.Lookup(Source.Root, 9, 0, true, Campaign(7)),
            s => s.Lookup(Source.Root, 9, 0, true, 0),
            s => s.Lookup(Source.Root, 9, 0, false, Campaign(9)),
            s => s.Lookup(Source.Root, 9, 1, true, Campaign(9)),
            s => s.Lookup(Source.Root, 8, 0, true, Campaign(9)),
            s => s.Lookup(12, 9, 0, true, Campaign(9)),
            s => s.Lookup(Source.Root, 9, 0, true, 999),
            s => { for (int i = 0; i < 2; i++) s.Lookup(Source.Root, 9, 0, true, Campaign(9)); }
        })
        {
            var state = Bind(count: 9);
            state.Begin(Source, Id(9));
            action(state);
            state.End(Source, Id(9), Campaign(9));
            state.Observe(Source, Window, Rows(), 0, All);
            Refuse(state, "ambiguous last lookup");
        }
        foreach (var panel in new[] { Id(9) with { Address = Id(8).Address }, Id(9) with { Instance = Id(0).Instance },
            Id(9) with { Address = 0 }, Id(9) with { Instance = 0 }, Id(9) with { Slot = 10 }, Id(8) })
        {
            var state = Bind(count: 9);
            state.Begin(Source, panel);
            state.Lookup(Source.Root, 9, 0, true, Campaign(9));
            state.End(Source, panel, Campaign(9));
            state.Observe(Source, Window, Rows(), 0, All);
            Refuse(state, "duplicate panel");
        }
        var last = Rows()[9];
        foreach (var row in new[] { last with { Setup = null }, last with { Setup = 0 },
            last with { Panel = Id(8) }, last with { Campaign = Campaign(5) },
            last with { Label = 1 }, last with { Label = 0 }, last with { Label = 11 } })
        {
            var state = Bind();
            var rows = Rows();
            rows[9] = row;
            state.Observe(Source, Window, rows, 0, All);
            Refuse(state, "invalid last row");
        }
        foreach (Action<E> action in new Action<E>[] {
            s => s.Observe(Source, Window, Rows(3), 0, 3),
            s => s.Observe(Source, Window, Rows(), 1, All),
            s => s.Observe(Source, Window, Rows(), 0, 3),
            s => s.Observe(Source, Window, Rows(All - 1), 0, All - 1),
            s => s.Observe(Source, Window, Rows(All, 1), 1, All),
            s => { s.Observe(Source, Window, Rows(), 0, All); s.Begin(Source, Id(0)); },
            s => { s.Observe(Source, Window, Rows(), 0, All); s.Observe(Source, Window, Rows(All, 1), 1, All); },
        })
        {
            var state = Bind();
            action(state);
            Refuse(state, "partial, stale or not the active first row");
        }
        Console.WriteLine($"First-slot panel lookup: {checks} offline checks passed.");
    }
}
