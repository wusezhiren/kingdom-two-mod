using KingdomThreeIslands.Models;
using Policy = KingdomThreeIslands.Models.FirstSlotWritePolicy;
using Source = KingdomThreeIslands.Models.FirstSlotSaveResultSource;
using Target = KingdomThreeIslands.Core.ProbeSampling.Target;

namespace KingdomThreeIslands.Core;

// 每次安装共用一个实例。仅关联已独立取证的原生调用；不从相邻 Postfix、
// 委托相等或快照相等生成操作号。结果不是首存、持久化、后槽保护或写权限证明。
internal sealed class FirstSlotRequestTrace(Func<FirstSlotRequestTrace.Context?> read)
{
    internal enum Observation { Unknown, MatchedLocalApiReturn }

    // 同一完整可见面板及同实例 Setup 的证据。面板本身不能签发 SlotMapping。
    internal readonly record struct Panel(nint Menu, nint Instance, long? SelectionRevision, long PanelBatch,
        int? Label, int? ListIndex, int? SlotIndex, int? SetupArg, Policy.VerifiedUiSlotMapping? Mapping);

    // read 只在安装线程执行。复用 ReadSaveContext 的稳定双读；另需独立观察活动战役，
    // 确认普通本地环境（非 demo、挑战、DLC 或网络替身）及当前 DotNetAgent 的原生身份。
    internal sealed record Context(Panel Panel, string EnvironmentId, bool OrdinaryLocal,
        nint ActiveCampaign, nint DotNetAgent, SaveObservation.Context Save);

    // Invocation 标识一次有确切边界的 GlobalSaveData.SaveAsync 调用，不能用采样序号。
    // 仅在该调用内实证 Filer 转发同一全局数据、包装闭包及 agent 返回的任务后报告 Dispatch。
    // Wrapper 是本次闭包的原生身份，不是方法地址或 Game 的静态回调。
    internal readonly record struct Call(Guid OperationId, long Invocation, nint Global);
    internal readonly record struct Dispatch(Call Call, nint Wrapper, nint Agent, nint Task);

    private enum Point { Begin, Enter, Dispatch, Return, TaskResult, Wrapper, Finish, Invalidate }
    private readonly int _installThread = Environment.CurrentManagedThreadId;
    private readonly HashSet<Guid> _operations = new();
    private readonly HashSet<long> _calls = new();
    private readonly HashSet<nint> _identities = new();
    private int _remaining = SaveObservation.Limit;
    private int _busy;
    private Point _next;
    private Context? _initial;
    private Call _call;
    private nint _wrapper, _task;
    private uint _result;

    // 选择现场冻结的证据须与首次独立复核一致，包括活动引用。Binding 仅使用托管令牌。
    internal void Begin(Context? selected) => Record(Point.Begin, selected: selected);
    internal void SaveEntered(Call call) => Record(Point.Enter, new(call, 0, 0, 0));
    internal void Dispatched(Dispatch job) => Record(Point.Dispatch, job);
    internal void SaveReturned(Call call) => Record(Point.Return, new(call, 0, 0, 0));

    // 只接收已分离的值；不等待任务、不订阅或调用委托、不在回调中读取游戏对象。
    internal void TaskResult(nint task, Source source, TaskStatus status, uint flags) =>
        Record(Point.TaskResult, new(default, 0, 0, task), source, status, flags);
    internal void WrapperReturned(nint wrapper, Source source, uint flags) =>
        Record(Point.Wrapper, new(default, wrapper, 0, 0), source, flags: flags);
    internal Observation Finish(Call call) => Record(Point.Finish, new(call, 0, 0, 0))
        ? Observation.MatchedLocalApiReturn : Observation.Unknown;

    // 切槽（含切回）、Setup/菜单变化、取消、漏采和卸载均须立即调用，不依赖日志预算。
    internal void Invalidate() => Record(Point.Invalidate);

    private void Reset()
    {
        _next = Point.Begin;
        _initial = null;
        _call = default;
        _wrapper = _task = 0;
        _result = 0;
    }

