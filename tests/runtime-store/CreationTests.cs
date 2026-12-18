using System.IO.Compression;
using System.Text.Json;
using KingdomThreeIslands.Models;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;
using static KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using static KingdomThreeIslands.Models.FirstSlotCreationStore;
using static Fixture;
using Store = KingdomThreeIslands.Models.FirstSlotCreationStore;
using Outcome = KingdomThreeIslands.Models.FirstSlotRuntimeStore.Outcome;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

internal static class CreationTests
{
    private const string Context = "synthetic-v35";
    private const string Vanilla = "{ \"realStartDateTime\":67,\"biomeIndex\":4,\"challengeId\":0,\"payload\":1.00e+02 }";

    private static byte[] Pack(string document)
    {
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, true)) gzip.Write(Bytes(document));
        return stream.ToArray();
    }

    private static (FirstSlotOperationPlan Plan, FirstSlotCurrent Current, string Files) Backup(
        string target, string parent, string first, byte[] before, int difficulty, bool empty)
    {
        Guid operation = Guid.NewGuid(), backupId = Guid.NewGuid();
        var selection = new object();
        var snapshot = new Snapshot(Digest(Bytes(first)), FirstSlotFileBackup.ObserveSides(target, 0).Digest);
        var path = empty ? CreationPath.Ordinary : CreationPath.IndependentFiveIslandOverwrite;
        FirstSlotCurrent Observe(Binding b)
        {
            EvidenceReference E(EvidencePurpose purpose) => new("synthetic", Context, purpose, b);
            return new(1, new(Operation.CreateModCampaign, 0, Context, operation, 0, path, b, difficulty),
                new(new(1, 0, E(EvidencePurpose.SlotMapping)), null, new(E(EvidencePurpose.PreserveOtherSlots)),
                    new(0, E(EvidencePurpose.FirstSlotSideFiles)),
                    new(operation, 0, 10, E(EvidencePurpose.NativeSlotRange), true),
                    new(operation, 0, empty ? SlotState.VerifiedEmpty : SlotState.Occupied, 0, path,
                        E(empty ? EvidencePurpose.EmptySlot : EvidencePurpose.OccupiedSlot), true, snapshot)));
        }
        var firstRead = Observe(new(operation, selection, new()));
        var plan = new FirstSlotOperationPlan(operation, V.ModeId, 1, Context, 0, firstRead.Request, firstRead.Facts,
            empty ? null : new(firstRead.Request, 1, snapshot,
                new("confirm", Context, EvidencePurpose.OverwriteConfirmation, firstRead.Request.Binding)));
        var scope = new Scope(Context, 0, "target", "archive",
            empty ? null : new(firstRead.Request, firstRead.Facts.Mapping!, snapshot));
        var archive = new FirstSlotFileBackup(plan, target, parent,
            new(scope, "layout", LayoutKind.OrdinaryCampaignV35, Enumerable.Range(0, 11).ToArray()),
            new(scope, "table", 11), Store.Hash(before));
        if (!archive.PrepareBackupAsync(plan, backupId).GetAwaiter().GetResult().Success) throw new Exception("backup");
        var nonce = new object();
        var current = Observe(new(operation, selection, nonce));
        var proof = archive.Verify(current, nonce, backupId) ?? throw new Exception("verification");
        return (plan, current with { Facts = current.Facts with { Backup = proof } },
            Path.Combine(parent, backupId.ToString("N"), "files"));
    }

    internal static void Run(string temp)
    {
        string[] cases =
        {
            "difficulty-0", "difficulty-1", "difficulty-2", "difficulty-3", "difficulty-4", "empty", "inactive",
            "untrusted", "lost", "foreign-native", "changed-native", "invalid-first", "changed-first",
            "other-slot", "no-backup", "backup-id", "operation", "environment", "challenge", "difficulty",
            "earlier-binding", "missing-manifest", "changed-manifest", "changed-archive", "other-root",
            "changed-global", "key-collision", "later-island", "completed", "bad-progress", "raw-native",
            "forward-stage", "forward-dispatched", "partial-stage", "back-stage", "back-dispatched",
            "no-undo-lease", "other-undo", "stale-undo", "aliased-undo", "changed-undo", "changed-original",
            "reused-backup", "undo-foreign", "restore-collision", "side", "after-side", "matching-pair",
            "replaced-old-pair", "replaced-new-pair"
        };
        foreach (string test in cases)
        {
            void Check(bool ok, string stage) { if (!ok) throw new Exception($"creation {test} {stage}"); }
            string root = Directory.CreateDirectory(Path.Combine(temp, "create-" + test)).FullName;
            string target = Directory.CreateDirectory(Path.Combine(root, "source")).FullName;
            string archive = Directory.CreateDirectory(Path.Combine(root, "archives")).FullName;
            string PathIn(string name) => Path.Combine(target, name);
            const string global = "global-v35";
            string live = PathIn(global);
            byte[] Original() => File.ReadAllBytes(live);
            int difficulty = test.StartsWith("difficulty-") ? test[^1] - '0' : 2;
            string old = test == "empty" ? Vanilla.Replace("67", "0") : Vanilla;
            string before = Fixture.Global(old, "latest");
            if (test == "inactive") before = before.Replace("\"_currentCampaign\":0", "\"_currentCampaign\":1");
            byte[] packed = Pack(before);
            File.WriteAllBytes(live, packed);
            const string side = "island-v35-c7-l0";
            File.WriteAllText(PathIn(side), "independent");
            var (plan, current, files) = Backup(target, archive, old, packed, difficulty, test == "empty");
            var id = new Identity(new(V.ModeId, Guid.NewGuid(), 1, 437, "test"), difficulty, 0, Context, 0,
                Guid.NewGuid(), plan.OperationId, current.Facts.Backup!.BackupId);
            var game = V.Start(id.Owner, 1, new(V.Technology.Wood, id.Owner.CursedBaseline));
            if (test == "completed") game = game.ObserveIsland(id.Owner, 1, "done", true);
            if (test == "later-island") game = game.Sail(id.Owner, 1, 2, true, V.Outcome.Arrived);
            if (test == "difficulty-3") game = game.ObserveIsland(id.Owner, 1, "inventory", false);
            string fresh = Entry(game, id, "world");
            if (test == "key-collision") fresh = fresh.Replace("9000", "9001");
            string entryHash = Digest(Bytes(fresh)), oldHash = Digest(Bytes(old));
            byte[] native = Pack(Fixture.Global(fresh, "donor"));
            byte[] result = Candidate(packed, native, oldHash, entryHash)!;
            var p = new Proof(target, plan, current, files, id, Store.Hash(packed), Store.Hash(native),
                new(Store.Hash(result), entryHash, Digest(FiveIslandProgressDocument.Encode(id, game))));
            string backup = Path.Combine(files, global);
            string manifest = Path.Combine(Directory.GetParent(files)!.FullName, "manifest");
            string Pending(Guid key) => PathIn($"global-v35.kti5-{key:N}.tmp");
            string[] Capture() => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .OrderBy(path => path).Select(path => path + Digest(File.ReadAllBytes(path))).ToArray();
            int reads = 0;
            Proof? Verify()
            {
                int n = ++reads;
                if (test == "untrusted" || n == 3 && test == "lost" ||
                    n == 4 && test == "forward-stage" || n == 5 && test == "forward-dispatched") return null;
                return p;
            }
            Store New() => new(target, () => p);
            bool accept = false;
            switch (test)
            {
                case "untrusted": case "lost": case "inactive": case "key-collision": case "later-island": case "completed": break;
                case "foreign-native": p = p with { Native = Store.Hash(packed) }; break;
                case "changed-native": native[^1] ^= 1; break;
                case "invalid-first": p = p with { Created = p.Created with { FirstDigest = oldHash } }; break;
                case "changed-first": File.WriteAllBytes(live, Pack(before.Replace("67", "77"))); break;
                case "other-slot": p = p with { Current = current with { UiSlot = 2 } }; break;
                case "no-backup": p = p with { Current = current with { Facts = current.Facts with { Backup = null } } }; break;
                case "backup-id": p = p with { Campaign = id with { BackupId = Guid.NewGuid() } }; break;
                case "operation": p = p with { Campaign = id with { OperationId = Guid.NewGuid() } }; break;
                case "environment": p = p with { Campaign = id with { EnvironmentId = "alien" } }; break;
                case "challenge": p = p with { Campaign = id with { Challenge = 1 } }; break;
                case "difficulty": p = p with { Campaign = id with { Difficulty = 4 } }; break;
                case "earlier-binding": p = p with { Current = current with { Request = plan.PolicyRequest } }; break;
                case "missing-manifest": File.Delete(manifest); break;
                case "changed-manifest": File.AppendAllText(manifest, "altered"); break;
                case "changed-archive": File.WriteAllBytes(backup, native); break;
                case "matching-pair":
                    var edited = Pack(before.Replace("1.230e+02", "123"));
                    File.WriteAllBytes(backup, edited);
                    File.WriteAllBytes(live, edited);
                    p = p with { Original = Store.Hash(edited), Created = p.Created with
                        { Packed = Store.Hash(Candidate(edited, native, oldHash, entryHash)!) } };
                    break;
                case "other-root": p = p with { Directory = archive }; break;
                case "changed-global": File.WriteAllBytes(live, Pack(before.Replace("1.230e+02", "123"))); break;
                case "bad-progress": p = p with { Created = p.Created with { ProgressDigest = oldHash } }; break;
                case "raw-native": p = p with { Created = p.Created with { Packed = Store.Hash(native) } }; break;
                case "side": File.WriteAllText(PathIn("island-v35-c0-l0"), "external"); break;
                case "partial-stage": File.WriteAllBytes(Pending(plan.OperationId), result[..^2]); break;
                default: accept = true; break;
            }
            var initial = Capture();
            var create = new Store(target, Verify);
            Check(New().Read(p) == null, "nothing committed");
            var status = create.Commit(p, native);
            if (!accept)
            {
                Check(status == Outcome.Rejected, "reject");
                if (test == "partial-stage") Check(New().Recover(p) == Outcome.Unknown, "keep partial");
                Check(Capture().SequenceEqual(initial), "forward untouched");
                continue;
            }
            if (test is "forward-stage" or "forward-dispatched")
            {
                bool done = test == "forward-dispatched";
                Check(status == Outcome.Unknown && New().Recover(p) == (done ? Outcome.Committed : Outcome.Uncommitted),
                    "forward interruption");
                Check(!File.Exists(Pending(plan.OperationId)) && Original().SequenceEqual(done ? result : packed), "resolve");
                continue;
            }
            var committed = New().Read(p);
            Check(status == Outcome.Committed && Original().SequenceEqual(result) &&
                committed != null && committed.SequenceEqual(Bytes(before.Replace(old, fresh))), "first only");
            Check(New().Commit(p, native) == Outcome.Rejected && New().Recover(p) == Outcome.Committed, "no replay");
            Check(File.ReadAllBytes(backup).SequenceEqual(packed), "verified backup");

            // Change all nine siblings, a visibility key, shared fields and layout
            // after creation. Restoring the entire archive would lose all of these.
            string latest = Fixture.Global(fresh, "newer").Replace("9004", "9994").Replace("1.230e+02", "123.0");
            if (test == "restore-collision") latest = latest.Replace("9001", "67").Replace("67,\"biomeIndex\":2", "67,\"biomeIndex\":4");
            byte[] currentPacked = Pack(latest);
            File.WriteAllBytes(live, currentPacked);
            Check(New().Read(p) == null && New().Recover(p) == Outcome.Unknown, "original receipt expired");
            string expected = latest.Replace(fresh, old);
            byte[] reverse = Candidate(currentPacked, packed, entryHash, oldHash)!;
            var (otherPlan, otherCurrent, otherFiles) = Backup(target, archive, fresh, currentPacked, difficulty, false);
            var u = new Undo(p, otherPlan, otherCurrent, otherFiles, Store.Hash(currentPacked), Store.Hash(reverse));
            int checks = 0;
            Undo? Authorize()
            {
                int n = ++checks;
                if (test == "no-undo-lease" || n == 4 && test == "back-stage" || n == 5 && test == "back-dispatched") return null;
                if (test == "other-undo") return u with { Latest = Store.Hash(packed) };
                return u;
            }
            Store Again() => new(target, () => p, () => u);
            bool reject = true;
            switch (test)
            {
                case "no-undo-lease": case "other-undo": case "restore-collision": break;
                case "stale-undo": File.WriteAllBytes(live, Pack(latest.Replace("9994", "9914"))); break;
                case "aliased-undo": u = u with { BackupDirectory = p.BackupDirectory }; break;
                case "changed-undo": File.WriteAllBytes(Path.Combine(otherFiles, global), native); break;
                case "changed-original": File.WriteAllBytes(backup, native); break;
                case "replaced-old-pair":
                    var altered = Pack(before.Replace("1.230e+02", "123"));
                    File.WriteAllBytes(backup, altered);
                    p = p with { Original = Store.Hash(altered) };
                    u = u with { Creation = p };
                    break;
                case "replaced-new-pair":
                    var editedLatest = Pack(latest.Replace("123.0", "123.00"));
                    File.WriteAllBytes(Path.Combine(otherFiles, global), editedLatest);
                    File.WriteAllBytes(live, editedLatest);
                    u = u with { Latest = Store.Hash(editedLatest),
                        Restored = Store.Hash(Candidate(editedLatest, packed, entryHash, oldHash)!) };
                    break;
                case "reused-backup": u = u with { Plan = plan, Current = current, BackupDirectory = files }; break;
                case "undo-foreign": File.WriteAllBytes(live, Pack(latest.Replace(fresh, Vanilla.Replace("67", "89")))); break;
                case "after-side": File.WriteAllText(PathIn("island-v35-c0-l0"), "external"); break;
                default: reject = false; break;
            }
            var untouched = Capture();
            var rollback = new Store(target, () => p, Authorize);
            Check(Again().ReadRollback(u) == null, "undo not committed");
            var restored = rollback.Rollback(u);
            if (reject)
            {
                Check(restored == Outcome.Rejected && Capture().SequenceEqual(untouched), "reverse untouched");
                continue;
            }
            if (test is "back-stage" or "back-dispatched")
            {
                bool done = test == "back-dispatched";
                Check(restored == Outcome.Unknown && Again().RecoverRollback(u) == (done ? Outcome.Committed : Outcome.Uncommitted),
                    "reverse interruption");
                Check(!File.Exists(Pending(otherPlan.OperationId)) &&
                    Original().SequenceEqual(done ? reverse : currentPacked), "resolve reverse");
                continue;
            }
            var undoData = Again().ReadRollback(u);
            Check(restored == Outcome.Committed && undoData != null && undoData.SequenceEqual(Bytes(expected)) &&
                Original().SequenceEqual(reverse) && !reverse.SequenceEqual(packed), "latest preserved");
            Check(Again().Rollback(u) == Outcome.Rejected && Again().RecoverRollback(u) == Outcome.Committed, "undo once");
            using var originalRows = JsonDocument.Parse(latest);
            using var now = JsonDocument.Parse(undoData!);
            for (int i = 1; i < 10; i++)
                Check(originalRows.RootElement.GetProperty("campaigns")[i].GetRawText() ==
                    now.RootElement.GetProperty("campaigns")[i].GetRawText(), "independent sibling");
            Check(File.ReadAllBytes(backup).SequenceEqual(packed) &&
                File.ReadAllBytes(Path.Combine(otherFiles, global)).SequenceEqual(currentPacked) &&
                File.ReadAllText(PathIn(side)) == "independent", "archives and side preserved");
        }
        Console.WriteLine($"PASS creation and targeted undo {cases.Length} synthetic cases, independent readback and interruptions");
    }
}
