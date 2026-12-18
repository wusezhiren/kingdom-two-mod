using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using P = KingdomThreeIslands.Models.FirstSlotWritePolicy;

namespace KingdomThreeIslands.Models;

// 不向来源提供计划、目标操作或预期选择；只提供本次读取的唯一挑战值。
internal sealed record FirstSlotCurrent(int UiSlot, P.Request Request, P.Facts Facts);

internal sealed class FirstSlotSession
{
    internal readonly object Gate = new();
    private readonly HashSet<Guid> _used = new();
    private readonly Func<object, Task<FirstSlotCurrent?>> _read;
    private object? _selection = new();
    private bool _busy;

    private FirstSlotSession(Func<object, Task<FirstSlotCurrent?>> read) => _read = read;

#if FIRST_SLOT_OFFLINE_TEST || NATIVE_SLOT_DRILL || PRIVATE_BLOCK_DRILL
    internal static FirstSlotSession Simulate(Func<object, Task<FirstSlotCurrent?>> read) => new(read);
    internal object Selection { get { lock (Gate) return _selection ?? throw new InvalidOperationException(); } }
    internal void ChangeSelection() { lock (Gate) if (_selection != null) _selection = new(); }
    internal void Invalidate() { lock (Gate) _selection = null; }
#endif

    // 协调器与会话共享 Gate；受理即消费，选择变化不清除历史。
    internal bool TryBegin(Guid id)
    {
        if (_busy || _selection == null || !_used.Add(id)) return false;
        return _busy = true;
    }
    internal void End() => _busy = false;
    internal bool Current(FirstSlotOperationPlan plan) => _selection != null &&
        ReferenceEquals(_selection, plan.PolicyRequest.Binding!.Selection);

    // 仅锁外调用；即使相同操作，前一次读取的证据也不能用于下次派发。
    internal async Task<bool> VerifyAsync(FirstSlotOperationPlan plan, Guid? completedBackupId)
    {
        var nonce = new object();
        var state = await _read(nonce).ConfigureAwait(false);
        return state is { UiSlot: 1, Request: { Binding: { } binding }, Facts: { Range: { } range } } &&
            ReferenceEquals(binding.Read, nonce) &&
            ReferenceEquals(binding.Selection, plan.PolicyRequest.Binding!.Selection) &&
            state.Request == (plan.PolicyRequest with { Binding = binding }) &&
            range.Start == plan.Facts.Range!.Start && range.EndExclusive == plan.Facts.Range.EndExclusive &&
            P.Validate(state.Request, state.Facts, completedBackupId.HasValue, plan.Intent).Allow &&
            state.Facts.Observation!.Original == plan.Facts.Observation!.Original &&
            state.Facts.Backup?.BackupId == completedBackupId;
    }
}
