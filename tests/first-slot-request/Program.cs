using KingdomThreeIslands.Core;
using P = KingdomThreeIslands.Models.FirstSlotWritePolicy;
using Source = KingdomThreeIslands.Models.FirstSlotSaveResultSource;
using Trace = KingdomThreeIslands.Core.FirstSlotRequestTrace;
using static KingdomThreeIslands.Core.FirstSlotRequestTrace.Observation;

int checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    checks++;
}

// 全部为合成身份，既不构造游戏对象也不读文件。任务和包装回调可以在工作线程顺序观察。
var f = new Fixture();
f.Start();
var reads = f.Reads;
Task.Run(() => { f.Complete(); f.Wrapper(); }).GetAwaiter().GetResult();
Check(f.Reads == reads && f.Finish() == MatchedLocalApiReturn && f.Reads > reads, "detached results and final recheck");
Check(f.Finish() == Unknown, "consume once");
f.Next();
Check(f.Run() == MatchedLocalApiReturn, "fresh operation in same installation");

var baseline = f.Current;
var panel = baseline.Panel;
var mapping = panel.Mapping!;
var evidence = mapping.Evidence;
var save = baseline.Save;
var target = save.Candidate!.Value;
var badPanels = new Trace.Panel[]
{
    panel with { Menu = 0 }, panel with { Instance = 0 }, panel with { SelectionRevision = null },
    panel with { SelectionRevision = -1 }, panel with { PanelBatch = 0 }, panel with { Label = 2 },
    panel with { ListIndex = 1 }, panel with { SlotIndex = 1 }, panel with { SetupArg = null },
    panel with { Mapping = null }, panel with { Mapping = mapping with { UiSlot = 2 } },
    panel with { Mapping = mapping with { NativeSlot = 1 } },
    panel with { Mapping = mapping with { Evidence = evidence with { Purpose = P.EvidencePurpose.UiPanelObservation } } },
    panel with { Mapping = mapping with { Evidence = evidence with { ContextId = "other" } } },
    panel with { Mapping = mapping with { Evidence = evidence with { SourceId = " " } } },
    panel with { Mapping = mapping with { Evidence = evidence with { Binding = null } } }
};
foreach (var bad in badPanels)
    Check(new Fixture(baseline with { Panel = bad }).Run() == Unknown, "no independent UI1 mapping");

foreach (var bad in new[]
{
    baseline with { OrdinaryLocal = false }, baseline with { DotNetAgent = 0 },
    baseline with { ActiveCampaign = target.Later.S1 }, baseline with { Save = default },
    baseline with { Save = save with { Challenge = 1 } }, baseline with { Save = save with { Land = null } }
}) Check(new Fixture(bad).Run() == Unknown, "not identified ordinary local campaign");
foreach (var bad in new[]
{
    target with { Root = 0 }, target with { Items = 0 }, target with { List = 0 }, target with { First = 0 },
    target with { Index = -1 }, target with { Index = 1 }, target with { Size = 9 }, target with { Capacity = 9 },
    target with { Challenge = 2 }, target with { FirstChallenge = 2 }, target with { ReceiverChallenge = 2 },
    target with { Later = target.Later with { S9 = target.First } }
}) Check(new Fixture(baseline with { Save = save with { Candidate = bad } }).Run() == Unknown, "malformed target");

var differentBinding = new P.Binding(evidence.Binding!.OperationId, new object(), new object());
var rebound = mapping with { Evidence = evidence with { Binding = differentBinding } };
foreach (var change in new[]
{
    baseline with { Panel = panel with { SelectionRevision = 18 } }, baseline with { Panel = panel with { PanelBatch = 54 } },
    baseline with { Panel = panel with { Mapping = rebound } }, baseline with { Panel = panel with { Menu = 222 } },
    baseline with { Panel = panel with { Instance = 333 } }, baseline with { DotNetAgent = 444 },
    baseline with { Save = save with { Land = 1 } }, baseline with { Save = save with { Candidate = target with { Version = 8 } } },
    baseline with { Save = save with { Candidate = target with { Later = target.Later with { S1 = 0 } } } },
    baseline with { Save = save with { Candidate = target with { NetworkManager = 555 } } },
    baseline with { ActiveCampaign = 666, Save = save with { Candidate = target with { First = 666 } } }
})
{
    for (int i = 1; i <= 5; i++)
    {
        f = new(baseline);
        int at = i;
        f.Read = () => f.Reads == at ? change : baseline;
        Check(f.Run() == Unknown, "stale selection or interrupted snapshot");
    }
}

