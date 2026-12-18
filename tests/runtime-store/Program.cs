using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using KingdomThreeIslands.Models;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;
using static KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using static KingdomThreeIslands.Models.FirstSlotRuntimeStore;
using Store = KingdomThreeIslands.Models.FirstSlotRuntimeStore;
using static Fixture;

static byte[] Pack(byte[] data)
{
    using var output = new MemoryStream();
    using (var zip = new GZipStream(output, CompressionLevel.Fastest, true)) zip.Write(data);
    return output.ToArray();
}
static Fingerprint Hash(byte[] data) => new(data.Length, Digest(data));

// Exercise the existing archive format and its fresh-read verification. The
// simulated creation policy here is for producing a synthetic archive only.
static Proof BackedUp(Proof p)
{
    string context = p.Campaign.EnvironmentId;
    var snapshot = p.Backup.Original;
    Guid operation = p.Request.OperationId, id = p.Backup.BackupId;
    const CreationPath path = CreationPath.IndependentFiveIslandOverwrite;
    FirstSlotCurrent FactsAt(Binding read)
    {
        EvidenceReference Evidence(EvidencePurpose purpose) => p.Mapping.Evidence with { Purpose = purpose, Binding = read };
        return new(1, new(Operation.CreateModCampaign, 0, context, operation, 0, path, read, p.Campaign.Difficulty),
            new(new(1, 0, Evidence(EvidencePurpose.SlotMapping)), null, new(Evidence(EvidencePurpose.PreserveOtherSlots)),
                new(0, Evidence(EvidencePurpose.FirstSlotSideFiles)),
                new(operation, 0, 10, Evidence(EvidencePurpose.NativeSlotRange), true),
                new(operation, 0, SlotState.Occupied, 0, path, Evidence(EvidencePurpose.OccupiedSlot), true, snapshot)));
    }
    var initial = FactsAt(new(operation, p.Request.Selection, new()));
    var plan = new FirstSlotOperationPlan(operation, FirstSlotOperationPlan.RequiredModeId, 1, context, 0,
        initial.Request, initial.Facts, new(initial.Request, 1, snapshot,
            new("fixture", context, EvidencePurpose.OverwriteConfirmation, initial.Request.Binding)));
    var scope = new Scope(context, 0, "target", "archive", new(initial.Request, initial.Facts.Mapping!, snapshot));
    var archive = new FirstSlotFileBackup(plan, p.Directory, p.BackupDirectory,
        new(scope, "layout", FirstSlotBackupCoverage.LayoutKind.OrdinaryCampaignV35, Enumerable.Range(0, 11).ToArray()),
        new(scope, "limit", 11), p.Before.Packed);
    if (!archive.PrepareBackupAsync(plan, id).GetAwaiter().GetResult().Success) throw new Exception("backup");
    var proof = archive.Verify(FactsAt(p.Request), p.Request.Read, id) ?? throw new Exception("backup verification");
    return p with { Backup = proof, BackupDirectory = Path.Combine(p.BackupDirectory, id.ToString("N"), "files") };
}

var tests = new List<string>
{
    "verified-backup", "commit", "unchanged-progress", "before", "after", "after-stage", "orphan", "partial", "alien",
    "invalid-lease", "new-selection", "lost-before-stage", "lost-before-replace", "lost-after-replace",
    "threw-before-replace", "threw-after-replace", "stale-before-replace", "stale-after-replace",
    "stage-changed", "backup-changed", "new-side", "reentrant", "cleanup-race", "cleanup-lost",
    "wrong-ui", "wrong-index", "wrong-purpose", "wrong-context", "wrong-binding", "wrong-id",
    "wrong-owner", "wrong-challenge", "wrong-difficulty", "creation-operation", "empty-operation",
    "empty-backup", "creation-backup", "backup-slot", "backup-binding", "backup-content", "backup-sides",
    "missing-backup", "missing-target", "changed-target", "changed-backup", "extra-backup", "same-root",
    "relative-root", "other-root", "unknown-file", "global-temp", "side", "hardlink", "stage-hardlink",
    "old-progress", "new-progress", "first", "packed", "tampered", "concat", "crc", "size", "truncated",
    "trailing", "header", "padded-stream", "empty-stream", "shared", "sibling", "no-change",
    "identity-key", "world", "duplicate", "recovery-sibling", "recovery-shared"
};
for (int i = 1; i <= 5; i++)
    for (int difficulty = 0; difficulty <= 4; difficulty++)
        tests.Add($"round-{i}-{difficulty}");
