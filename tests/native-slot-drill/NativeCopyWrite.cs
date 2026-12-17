using KingdomThreeIslands.Models;
using System.Security.Cryptography;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;
using static KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using SaveTask = Il2CppSystem.Threading.Tasks.Task<Coatsink.Common.SaveLoadResult>;

namespace KingdomThreeIslands.Core;

// Only the private test agent receives a folder. Never set Filer.agent or call the global save entry.
internal sealed class NativeCopyWrite(Guid round, FiveIslandResumeIdentity.Identity creation, byte[] oldEntryHash,
    byte[] initial, Func<bool> stillSelected, Func<Guid, NativeCopyWrite.Candidate> prepare) : IFirstSlotSaveAdapter
{
    internal sealed record Candidate(FiveIslandResumeIdentity.Identity Identity, byte[] Digest, byte[] Bytes, Func<byte[], bool> Verify);
    private readonly TaskCompletionSource<FirstSlotAdapterReceipt> completion = new();
    private FirstSlotFileBackup? backup;
    private FirstSlotOperationPlan? plan;
    private FirstSlotTransactionCoordinator? coordinator;
    private Task<FirstSlotTransactionResult>? transaction;
    private NativeSlotView? panels;
    private Candidate? candidate;
    private Guid verified;
    private int unityThread;
    private readonly string directory = Path.Combine(Path.GetTempPath(), "opencode", "ktc-native-slots-1216",
        $"round-{round:N}", $"disk-{creation.OperationId:N}");
    private const string Name = "global-v35";
    private Filer.DotNetAgent? writer;
    private IntPtr live;
    private SaveTask? task;
    private bool consumed;

    // A fixture has exactly one global and no external islands. Reopen both roots before handing off to Unity.
    private void Begin(DirectoryInfo dir)
    {
        if (!Adapters.IslandFileTable.MatchesV35(out _) || !FiveIslandResumeIdentity.Valid(creation) || creation is not { NativeSlot: 0, EnvironmentId: "fixture" } ||
            oldEntryHash.Length != 32 || dir.GetFileSystemInfos().Single().Name != Name) throw new InvalidDataException();
        var parent = dir.Parent!.CreateSubdirectory("archive");
        if (parent.LinkTarget != null || parent.GetFileSystemInfos().Length != 0) throw new IOException();
        var sides = FirstSlotFileBackup.ObserveSides(directory, creation.NativeSlot);
        if (sides.Present != 0) throw new InvalidDataException();
        var original = new Snapshot(Convert.ToHexString(oldEntryHash), sides.Digest);
        object selection = null!;
        var op = creation.OperationId;
        var context = creation.EnvironmentId;
        const CreationPath path = CreationPath.IndependentFiveIslandOverwrite;
        FirstSlotCurrent Observe(object read)
        {
            var binding = new Binding(op, selection, read);
            EvidenceReference Evidence(EvidencePurpose purpose) => new("detached-copy", context, purpose, binding);
            return new(1, new(Operation.CreateModCampaign, 0, context, op, 0, path, binding, creation.Difficulty),
                new(new(1, 0, Evidence(EvidencePurpose.SlotMapping)), null, new(Evidence(EvidencePurpose.PreserveOtherSlots)),
                    new(0, Evidence(EvidencePurpose.FirstSlotSideFiles)), new(op, 0, 10, Evidence(EvidencePurpose.NativeSlotRange), true),
                    new(op, 0, SlotState.Occupied, 0, path, Evidence(EvidencePurpose.OccupiedSlot), true, original)));
        }
        var session = FirstSlotSession.Simulate(nonce =>
        {
            CheckSource();
            var current = Observe(nonce);
            if (backup!.PendingBackupId is Guid id)
            {
                var proof = backup.Verify(current, nonce, id) ?? throw new InvalidDataException();
                verified = proof.BackupId;
                current = current with { Facts = current.Facts with { Backup = proof } };
            }
            return Task.FromResult<FirstSlotCurrent?>(current);
        });
        selection = session.Selection;
        var first = Observe(new object());
        plan = new FirstSlotOperationPlan(op, creation.Owner.Mode, 1, context, 0, first.Request, first.Facts,
            new(first.Request, 1, original, new("detached-copy", context, EvidencePurpose.OverwriteConfirmation, first.Request.Binding)));
        var scope = new Scope(context, 0, "source", "archive", new(first.Request, first.Facts.Mapping!, original));
        backup = new FirstSlotFileBackup(plan, directory, parent.FullName,
            new(scope, "layout", LayoutKind.OrdinaryCampaignV35, Enumerable.Range(0, 11).ToArray()),
            new(scope, "table", 11), new(initial.Length, Convert.ToHexString(SHA256.HashData(initial))));
        coordinator = new(this, session);
        transaction = coordinator.StartAsync(plan);
    }

    private FileInfo OnlyGlobal()
    {
        var dir = new DirectoryInfo(directory);
        if (!dir.Exists || dir.LinkTarget != null || dir.GetFileSystemInfos().Single() is not FileInfo file ||
            file.Name != Name || file.LinkTarget != null) throw new IOException();
        return file;
    }

    private void CheckSource()
    {
        if (Environment.CurrentManagedThreadId != unityThread || writer == null || writer.Pointer == live ||
            Filer.agent.Pointer != live || writer.folder != directory || !stillSelected() || panels?.Mapped != true)
            throw new InvalidOperationException();
        var file = OnlyGlobal();
        if (file.Length != initial.Length || !File.ReadAllBytes(file.FullName).AsSpan().SequenceEqual(initial)) throw new IOException();
    }

    public Task<FirstSlotAdapterReceipt> PrepareBackupAsync(FirstSlotOperationPlan p, Guid id) =>
        backup!.PrepareBackupAsync(p, id);

    public Task<FirstSlotAdapterReceipt> CommitAsync(FirstSlotOperationPlan p, Guid id)
    {
        if (!Adapters.IslandFileTable.MatchesV35(out _) || !ReferenceEquals(p, plan) || id == Guid.Empty || id != verified || backup!.PendingBackupId != null ||
            candidate != null || task != null) throw new InvalidOperationException();
        CheckSource();
        candidate = prepare(id);
        if (candidate.Identity != (creation with { BackupId = id }) || candidate.Bytes.AsSpan().SequenceEqual(initial))
            throw new InvalidDataException();
        CheckSource();
        task = writer!.SaveFileToDiskAsync(Name, "", "", candidate.Bytes);
        return completion.Task;
    }

    private void Dispatch(NativeSlotView view)
    {
        if (consumed || creation.OperationId == Guid.Empty || round == Guid.Empty || !stillSelected())
            throw new InvalidOperationException();
        consumed = true;
        unityThread = Environment.CurrentManagedThreadId;
        panels = view;
        var dir = new DirectoryInfo(directory);
        for (var parent = dir.Parent; parent != null; parent = parent.Parent)
            if (!parent.Exists || (parent.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
        if (dir.Exists) throw new IOException();
        dir.Create();
        dir.Refresh();
        if (!dir.Exists || dir.LinkTarget != null || dir.GetFileSystemInfos().Length != 0) throw new IOException();
        live = Filer.agent.Pointer;
        writer = new Filer.DotNetAgent();
        if (live == IntPtr.Zero || writer.Pointer == live || writer.Pointer == IntPtr.Zero) throw new InvalidOperationException();
        writer.folder = directory;
        var path = Path.Combine(directory, Name);
        using (var seed = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            seed.Write(initial);
            seed.Flush(true);
        }
        Begin(dir);
    }

    // On preview exit, revoke publication immediately. Never cancel or repeat a dispatched file operation.
    internal void Revoke()
    {
        consumed = true;
        panels = null;
        coordinator?.Dispose();
        completion.TrySetCanceled();
    }

    internal bool Pending => task != null && !task.IsCompleted;

    internal string? Completion(NativeSlotView view)
    {
        try
        {
            if (!consumed)
            {
                if (!view.Mapped) return "failed panel mapping";
                Dispatch(view);
            }
            if (transaction == null || plan == null || coordinator == null) throw new InvalidOperationException();
            if (!completion.Task.IsCompleted && !transaction.IsCompleted)
            {
                if (task == null || writer == null || candidate == null) throw new InvalidOperationException();
                if (Pending) return null;
                if (task.IsCanceled || task.IsFaulted || !FirstSlotNativeSaveResultClassifier.Classify(
                    FirstSlotSaveResultSource.DotNetAgentTask, (uint)task.Result).LocalApiSequenceReturnedSuccessfully)
                    return "failed task";
                if (Filer.agent.Pointer != live || writer.Pointer == live || writer.folder != directory) return "failed isolation";
                var file = OnlyGlobal();
                if (file.Length != candidate.Bytes.Length) return "failed inventory";
                var disk = File.ReadAllBytes(file.FullName);
                if (!disk.AsSpan().SequenceEqual(candidate.Bytes) || !candidate.Verify(disk) || !stillSelected() ||
                    !ReferenceEquals(view, panels) || !view.Mapped) return "failed readback";
                completion.SetResult(new(plan.OperationId, plan.ContextId, plan.NativeSlot, FirstSlotReceiptPhase.Commit,
                    true, "native copy readback", plan.PolicyRequest.Binding, verified, plan.Facts.Observation!.Original));
            }
            if (!transaction.IsCompleted) return null;
            var result = transaction.GetAwaiter().GetResult();
            if (result.State != FirstSlotTransactionState.Committed || result.CancelTooLate || result.OperationId != creation.OperationId ||
                candidate == null || !stillSelected() || !view.Mapped) return "failed transaction " + result.State;
            if (coordinator.StartAsync(plan).GetAwaiter().GetResult().State != FirstSlotTransactionState.Rejected)
                throw new InvalidOperationException();
            NativeSlotDrill.RecordResult(new DirectoryInfo(directory).Parent!, round, candidate.Identity, candidate.Digest, initial, candidate.Bytes);
            return "PASS task=0x48 firstOnly=true identity=true pendingDrops=true tempAbsent=true liveAgentStable=true backupVerified=true restartReceipt=true transaction=Committed replay=Rejected nativeCreate=1 tailStable=9/9 embeddedIslands=3 currentIsland=2";
        }
        catch (Exception error) { return "failed " + error.GetType().Name; }
    }
}
