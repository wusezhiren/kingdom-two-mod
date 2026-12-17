using System.Security.Cryptography;
using System.Text;
using KingdomThreeIslands.Models;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;
using static KingdomThreeIslands.Models.FirstSlotBackupCoverage;

if (args.Length == 1 && args[0] == "splice") return SpliceTests.CheckInput();
if (args.Length != 0) return await SnapshotDrill.Run(args);
SpliceTests.Run();
NativeProgressTests.Run();

static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
const string global = "global-v35", target = "island-v35-c7-l10", other = "island-v35-c0-l0";
var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
int passed = 0;
try
{
    foreach (string test in new[] { "ordinary", "overwrite", "ordinary-difficulty", "overwrite-difficulty", "unknown", "temp", "case", "directory", "missing",
        "stale", "side", "nested", "same", "existing", "wrong-plan", "empty-id", "extra", "corrupt", "deleted",
        "manifest", "both", "changed-other", "new-source", "wrong-id", "selection", "read", "old", "snapshot", "hardlink",
        "source-nested", "txn-existing", "txn-missing", "txn-digest", "txn-changed", "txn-complete",
        "cloud-changed", "archive-changed", "archive-in-backup" })
    {
        void Check(bool ok) { if (!ok) throw new Exception(test); }
        var source = Directory.CreateDirectory(Path.Combine(temp, test, "original")).FullName;
        var parent = Directory.CreateDirectory(Path.Combine(temp, test, "backup")).FullName;
        string Src(string name) => Path.Combine(source, name);
        bool overwrite = test is not ("ordinary" or "ordinary-difficulty");
        File.WriteAllText(Src(global), "data");
        if (overwrite) File.WriteAllText(Src(target), "side");
        const string cloud = "steam_autocloud.vdf", archive = "global-v35.pretest-20261213-100000.bak";
        foreach (string name in new[] { other, "demo-island-v35-c7-l0", "island-v35-ch2-l0", cloud, archive })
            File.WriteAllText(Src(name), "other");
        var names = Enumerable.Range(0, 11).SelectMany(i => new[] { $"island-v35-c7-l{i}", $"island-v35-c7-l{i}-temp" });
        string digest = Hash("first-slot-sides-v1\n" + string.Concat(names.OrderBy(x => x, StringComparer.Ordinal)
            .Select(x => x + "\t" + (overwrite && x == target ? "4\t" + Hash("side") : "absent") + "\n")));
        Check(FirstSlotFileBackup.ObserveSides(source, 7) == (digest, overwrite ? 1 : 0));
        var original = new Snapshot("semantic", digest);
        var op = Guid.NewGuid();
        var selection = new object();
        FirstSlotCurrent Read(object nonce, object selected)
        {
            var binding = new Binding(op, selected, nonce);
            var path = overwrite ? CreationPath.IndependentFiveIslandOverwrite : CreationPath.Ordinary;
            EvidenceReference E(EvidencePurpose purpose) => new("trusted", "ctx", purpose, binding);
            return new(1, new(Operation.CreateModCampaign, 7, "ctx", op, 0, path, binding, SelectedDifficulty: 2), new(
                new(1, 7, E(EvidencePurpose.SlotMapping)), null, new(E(EvidencePurpose.PreserveOtherSlots)),
                new(7, E(EvidencePurpose.FirstSlotSideFiles)), new(op, 0, 10, E(EvidencePurpose.NativeSlotRange), true),
                new(op, 7, overwrite ? SlotState.Occupied : SlotState.VerifiedEmpty, 0, path,
                    E(overwrite ? EvidencePurpose.OccupiedSlot : EvidencePurpose.EmptySlot), true, original)));
        }
        int reads = 0;
        FirstSlotFileBackup? pending = null;
        CompletedFirstSlotBackup? verified = null;
        bool changed = false;
        var session = FirstSlotSession.Simulate(nonce =>
        {
            reads++;
            var state = Read(nonce, selection);
            if (pending?.PendingBackupId is Guid backupId)
            {
                if (test == "txn-changed")
                {
                    File.WriteAllText(Path.Combine(parent, backupId.ToString("N"), "files", target), "edit");
                    changed = true;
                }
                verified = pending.Verify(state, nonce, backupId);
                state = state with { Facts = state.Facts with { Backup = verified } };
            }
            return Task.FromResult<FirstSlotCurrent?>(state);
        });
        selection = session.Selection;
        var initial = Read(new object(), selection);
        FirstSlotOperationPlan Plan() => new(op, FirstSlotOperationPlan.RequiredModeId, 1, "ctx", 7,
            initial.Request, initial.Facts, overwrite ? new(initial.Request, 1, original,
                new("confirmation", "ctx", EvidencePurpose.OverwriteConfirmation, initial.Request.Binding)) : null);
        var plan = Plan();
        var scope = new Scope("ctx", 7, "original", "backup", overwrite ? new(initial.Request, initial.Facts.Mapping!, original) : null);
        var id = Guid.NewGuid();
        var root = Path.Combine(parent, id.ToString("N"));
        string Copy(string name) => Path.Combine(root, "files", name);
        bool reject = true;
        switch (test)
        {
            case "unknown": File.WriteAllText(Src("island-v35-c7-l11"), "x"); break;
            case "temp": File.WriteAllText(Src(other + "-temp"), "x"); break;
            case "case": File.WriteAllText(Src("GLOBAL-V35-temp"), "x"); break;
            case "directory": Directory.CreateDirectory(Src("island-v35-c7-l2")); break;
            case "missing": File.Delete(Src(global)); break;
            case "stale": File.WriteAllText(Src(global), "edit"); break;
            case "side": File.WriteAllText(Src(target), "edit"); break;
            case "nested": parent = Directory.CreateDirectory(Src("backup")).FullName; break;
            case "source-nested": parent = Path.GetDirectoryName(source)!; break;
            case "txn-missing": File.Delete(Src(global)); break;
            case "txn-digest": File.WriteAllText(Src(target), "edit"); break;
            case "same": parent = source; break;
            case "existing": Directory.CreateDirectory(root); break;
            case "wrong-plan": break;
            case "empty-id": id = Guid.Empty; break;
            case "hardlink":
                string link = Src("island-v35-c3-l2");
                Check(OperatingSystem.IsWindows() ? CreateHardLinkW(link, Src(global), IntPtr.Zero) : Link(Src(global), link) == 0);
                break;
            default: reject = false; break;
        }
        var adapter = new FirstSlotFileBackup(plan, source, parent,
            new(scope, "layout", LayoutKind.OrdinaryCampaignV35, Enumerable.Range(0, 11).ToArray()),
            new(scope, "limit", 11), new(4, Hash("data")));
        if (test is "unknown" or "temp" or "case" or "directory" or "missing")
        {
            bool rejected = false;
            try { FirstSlotFileBackup.ObserveSides(source, 7); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { rejected = true; }
            Check(rejected);
        }
        if (test == "side") Check(FirstSlotFileBackup.ObserveSides(source, 7).Digest != digest);
        if (test.StartsWith("txn-", StringComparison.Ordinal))
        {
            pending = adapter;
            var probe = new Probe(adapter, parent, test == "txn-existing");
            using var coordinator = new FirstSlotTransactionCoordinator(probe, session);
            var before = Capture(source);
            var result = await coordinator.StartAsync(plan);
            bool complete = test == "txn-complete";
            bool prepared = complete || test == "txn-changed";
            var expected = complete ? FirstSlotTransactionState.CommitOutcomeUnknown : prepared
                ? FirstSlotTransactionState.Rejected : FirstSlotTransactionState.BackupFailed;
            Check(result.State == expected && result.OperationId == op && coordinator.CurrentState == null);
            Check(probe.Receipt is { } r && r.BackupId != Guid.Empty && r.Success == prepared);
            Check(changed == (test == "txn-changed") && adapter.PendingBackupId == null);
            Check(complete ? verified != null && verified.BackupId == probe.Receipt!.BackupId &&
                probe.CommitId == verified.BackupId && probe.Refused : verified == null);
            if (test == "txn-existing")
                Check(!Directory.EnumerateFileSystemEntries(Path.Combine(parent, probe.Receipt!.BackupId.ToString("N"))).Any());
            void CheckCounts()
            {
                Check(reads == (prepared ? 2 : 1) && probe.Prepares == 1 && probe.Commits == (complete ? 1 : 0));
                Check(before.SequenceEqual(Capture(source)));
            }
            CheckCounts();
            Check((await coordinator.StartAsync(plan)).State == FirstSlotTransactionState.Rejected);
            CheckCounts();
            Console.WriteLine($"PASS {test}: {result.State}, commits={probe.Commits}, replay rejected");
            passed++;
            continue;
        }
        var receipt = await adapter.PrepareBackupAsync(test == "wrong-plan" ? Plan() : plan, id);
        Check(receipt.Success != reject && adapter.PendingBackupId == (reject ? (Guid?)null : id));
        if (test is "nested" or "source-nested")
            Check(!Directory.Exists(Path.Combine(parent, id.ToString("N"))));
        if (!reject)
        {
            Check(receipt.Binding == initial.Request.Binding && receipt.BackupId == id && receipt.Original == original &&
                receipt.NativeSlot == 7 && receipt.OperationId == op && receipt.Phase == FirstSlotReceiptPhase.Backup);
            Check(Directory.GetFiles(Path.Combine(root, "files")).Length == (overwrite ? 2 : 1) &&
                File.ReadAllText(Copy(global)) == "data" && File.ReadAllText(Src(other)) == "other");
            Check(!(await adapter.PrepareBackupAsync(plan, Guid.NewGuid())).Success);
            object challenge = new();
            var current = Read(challenge, test == "selection" ? new object() : selection);
            switch (test)
            {
                case "extra": File.WriteAllText(Copy(other), "x"); break;
                case "corrupt": File.WriteAllText(Copy(target), "edit"); break;
                case "deleted": File.Delete(Copy(target)); break;
                case "manifest": File.AppendAllText(Path.Combine(root, "manifest"), "x"); break;
                case "both": File.WriteAllText(Copy(global), "edit"); File.WriteAllText(Src(global), "edit"); break;
                case "changed-other": File.WriteAllText(Src(other), "edit"); break;
                case "cloud-changed": File.WriteAllText(Src(cloud), "edit"); break;
                case "archive-changed": File.WriteAllText(Src(archive), "edit"); break;
                case "archive-in-backup": File.Copy(Src(archive), Copy(archive)); break;
                case "new-source": File.WriteAllText(Src("island-v35-c7-l4"), "edit"); break;
                case "ordinary-difficulty" or "overwrite-difficulty":
                    current = current with { Request = current.Request with { SelectedDifficulty = 3 } }; break;
                case "wrong-id": id = Guid.NewGuid(); break;
                case "read": challenge = new object(); break;
                case "old": current = initial; challenge = initial.Request.Binding!.Read; break;
                case "snapshot": current = current with { Facts = current.Facts with {
                    Observation = current.Facts.Observation! with { Original = new("changed", digest) } } }; break;
            }
            var proof = adapter.Verify(current, challenge, id);
            Check((proof != null) == (test is "ordinary" or "overwrite"));
            if (proof != null) Check(proof.BackupId == id && proof.Evidence.Binding == current.Request.Binding &&
                Validate(current.Request, current.Facts with { Backup = proof }, true, plan.Intent).Allow);
            Check(adapter.PendingBackupId == null && adapter.Verify(current, challenge, id) == null);
        }
        passed++;
    }
    Console.WriteLine($"PASS {passed} synthetic scenarios");
}
finally { Directory.Delete(temp, true); }
return 0;

[System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
static extern bool CreateHardLinkW(string link, string existing, IntPtr security);
[System.Runtime.InteropServices.DllImport("libc", EntryPoint = "link")]
static extern int Link(string existing, string link);

static (string, DateTime, string)[] Capture(string source) => Directory.GetFileSystemEntries(source)
    .OrderBy(path => path, StringComparer.Ordinal)
    .Select(path => (path, File.GetLastWriteTimeUtc(path), Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))))
    .ToArray();

// Observe dispatches without synthesizing receipts or replacing either adapter phase.
sealed class Probe : IFirstSlotSaveAdapter
{
    private readonly FirstSlotFileBackup inner;
    private readonly string parent;
    private readonly bool collide;
    internal int Prepares, Commits;
    internal FirstSlotAdapterReceipt? Receipt;
    internal Guid CommitId;
    internal bool Refused;

    internal Probe(FirstSlotFileBackup inner, string parent, bool collide) =>
        (this.inner, this.parent, this.collide) = (inner, parent, collide);

    public async Task<FirstSlotAdapterReceipt> PrepareBackupAsync(FirstSlotOperationPlan plan, Guid backupId)
    {
        Prepares++;
        if (collide) Directory.CreateDirectory(Path.Combine(parent, backupId.ToString("N")));
        return Receipt = await inner.PrepareBackupAsync(plan, backupId);
    }

    public async Task<FirstSlotAdapterReceipt> CommitAsync(FirstSlotOperationPlan plan, Guid backupId)
    {
        Commits++;
        CommitId = backupId;
        try { return await inner.CommitAsync(plan, backupId); }
        catch (NotSupportedException) { Refused = true; throw; }
    }
}
