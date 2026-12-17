using System;
using System.Threading.Tasks;

namespace KingdomThreeIslands.Models;

internal enum FirstSlotReceiptPhase { Backup = 1, Commit = 2 }

/// <summary>Adapter 返回值只证明其自报结果；SourceId 及证据用途是追溯标签，不验证真伪。</summary>
internal sealed record FirstSlotAdapterReceipt(Guid OperationId, string ContextId, int NativeSlot,
    FirstSlotReceiptPhase Phase, bool Success, string Reason, FirstSlotWritePolicy.Binding? Binding = null,
    Guid BackupId = default, FirstSlotWritePolicy.Snapshot? Original = null);

/// <summary>调用后不可由协调器中断。任务终结须代表该阶段已停止执行，不能遗留后台操作。
/// 两阶段成功收据都必须携带本次 backupId 和备份原件快照 Original（不是提交后的快照）。
/// CommitAsync 只使用经独立复核的该次备份；提交收据不符时结果未知，不得重试。
/// 取消仅限制后续派发，不传给适配器，也不证明实际读写可取消。</summary>
internal interface IFirstSlotSaveAdapter
{
    Task<FirstSlotAdapterReceipt> PrepareBackupAsync(FirstSlotOperationPlan plan, Guid backupId);
    Task<FirstSlotAdapterReceipt> CommitAsync(FirstSlotOperationPlan plan, Guid backupId);
}

/// <summary>默认 fail-closed adapter；完整策略事实也无法令其执行提交。</summary>
internal sealed class UnavailableFirstSlotSaveAdapter : IFirstSlotSaveAdapter
{
    internal static readonly UnavailableFirstSlotSaveAdapter Instance = new();
    private UnavailableFirstSlotSaveAdapter() { }

    public Task<FirstSlotAdapterReceipt> PrepareBackupAsync(FirstSlotOperationPlan plan, Guid backupId) =>
        Task.FromResult(new FirstSlotAdapterReceipt(plan.OperationId, plan.ContextId, plan.NativeSlot,
            FirstSlotReceiptPhase.Backup, false, "No save adapter is available."));

    public Task<FirstSlotAdapterReceipt> CommitAsync(FirstSlotOperationPlan plan, Guid backupId) =>
        Task.FromResult(new FirstSlotAdapterReceipt(plan.OperationId, plan.ContextId, plan.NativeSlot,
            FirstSlotReceiptPhase.Commit, false, "No save adapter is available."));
}