    private bool Record(Point point, Dispatch job = default, Source source = Source.Unknown, TaskStatus status = default,
        uint flags = 0, Context? selected = null)
    {
        // 0 空闲，1 独占。重叠事件的身份可能漏采，>=2 本次安装永久停采；外层也不得发布。
        if (Volatile.Read(ref _busy) > 1 || Interlocked.Increment(ref _busy) != 1) return false;
        bool matched = false;
        try
        {
            if (point == Point.Invalidate || _remaining == 0 || !Advance(point, job, source, status, flags, selected)) Reset();
            else if (point == Point.Finish) { Reset(); matched = true; }
            else _next++;
        }
        catch (Exception) { Reset(); }
        if (Interlocked.CompareExchange(ref _busy, 0, 1) == 1) return matched;
        Reset();
        return false;
    }

    private bool Advance(Point point, Dispatch job, Source source, TaskStatus status, uint flags, Context? selected)
    {
        _remaining--;
        var (call, wrapper, agent, task) = job;
        // 连乱序、失败和孤立回调的身份也消费，失效后不能重新绑定。预算耗尽不淘汰旧身份。
        var operation = selected?.Panel.Mapping?.Evidence?.Binding?.OperationId ?? call.OperationId;
        bool newOperation = operation != Guid.Empty && _operations.Add(operation);
        bool newCall = call.Invocation > 0 && _calls.Add(call.Invocation);
        bool newWrapper = wrapper != 0 && _identities.Add(wrapper);
        bool newTask = task != 0 && _identities.Add(task);
        if (point != _next) return false;
        if (point == Point.TaskResult)
        {
            _result = flags;
            return task == _task && status == TaskStatus.RanToCompletion &&
                FirstSlotNativeSaveResultClassifier.Classify(source, flags).LocalApiSequenceReturnedSuccessfully;
        }
        if (point == Point.Wrapper)
            return wrapper == _wrapper && source == Source.GlobalCallbackWrapper && flags == _result;

        if (Environment.CurrentManagedThreadId != _installThread) return false;
        if (point == Point.Begin)
        {
            if (!newOperation || selected is null || !Valid(selected) || read() != selected) return false;
            _initial = selected;
            _call = new(operation, 0, 0);
            return true;
        }
        if (_initial is null) return false;
        if (point == Point.Enter)
        {
            if (!newCall || call.OperationId != _call.OperationId || call.Global != _initial.Save.Candidate?.Root) return false;
            _call = call;
        }
        if (point == Point.Dispatch)
        {
            if (!newWrapper || !newTask || agent != _initial.DotNetAgent || wrapper == agent || task == agent ||
                wrapper == call.Global || task == call.Global || wrapper == _initial.ActiveCampaign || task == _initial.ActiveCampaign)
                return false;
            (_wrapper, _task) = (wrapper, task);
        }
        return call == _call && read() == _initial;
    }

    private static bool Valid(Context context)
    {
        // 当前 ReadSaveContext 的 First 只代表 items[0]。必须另有同操作的 UI1 映射，不能反推。
        if (context.Panel is not { Menu: not 0, Instance: not 0, SelectionRevision: >= 0, PanelBatch: > 0,
                Label: 1, Mapping: { UiSlot: 1,
                    Evidence: { Purpose: Policy.EvidencePurpose.SlotMapping,
                        Binding: { Selection: not null, Read: not null } } evidence } mapping } panel ||
            string.IsNullOrWhiteSpace(evidence.SourceId) ||
            string.IsNullOrWhiteSpace(context.EnvironmentId) || evidence.ContextId != context.EnvironmentId ||
            !context.OrdinaryLocal || context.DotNetAgent == 0 ||
            context.Save is not { Challenge: 0, Land: >= 0, Candidate: { Root: not 0, List: not 0, Items: not 0,
                Index: 0, Challenge: 0, Size: Target.Count, Capacity: >= Target.Count, Receiver: 0,
                First: not 0, FirstChallenge: 0, ReceiverChallenge: 0 } target } || target.First != context.ActiveCampaign)
            return false;
        if (mapping.NativeSlot != target.Index || panel.ListIndex != target.Index ||
            panel.SlotIndex != target.Index || panel.SetupArg != target.Index) return false;
        var later = target.Later;
        ReadOnlySpan<nint> others = stackalloc nint[] { later.S1, later.S2, later.S3, later.S4, later.S5,
            later.S6, later.S7, later.S8, later.S9 };
        return !others.Contains(target.First);
    }
}