// 省略、重复、颠倒任一相邻事件。包含未派发就回 0x48、早到结果和重复回调。
for (int i = 0; i < 6; i++)
{
    f = new();
    var steps = f.Steps();
    foreach (var action in steps.Where((_, j) => i != j)) action();
    Check(f.Finish() == Unknown, "missing event");
    f = new();
    steps = f.Steps();
    for (int j = 0; j < steps.Length; j++) { steps[j](); if (i == j) steps[j](); }
    Check(f.Finish() == Unknown, "duplicate event");
    if (i + 1 < steps.Length)
    {
        f = new();
        steps = f.Steps();
        (steps[i], steps[i + 1]) = (steps[i + 1], steps[i]);
        foreach (var action in steps) action();
        Check(f.Finish() == Unknown, "out of order");
    }
    f = new();
    steps = f.Steps();
    for (int j = 0; j < steps.Length; j++) { steps[j](); if (i == j) f.Trace.Invalidate(); }
    Check(f.Finish() == Unknown, "switch away and back");
}

foreach (var spoof in new Action<Fixture>[]
{
    x => x.Job = x.Job with { Call = x.Job.Call with { Global = 999 } },
    x => x.Job = x.Job with { Call = x.Job.Call with { OperationId = Guid.NewGuid() } },
    x => x.Job = x.Job with { Call = x.Job.Call with { Invocation = 0 } },
    x => x.Job = x.Job with { Agent = 999 }, x => x.Job = x.Job with { Wrapper = 0 },
    x => x.Job = x.Job with { Task = 0 }, x => x.Job = x.Job with { Task = x.Job.Wrapper }
})
{
    f = new();
    spoof(f);
    Check(f.Run() == Unknown, "wrong dispatch");
}
foreach (int step in new[] { 2, 3, 6 })
{
    f = new();
    var other = f.Job.Call with { Invocation = 900 };
    var steps = f.Steps();
    if (step == 2) steps[step] = () => f.Trace.Dispatched(f.Job with { Call = other });
    if (step == 3) steps[step] = () => f.Trace.SaveReturned(other);
    foreach (var action in steps) action();
    Check(f.Trace.Finish(step == 6 ? other : f.Job.Call) == Unknown, "crossed invocation");
}
foreach (var replay in new Func<Trace.Dispatch, Trace.Dispatch, Trace.Dispatch>[]
{
    (old, next) => next with { Task = old.Task }, (old, next) => next with { Wrapper = old.Wrapper },
    (old, next) => next with { Call = next.Call with { Invocation = old.Call.Invocation } },
    (old, next) => next with { Task = old.Wrapper }
})
{
    f = new();
    var old = f.Job;
    f.Start();
    f.Trace.Invalidate();
    f.Next();
    f.Job = replay(old, f.Job);
    Check(f.Run() == Unknown, "identity reused after cancellation");
}
f = new();
f.Start();
f.Trace.Invalidate();
f.Next(f.Job.Call.OperationId);
Check(f.Run() == Unknown, "operation reused");
f = new();
f.Wrapper();
Check(f.Run() == Unknown, "orphan wrapper replay");

