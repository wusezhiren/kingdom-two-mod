using System.Diagnostics;
using System.Text.Json;
using KingdomThreeIslands.Models;
using P = KingdomThreeIslands.Models.FirstSlotWritePolicy;
using R = KingdomThreeIslands.Models.FiveIslandResumeIdentity;
using Id = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;

static void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
}

// 子进程使用独立注入的合成派发记录，不从旁车获取身份，也不再次提交。
var replay = args.Length == 2 && args[0] == "read"
    ? JsonSerializer.Deserialize<Id>(Environment.GetEnvironmentVariable("SYNTHETIC_CURRENT")!)
        ?? throw new InvalidDataException()
    : null;
var root = replay != null ? args[1] : Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
try
{
    string file = Path.Combine(root, "five-island-ui1.json");
    var proof = new Proof();
    var store = new R(root, proof);
    var disabled = new R(root);
    byte[]? previous = null;
    for (int d = replay?.Difficulty ?? 0; d <= 4; d++)
    {
        var adapter = new Adapter();
        var op = replay?.OperationId ?? Guid.NewGuid();
        var selection = new object();
        FirstSlotCurrent Observe(object nonce)
        {
            var b = new P.Binding(op, selection, nonce);
            P.EvidenceReference E(P.EvidencePurpose purpose) => new("fixture", "context", purpose, b);
            var original = new P.Snapshot("empty", "manifest");
            var request = new P.Request(P.Operation.CreateModCampaign, 7, "context", op, 0, P.CreationPath.Ordinary, b, SelectedDifficulty: d);
            return new(1, request, new(new(1, 7, E(P.EvidencePurpose.SlotMapping)),
                adapter.Backup == default ? null : new(7, E(P.EvidencePurpose.FirstSlotBackup), adapter.Backup, original),
                new(E(P.EvidencePurpose.PreserveOtherSlots)), new(7, E(P.EvidencePurpose.FirstSlotSideFiles)),
                new(op, 5, 9, E(P.EvidencePurpose.NativeSlotRange), true),
                new(op, 7, P.SlotState.VerifiedEmpty, 0, request.Path, E(P.EvidencePurpose.EmptySlot), true, original)));
        }
        var session = FirstSlotSession.Simulate(n => Task.FromResult<FirstSlotCurrent?>(Observe(n)));
        selection = session.Selection;
        var initial = Observe(new object());
        var owner = replay?.Owner ?? new FiveIslandVoyage.Context(FiveIslandVoyage.ModeId, Guid.NewGuid(), 1, 42, "rules");
        var plan = new FirstSlotOperationPlan(op, owner.Mode, 1, "context", 7, initial.Request, initial.Facts);
        using var coordinator = new FirstSlotTransactionCoordinator(adapter, session);
        var result = replay == null ? await coordinator.StartAsync(plan)
            : new FirstSlotTransactionResult(op, FirstSlotTransactionState.Committed, "fixture", false);
        Check(result.State == FirstSlotTransactionState.Committed, "coordinator");
        var receipt = replay == null ? adapter.Commit! : new FirstSlotAdapterReceipt(op, plan.ContextId,
            plan.NativeSlot, FirstSlotReceiptPhase.Commit, true, "fixture", plan.PolicyRequest.Binding,
            replay.BackupId, initial.Facts.Observation!.Original);
        var id = replay ?? new Id(owner, d, 0, "fixture", 7, Guid.NewGuid(), op, receipt.BackupId);
        proof.Current = id;
        proof.Verify = (p, r, c, i) => p == plan && ReferenceEquals(r, result) && ReferenceEquals(c, receipt) && i == id;
        bool Publish() => store.TryPublish(id, plan, result, receipt);
        Id? Read() => store.ReadForResume(owner, d);
        if (replay != null)
        {
            Check(Read() == id && Publish() && Read() == id, "restart and authenticated replay");
            return;
        }
        Check(plan.PolicyRequest.SelectedDifficulty == d && plan.OperationId == op, "frozen selection");
        var otherPlan = new FirstSlotOperationPlan(op, owner.Mode, 1, "context", 7,
            initial.Request with { SelectedDifficulty = (d + 1) % 5 }, initial.Facts);
        void RejectDifficultyMismatch()
        {
            int before = proof.Releases;
            Check(!store.TryPublish(id, otherPlan, result, receipt) && proof.Releases == before,
                "difficulty mismatch rejected before authority or idempotent replay");
        }
        RejectDifficultyMismatch();
        Check(previous == null ? !File.Exists(file) : previous.SequenceEqual(File.ReadAllBytes(file)), "difficulty preserves prior file");
        Check(Read() == null, "missing or stale");
        Check(!disabled.TryPublish(id, plan, result, receipt), "no proof");
        foreach (var state in Enum.GetValues<FirstSlotTransactionState>().Where(s => s != FirstSlotTransactionState.Committed))
            Check(!store.TryPublish(id, plan, result with { State = state }, receipt), state.ToString());
        Check(!store.TryPublish(id, plan, result with { OperationId = Guid.NewGuid() }, receipt), "other result");
        Check(!store.TryPublish(id, plan, result, null), "no receipt");
        foreach (var bad in new[] { receipt with { Success = false }, receipt with { NativeSlot = 6 },
            receipt with { Phase = FirstSlotReceiptPhase.Backup }, receipt with { ContextId = "other" },
            receipt with { OperationId = Guid.NewGuid() }, receipt with { BackupId = Guid.NewGuid() },
            receipt with { Binding = null }, receipt with { Original = null }, receipt with { } })
            Check(!store.TryPublish(id, plan, result, bad), "invalid or unauthenticated receipt");
        proof.Change = true;
        proof.ThrowOnDispose = true;
        int releases = proof.Releases;
        Check(!Publish() && proof.Releases == releases + 1, "changed before rename and dispose threw");
        proof.Change = false;
        Check(previous == null ? !File.Exists(file) : previous.SequenceEqual(File.ReadAllBytes(file)), "old file preserved");
        Check(!Directory.EnumerateFiles(root, "*.json.*.tmp").Any(), "pending cleaned");
        Check(Publish() && proof.Releases == releases + 2, "move succeeded before dispose threw");
        proof.ThrowOnDispose = false;
        Check(Read() == id && disabled.ReadForResume(owner, d) == null, "confirmed");
        var good = File.ReadAllBytes(file);
        File.SetLastWriteTimeUtc(file, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var stamp = File.GetLastWriteTimeUtc(file);
        bool Unchanged() => stamp == File.GetLastWriteTimeUtc(file) && good.SequenceEqual(File.ReadAllBytes(file));
        RejectDifficultyMismatch();
        Check(Unchanged(), "difficulty mismatch preserves published bytes and timestamp");
        var orphan = file + ".abandoned.tmp";
        File.WriteAllText(orphan, "incomplete");
        proof.ThrowOnDispose = true;
        Check(Publish() && Unchanged() && proof.Releases == releases + 4, "idempotent despite dispose");
        proof.ThrowOnDispose = false;
        Check(!disabled.TryPublish(id, plan, result, receipt) &&
            !store.TryPublish(id, plan, result, receipt with { }), "retry still needs authority and authentic receipt");
        proof.Change = true;
        Check(!Publish() && Unchanged(), "retry rechecks lease");
        proof.Change = false;
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false,
            ArgumentList = { typeof(Proof).Assembly.Location, "read", root } };
        start.Environment["SYNTHETIC_CURRENT"] = JsonSerializer.Serialize(id);
        using var child = Process.Start(start)!;
        child.WaitForExit();
        Check(child.ExitCode == 0, "new process");
        Check(Unchanged() && File.ReadAllText(orphan) == "incomplete", "restart did not replace or consume residue");
        File.Delete(orphan);
        Check(store.ReadForResume(owner with { RunId = Guid.NewGuid() }, d) == null, "run");
        Check(store.ReadForResume(owner, (d + 1) % 5) == null, "difficulty");
        foreach (var other in new Id?[] { null, id with { OperationId = Guid.NewGuid() },
            id with { BackupId = Guid.NewGuid() }, id with { Owner = owner with { Mode = "vanilla" } },
            id with { Owner = owner with { Mode = "DLC" } }, id with { Owner = owner with { UiSlot = 2 } },
            id with { Challenge = 1 }, id with { Challenge = null }, id with { NativeSlot = 6 },
            id with { EnvironmentId = "other" }, id with { Difficulty = 5 }, id with { Difficulty = -1 },
            id with { Generation = Guid.Empty }, id with { Generation = Guid.NewGuid() } })
        {
            proof.Current = other;
            Check(Read() == null && !Publish(), "replaced or unknown");
            if (other != null) Check(!store.TryPublish(other, plan, result, receipt), "foreign creation");
        }
        Check(Unchanged(), "replacement never relabeled");
        proof.Current = id;
        proof.Change = true;
        Check(Read() == null, "changed during read");
        proof.Change = false;
        File.Move(file, file + ".tmp", true);
        Check(Read() == null, "interrupted");
        if (previous != null)
        {
            File.WriteAllBytes(file, previous);
            Check(Read() == null, "rollback");
        }
        File.WriteAllBytes(file, good[..^1]);
        Check(Read() == null, "truncated");
        File.WriteAllBytes(file, new byte[16385]);
        Check(Read() == null, "oversized");
        var text = System.Text.Encoding.UTF8.GetString(good);
        foreach (var forged in new[] { text.Replace($"\"Difficulty\":{d}", $"\"Difficulty\":{(d + 1) % 5}"),
            text.Replace(id.Generation.ToString(), Guid.NewGuid().ToString()), text.Insert(1, "\"Version\":1,"),
            text.Replace(op.ToString(), Guid.NewGuid().ToString()),
            text.Replace(receipt.BackupId.ToString(), Guid.NewGuid().ToString()),
            text.Replace("\"Version\":1", "\"Version\":2") })
        {
            File.WriteAllText(file, forged);
            Check(Read() == null && !Publish() && File.ReadAllText(file) == forged, "conflicting residue");
        }
        var keys = new[] { id.Generation.ToString(), op.ToString(), receipt.BackupId.ToString() };
        for (var kept = 0; kept < keys.Length; kept++)
        {
            var conflict = text;
            for (var i = 0; i < keys.Length; i++)
                if (i != kept) conflict = conflict.Replace(keys[i], Guid.NewGuid().ToString());
            Check(keys.Count(key => conflict.Contains(key)) == 1 && conflict.Contains(keys[kept]),
                $"fixture shares only identifier {kept}");
            File.WriteAllText(file, conflict);
            var originalBytes = File.ReadAllBytes(file);
            Check(Read() == null && !Publish() && File.ReadAllBytes(file).SequenceEqual(originalBytes),
                $"reject single identifier collision {kept}");
        }
        File.WriteAllBytes(file, good);
        previous = good;
        Console.WriteLine($"PASS difficulty {d}: dispose, idempotent restart, isolation, replacement, corruption");
    }
}
finally { if (replay == null) Directory.Delete(root, true); }

