using System;
using System.Threading;
using System.Threading.Tasks;

namespace KingdomThreeIslands.Models;

internal enum FirstSlotTransactionState
{
    Rejected, PreparingBackup, BackupFailed, Committing, Committed,
    FailureBeforeCommit, CommitOutcomeUnknown, CanceledBeforeCommit
}

internal sealed record FirstSlotTransactionResult(Guid OperationId, FirstSlotTransactionState State,
    string Reason, bool CancelTooLate);

/// <summary>会话内单飞。取消只阻止尚未派发的操作，不通知适配器，不重试或回滚。</summary>
internal sealed class FirstSlotTransactionCoordinator : IDisposable
{
    private readonly object _gate;
    private readonly IFirstSlotSaveAdapter _adapter;
    private readonly FirstSlotSession? _session;
    private Flight? _flight;
    private bool _disposed;

    private sealed class Flight
    {
        internal readonly CancellationToken CallerToken;
        internal FirstSlotTransactionState State = FirstSlotTransactionState.PreparingBackup;
        internal bool CancelRequested;

        internal Flight(CancellationToken token) => CallerToken = token;
    }

    internal FirstSlotTransactionCoordinator(IFirstSlotSaveAdapter? adapter = null, FirstSlotSession? session = null)
    {
        _adapter = adapter ?? UnavailableFirstSlotSaveAdapter.Instance;
        _session = session;
        _gate = session?.Gate ?? new object();
    }

    internal FirstSlotTransactionState? CurrentState { get { lock (_gate) return _flight?.State; } }

    internal async Task<FirstSlotTransactionResult> StartAsync(FirstSlotOperationPlan? plan,
        CancellationToken cancellationToken = default)
    {
        var id = plan?.OperationId ?? Guid.Empty;
        FirstSlotTransactionResult Reject(string reason) => new(id, FirstSlotTransactionState.Rejected, reason, false);
        if (plan is null) return Reject("Plan is required.");
        if (_session is null) return Reject("No trusted current session.");

        Flight flight;
        lock (_gate)
        {
            if (_disposed) return Reject("Coordinator is disposed.");
            if (_flight is not null) return Reject("Another operation is in flight.");
            if (!_session.TryBegin(id)) return Reject("Session unavailable, busy or operation consumed.");
            _flight = flight = new Flight(cancellationToken);
        }

        async Task<FirstSlotTransactionResult?> AuthorizeAsync(Guid? completedBackupId)
        {
            FirstSlotTransactionResult? Check()
            {
                if (Canceled(flight)) return new(id, FirstSlotTransactionState.CanceledBeforeCommit, "Canceled before dispatch.", false);
                return _session.Current(plan) ? null : Reject("Selection expired.");
            }
            lock (_gate) if (Check() is { } early) return early;
            bool valid;
            try { valid = await _session.VerifyAsync(plan, completedBackupId).ConfigureAwait(false); }
            catch (Exception) { valid = false; }
            lock (_gate)
            {
                // 派发线性化点。此后取消不撤回已授权的锁外调用。
                if (Check() is { } stopped) return stopped;
                if (!valid) return Reject("Current evidence unavailable or inconsistent.");
                if (completedBackupId.HasValue) flight.State = FirstSlotTransactionState.Committing;
                return null;
            }
        }

        try
        {
            if (await AuthorizeAsync(null).ConfigureAwait(false) is { } denied) return denied;
            var backupId = Guid.NewGuid();
            FirstSlotAdapterReceipt? backup;
            try { backup = await _adapter.PrepareBackupAsync(plan, backupId).ConfigureAwait(false); }
            catch (Exception) { backup = null; }

            lock (_gate)
            {
                if (!ReferenceEquals(_flight, flight) || flight.State != FirstSlotTransactionState.PreparingBackup)
                    return new(id, FirstSlotTransactionState.FailureBeforeCommit, "Backup ownership lost.", false);
                bool valid = MatchesSuccess(backup, plan, FirstSlotReceiptPhase.Backup, backupId);
                if (Canceled(flight))
                    return new(id, FirstSlotTransactionState.CanceledBeforeCommit, "Canceled before commit dispatch.", false);
                if (!valid)
                    return new(id, FirstSlotTransactionState.BackupFailed, "Backup failed or receipt invalid.", false);
            }

            if (await AuthorizeAsync(backupId).ConfigureAwait(false) is { } stopped) return stopped;
            FirstSlotAdapterReceipt? commit;
            try { commit = await _adapter.CommitAsync(plan, backupId).ConfigureAwait(false); }
            catch (Exception) { commit = null; }

            lock (_gate)
            {
                // 含取消异常在内，派发后没有匹配的成功收据就不能断言未写入。
                bool confirmed = ReferenceEquals(_flight, flight) && flight.State == FirstSlotTransactionState.Committing &&
                    MatchesSuccess(commit, plan, FirstSlotReceiptPhase.Commit, backupId);
                return confirmed
                    ? new(id, FirstSlotTransactionState.Committed, "Commit confirmed.", Canceled(flight))
                    : new(id, FirstSlotTransactionState.CommitOutcomeUnknown, "Commit outcome is unknown.", Canceled(flight));
            }
        }
        finally
        {
            lock (_gate)
            {
                _flight = null;
                _session.End();
            }
        }
    }

    // 仅在锁内读取，不注册回调；已派发的阶段必须等待适配器任务终结。
    private bool Canceled(Flight flight) => _disposed || flight.CancelRequested || flight.CallerToken.IsCancellationRequested;

    private static bool MatchesSuccess(FirstSlotAdapterReceipt? receipt, FirstSlotOperationPlan plan,
        FirstSlotReceiptPhase phase, Guid backupId) => receipt is { Success: true, Original: not null } &&
        receipt.BackupId == backupId && receipt.Original == plan.Facts.Observation!.Original &&
        receipt.OperationId == plan.OperationId &&
        string.Equals(receipt.ContextId, plan.ContextId, StringComparison.Ordinal) &&
        receipt.Binding == plan.PolicyRequest.Binding && receipt.NativeSlot == plan.NativeSlot && receipt.Phase == phase;

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            if (_flight is not null) _flight.CancelRequested = true;
        }
    }
}