string temp = Path.GetFullPath(Path.Combine(Path.GetTempPath(), $"ktc-store-{Guid.NewGuid():N}"));
if (Directory.Exists(temp)) throw new IOException();
Directory.CreateDirectory(temp);
try
{
    foreach (string test in tests)
    {
        void Check(bool ok, string point = "") { if (!ok) throw new Exception($"{test} {point}"); }
        bool round = test.StartsWith("round-", StringComparison.Ordinal);
        var f = new Fixture(round ? test[6] - '0' : 1, round ? test[8] - '0' : 2, test != "unchanged-progress");
        int observed = 0;
        f.DuringRead = () => observed++;
        f.Frozen = SHA256.HashData(Bytes(f.Output));
        var merged = f.Run();
        Check(observed > 0 && merged != null && merged.SequenceEqual(Bytes(f.Expected)), "merge");
        byte[] before = Pack(Bytes(f.Latest)), candidate = Pack(merged!);
        string root = Directory.CreateDirectory(Path.Combine(temp, test)).FullName;
        string target = Directory.CreateDirectory(Path.Combine(root, "target")).FullName;
        string archive = Directory.CreateDirectory(Path.Combine(root, "archive")).FullName;
        string live = Path.Combine(target, "global-v35");
        string Src(string name) => Path.Combine(target, name);
        File.WriteAllBytes(live, before);
        string[] extras = { "island-v35-c1-l0", "island-v35-c9-l10", "demo-island-v35-c0-l1",
            "island-v35-ch2-l0", "steam_autocloud.vdf", "global-v35.pretest-20261213-100000.bak" };
        foreach (var name in extras) File.WriteAllText(Src(name), "independent");
        var mapping = f.Selected.Request.Panel.Mapping!;
        var binding = mapping.Evidence.Binding!;
        Guid operation = binding.OperationId;
        var snapshot = new Snapshot(f.Selected.FirstDigest, FirstSlotFileBackup.ObserveSides(target, 0).Digest);
        var backup = new CompletedFirstSlotBackup(0, mapping.Evidence with { Purpose = EvidencePurpose.FirstSlotBackup },
            Guid.NewGuid(), snapshot);
        var p = new Proof(target, f.Id, mapping, binding, backup, archive,
            new(Hash(before), snapshot.ContentDigest, f.Selected.PreviousProgress),
            new(Hash(candidate), Digest(Bytes(f.NewEntry)), f.Selected.CurrentProgress));
        if (test == "verified-backup") p = BackedUp(p);
        string saved = Path.Combine(p.BackupDirectory, "global-v35");
        if (test != "verified-backup") File.WriteAllBytes(saved, before);
        string stage = Src($"global-v35.kti5-{operation:N}.tmp");
        string stale = f.Expected.Replace("9001", "9101");
        byte[] unrelated = Pack(Bytes(stale));
        Check(!unrelated.SequenceEqual(candidate), "stale witness");
        void AssertFiles(byte[] expected, bool residue = false)
        {
            Check(File.ReadAllBytes(live).SequenceEqual(expected), "live");
            Check(File.Exists(stage) == residue, "stage");
            Check(File.ReadAllBytes(saved).SequenceEqual(before), "archive");
            Check(extras.All(name => File.ReadAllText(Src(name)) == "independent"), "extras");
        }
        Store Fresh() => new(target, () => p);
        if (round || test is "commit" or "unchanged-progress" or "verified-backup")
        {
            var store = Fresh();
            Check(store.Read(p)!.SequenceEqual(Bytes(f.Latest)), "initial read");
            Check(store.Commit(p, candidate) == Outcome.Committed, "commit");
            AssertFiles(candidate);
            Check(store.Commit(p, candidate) == Outcome.Rejected && Fresh().Commit(p, candidate) == Outcome.Rejected, "replay");
            var read = Fresh().Read(p)!;
            Check(read.SequenceEqual(merged!), "reopen");
            using var old = JsonDocument.Parse(f.Latest);
            using var next = JsonDocument.Parse(read);
            for (int i = 1; i <= 9; i++)
                Check(old.RootElement.GetProperty("campaigns")[i].GetRawText() ==
                    next.RootElement.GetProperty("campaigns")[i].GetRawText(), "later row");
            var fresh = new Binding(operation, new object(), new object());
            p = p with
            {
                Request = fresh,
                Mapping = p.Mapping with { Evidence = p.Mapping.Evidence with { Binding = fresh } },
                Backup = p.Backup with { Evidence = p.Backup.Evidence with { Binding = fresh } }
            };
            Check(Fresh().Recover(p) == Outcome.Committed, "restart");
            AssertFiles(candidate);
            continue;
        }

        if (test is "before" or "after" or "after-stage" or "orphan")
        {
            bool after = test.StartsWith("after", StringComparison.Ordinal);
            if (after) File.WriteAllBytes(live, candidate);
            if (test is "orphan" or "after-stage")
            {
                File.WriteAllBytes(stage, candidate);
                Check(Fresh().Read(p) == null && Fresh().Commit(p, candidate) == Outcome.Rejected, "occupied");
                AssertFiles(after ? candidate : before, true);
            }
            for (int i = 0; i < 2; i++)
                Check(Fresh().Recover(p) == (after ? Outcome.Committed : Outcome.Uncommitted), "resolve");
            AssertFiles(after ? candidate : before);
            continue;
        }

        int reads = 0;
        Store? guarded = null;
        guarded = new(target, () =>
        {
            reads++;
            if (test == "invalid-lease" || (reads == 2 && test is "lost-before-stage" or "cleanup-lost") ||
                (reads == 3 && test == "lost-before-replace") || (reads == 4 && test == "lost-after-replace")) return null;
            if (reads == 2 && test == "new-selection")
                return p with { Request = new(operation, new object(), binding.Read) };
            if (reads == 2 && test == "cleanup-race") File.WriteAllBytes(stage, unrelated);
            if (reads == 3)
            {
                if (test == "threw-before-replace") throw new IOException();
                if (test == "stale-before-replace") File.WriteAllBytes(live, unrelated);
                if (test == "stage-changed") File.WriteAllBytes(stage, unrelated);
                if (test == "backup-changed") File.WriteAllBytes(saved, unrelated);
                if (test == "new-side") File.WriteAllText(Src("island-v35-c0-l1"), "transient");
                if (test == "reentrant") guarded!.Commit(p, candidate);
            }
            if (reads == 4 && test == "threw-after-replace") throw new IOException();
            if (reads == 4 && test == "stale-after-replace") File.WriteAllBytes(live, unrelated);
            return p;
        });
        if (test is "invalid-lease" or "new-selection" or "lost-before-stage")
        {
            Check(guarded.Commit(p, candidate) == Outcome.Rejected);
            AssertFiles(before);
            continue;
        }
        if (test is "lost-before-replace" or "lost-after-replace" or "threw-before-replace" or
            "threw-after-replace" or "stale-before-replace" or "stale-after-replace" or "stage-changed" or
            "backup-changed" or "new-side" or "reentrant")
        {
            Check(guarded.Commit(p, candidate) == Outcome.Unknown, "status");
            bool after = test.EndsWith("after-replace", StringComparison.Ordinal);
            bool staleData = test.StartsWith("stale-", StringComparison.Ordinal);
            byte[] expected = staleData ? unrelated : after ? candidate : before;
            Check(File.ReadAllBytes(live).SequenceEqual(expected) && File.Exists(stage) != after, "interrupted");
            bool conflict = staleData || test is "stage-changed" or "backup-changed" or "new-side";
            Check(Fresh().Recover(p) == (conflict ? Outcome.Unknown : after ? Outcome.Committed : Outcome.Uncommitted), "resolve");
            Check(File.ReadAllBytes(live).SequenceEqual(expected) && File.Exists(stage) == (!after && conflict), "recovered");
            continue;
        }
        if (test is "cleanup-lost" or "cleanup-race")
        {
            File.WriteAllBytes(stage, candidate);
            Check(guarded.Recover(p) == Outcome.Unknown && File.ReadAllBytes(stage)
                .SequenceEqual(test == "cleanup-race" ? unrelated : candidate));
            AssertFiles(before, true);
            continue;
        }

        void Payload(string document, string? first = null)
        {
            candidate = Pack(Bytes(document));
            p = p with { After = p.After with { FirstDigest = Digest(Bytes(first ?? f.NewEntry)) } };
        }
        void ReplaceFirst(string changed) => Payload(Fixture.Global(changed, "latest"), changed);
        switch (test)
        {
            case "wrong-ui": p = p with { Mapping = mapping with { UiSlot = 2 } }; break;
            case "wrong-index": p = p with { Mapping = mapping with { NativeSlot = 1 } }; break;
            case "wrong-purpose": p = p with { Mapping = mapping with { Evidence = backup.Evidence } }; break;
            case "wrong-context": p = p with { Mapping = mapping with { Evidence = mapping.Evidence with { ContextId = "alien" } } }; break;
            case "wrong-binding": p = p with { Request = new(operation, binding.Selection, binding.Read) }; break;
            case "wrong-id": p = p with { Campaign = f.Id with { Generation = Guid.NewGuid() } }; break;
            case "wrong-owner": p = p with { Campaign = f.Id with { Owner = f.Id.Owner with { UiSlot = 2 } } }; break;
            case "wrong-challenge": p = p with { Campaign = f.Id with { Challenge = 1 } }; break;
            case "wrong-difficulty": p = p with { Campaign = f.Id with { Difficulty = 3 } }; break;
            case "creation-operation": p = p with { Campaign = f.Id with { OperationId = operation } }; break;
            case "empty-operation": p = p with { Request = new(Guid.Empty, binding.Selection, binding.Read) }; break;
            case "empty-backup": p = p with { Backup = backup with { BackupId = Guid.Empty } }; break;
            case "creation-backup": p = p with { Backup = backup with { BackupId = f.Id.BackupId } }; break;
            case "backup-slot": p = p with { Backup = backup with { NativeSlot = 1 } }; break;
            case "backup-binding": p = p with { Backup = backup with { Evidence = backup.Evidence with { Binding = null } } }; break;
            case "backup-content": p = p with { Backup = backup with { Original = snapshot with { ContentDigest = p.After.FirstDigest } } }; break;
            case "backup-sides": p = p with { Backup = backup with { Original = snapshot with { SideManifestDigest = p.After.FirstDigest } } }; break;
            case "missing-backup": File.Delete(saved); break;
            case "missing-target": File.Delete(live); break;
            case "changed-backup": File.WriteAllBytes(saved, unrelated); break;
            case "changed-target": File.WriteAllBytes(live, unrelated); break;
            case "extra-backup": File.WriteAllText(Path.Combine(archive, "alien"), "alien"); break;
            case "same-root": p = p with { BackupDirectory = target }; break;
            case "relative-root": p = p with { Directory = "." }; break;
            case "other-root": p = p with { Directory = archive }; break;
            case "unknown-file": File.WriteAllBytes(Src("global-v36"), candidate); break;
            case "global-temp": File.WriteAllBytes(Src("global-v35-temp"), candidate); break;
            case "side": File.WriteAllText(Src("island-v35-c0-l10"), "old"); break;
            case "hardlink": MakeLink(Src("island-v35-c4-l2"), live); break;
            case "stage-hardlink": File.WriteAllBytes(stage, candidate); MakeLink(Src("island-v35-c4-l2"), stage); break;
            case "partial": File.WriteAllBytes(stage, candidate[..^1]); break;
            case "alien": File.WriteAllBytes(Src($"global-v35.kti5-{Guid.NewGuid():N}.tmp"), candidate); break;
            case "old-progress": p = p with { Before = p.Before with { ProgressDigest = p.After.ProgressDigest } }; break;
            case "new-progress": p = p with { After = p.After with { ProgressDigest = p.Before.ProgressDigest } }; break;
            case "first": p = p with { After = p.After with { FirstDigest = Digest(unrelated) } }; break;
            case "packed": p = p with { After = p.After with { Packed = Hash(unrelated) } }; break;
            case "tampered": candidate[2] ^= 1; break;
            case "concat": candidate = Pack(Array.Empty<byte>()).Concat(candidate).ToArray(); break;
            case "crc": candidate[^8] ^= 1; break;
            case "size": candidate[^1] = 0x7f; break;
            case "truncated": candidate = candidate[..^1]; break;
            case "trailing": candidate = candidate.Concat(candidate[^8..]).ToArray(); break;
            case "header": candidate[3] |= 0x80; break;
            case "padded-stream": candidate = candidate[..^8].Append((byte)0).Concat(candidate[^8..]).ToArray(); break;
            case "empty-stream": candidate = candidate[..10].Concat(candidate[^8..]).ToArray(); break;
            case "shared": case "recovery-shared": Payload(f.Expected.Replace("1.230e+02", "123")); break;
            case "sibling": case "recovery-sibling": Payload(stale); break;
            case "no-change": candidate = before; break;
            case "identity-key": ReplaceFirst(f.NewEntry.Replace("9000", "9009")); break;
            case "world": ReplaceFirst(f.NewEntry.Replace("\"saved\"", "\"\"")); break;
            case "duplicate": ReplaceFirst(f.NewEntry.Replace("\"reign\":4", "\"reign\":4,\"reign\":4")); break;
            default: throw new Exception("Missing case");
        }
        if (test != "packed") p = p with { After = p.After with { Packed = Hash(candidate) } };
        if (test.StartsWith("recovery-", StringComparison.Ordinal)) File.WriteAllBytes(live, candidate);
        string[] Capture() => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .OrderBy(s => s).Select(path => path + Digest(File.ReadAllBytes(path))).ToArray();
        var initial = Capture();
        Check(Fresh().Commit(p, candidate) == Outcome.Rejected, "rejected");
        if (test is "stage-hardlink" or "partial" or "alien" or "changed-target" or "side" or
            "recovery-shared" or "recovery-sibling" or "wrong-ui" or "wrong-id" or "changed-backup")
            Check(Fresh().Recover(p) == Outcome.Unknown && Fresh().Read(p) == null, "unverified recovery");
        Check(Capture().SequenceEqual(initial), "no change");
    }
    Console.WriteLine($"PASS runtime store {tests.Count} synthetic cases, five islands, five difficulties, nine later slots preserved");
    CreationTests.Run(temp);
}
finally
{
    var folder = new DirectoryInfo(temp);
    if (folder.Parent!.FullName == Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) &&
        folder.Name.StartsWith("ktc-store-", StringComparison.Ordinal) && folder.LinkTarget == null)
        folder.Delete(true);
}

static void MakeLink(string path, string source)
{
    if (!(OperatingSystem.IsWindows() ? CreateHardLinkW(path, source, IntPtr.Zero) : Link(source, path) == 0))
        throw new IOException();
}
[DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
static extern bool CreateHardLinkW(string path, string source, IntPtr security);
[DllImport("libc", EntryPoint = "link")]
static extern int Link(string source, string path);