sealed class Proof : R.IAuthority, R.ILease
{
    internal Id? Current;
    internal bool Change, ThrowOnDispose;
    internal int Releases;
    private int reads;
    internal Func<FirstSlotOperationPlan, FirstSlotTransactionResult, FirstSlotAdapterReceipt, Id, bool>? Verify;
    public R.ILease AcquireFirstSlot() { reads = 0; return this; }
    public Id? ReadVerified() => Change && ++reads > 1 ? null : Current;
    public bool AuthenticCommit(FirstSlotOperationPlan p, FirstSlotTransactionResult r,
        FirstSlotAdapterReceipt c, Id i) => Verify?.Invoke(p, r, c, i) == true;
    public void Dispose()
    {
        Releases++;
        if (ThrowOnDispose) throw new IOException("synthetic lease release failure");
    }
}

sealed class Adapter : IFirstSlotSaveAdapter
{
    internal Guid Backup;
    internal FirstSlotAdapterReceipt? Commit;
    private static FirstSlotAdapterReceipt Ack(FirstSlotOperationPlan p, Guid b, FirstSlotReceiptPhase phase) =>
        new(p.OperationId, p.ContextId, p.NativeSlot, phase, true, "fixture", p.PolicyRequest.Binding, b,
            p.Facts.Observation!.Original);
    public Task<FirstSlotAdapterReceipt> PrepareBackupAsync(FirstSlotOperationPlan p, Guid b) =>
        Task.FromResult(Ack(p, Backup = b, FirstSlotReceiptPhase.Backup));
    public Task<FirstSlotAdapterReceipt> CommitAsync(FirstSlotOperationPlan p, Guid b) =>
        Task.FromResult(Commit = Ack(p, b, FirstSlotReceiptPhase.Commit));
}