foreach (var unexpected in new Action<Fixture>[]
{
    x => x.Trace.TaskResult(55, Source.DotNetAgentTask, TaskStatus.RanToCompletion, 0x48),
    x => x.Trace.TaskResult(x.Job.Task, Source.GameCallback, TaskStatus.RanToCompletion, 0x48),
    x => x.Trace.TaskResult(x.Job.Task, Source.GlobalCallbackWrapper, TaskStatus.RanToCompletion, 0x48),
    x => x.Trace.TaskResult(x.Job.Task, Source.DotNetAgentTask, TaskStatus.Faulted, 0x48),
    x => x.Trace.TaskResult(x.Job.Task, Source.DotNetAgentTask, TaskStatus.Canceled, 0x48),
    x => x.Trace.TaskResult(x.Job.Task, Source.DotNetAgentTask, TaskStatus.Running, 0x48),
    x => x.Trace.TaskResult(x.Job.Task, Source.DotNetAgentTask, TaskStatus.RanToCompletion, 0x288),
    x => x.Trace.TaskResult(x.Job.Task, Source.DotNetAgentTask, TaskStatus.RanToCompletion, 0x2048)
})
{
    f = new();
    f.Start(); unexpected(f); f.Wrapper();
    Check(f.Finish() == Unknown, "untrusted task outcome");
}
foreach (var (wrapper, source, flags) in new[]
{
    (999, Source.GlobalCallbackWrapper, 0x48u), (101, Source.GameCallback, 0x48u),
    (101, Source.GlobalCallbackWrapper, 0x88u)
})
{
    f = new();
    f.Start(); f.Complete(); f.Trace.WrapperReturned(wrapper, source, flags);
    Check(f.Finish() == Unknown, "wrong callback");
}

f = new();
Task.Run(f.Begin).GetAwaiter().GetResult();
Check(f.Reads == 0 && f.Run() == Unknown, "no worker reads or replay");
foreach (var interrupt in new Action<Fixture>[]
{
    x => x.Trace.Invalidate(), x => x.Wrapper(), x => x.Begin(),
    x => Task.Run(x.Wrapper).GetAwaiter().GetResult(), x => throw new InvalidOperationException()
})
{
    f = new();
    f.Start(); f.Complete(); f.Wrapper();
    f.Read = () => { interrupt(f); return f.Current; };
    Check(f.Finish() == Unknown && f.Reads == 5, "interruption during final read");
}
f = new();
for (int i = 0; i < SaveObservation.Limit; i++) f.Trace.WrapperReturned(999, Source.GameCallback, 0x48);
Check(f.Run() == Unknown && f.Reads == 0, "no reset on exhaustion");
Console.WriteLine($"First-slot request: {checks} offline checks passed.");
PanelTests.Run();
PrivateSaveTests.Run();

sealed class Fixture
{
    internal readonly Trace Trace;
    internal Trace.Context Current;
    internal Trace.Dispatch Job;
    internal Func<Trace.Context?>? Read;
    internal int Reads;
    private int sequence;

    internal Fixture(Trace.Context? initial = null)
    {
        Trace = new(() => { Reads++; return Read == null ? Current : Read(); });
        Next();
        if (initial is { } c)
        {
            Current = c;
            Job = Job with { Call = Job.Call with { OperationId = c.Panel.Mapping?.Evidence.Binding?.OperationId ?? Guid.Empty } };
        }
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Current))]
    internal void Next(Guid? operation = null)
    {
        var id = operation ?? Guid.NewGuid();
        P.EvidenceReference evidence = new("offline", "synthetic", P.EvidencePurpose.SlotMapping, new(id, new(), new()));
        var panel = new Trace.Panel(80, 81, 17, 53, 1, 0, 0, 0, new(1, 0, evidence));
        ProbeSampling.Target.Snapshot target = new(1, 2, 3, 7, 4, 0, 0, 0, 10, 12, 0, 0,
            new(5, 6, 7, 8, 9, 10, 11, 12, 13));
        Current = new(panel, "synthetic", true, 4, 90, new(0, 0, target));
        Job = new(new(id, ++sequence, 1), 100 + sequence, 90, 200 + sequence);
    }

    internal void Begin() => Trace.Begin(Current);
    internal void Complete() => Trace.TaskResult(Job.Task, Source.DotNetAgentTask, TaskStatus.RanToCompletion, 0x48);
    internal void Wrapper() => Trace.WrapperReturned(Job.Wrapper, Source.GlobalCallbackWrapper, 0x48);
    internal Trace.Observation Finish() => Trace.Finish(Job.Call);
    internal Action[] Steps() => [Begin, () => Trace.SaveEntered(Job.Call), () => Trace.Dispatched(Job),
        () => Trace.SaveReturned(Job.Call), Complete, Wrapper];
    internal void Start() { foreach (var action in Steps().Take(4)) action(); }
    internal Trace.Observation Run() { foreach (var action in Steps()) action(); return Finish(); }
}
