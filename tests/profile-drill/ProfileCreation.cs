#if PRIVATE_BLOCK_DRILL
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using UnityEngine;
using static KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    private sealed record CreationReceipt(int Version, Identity Campaign, byte[] Digest, string Before, string After);

    // Selector only. The launcher pins the completed round and receipt after the creating process exits.
    private void ResumeCreation(WorldTransfer transfer, B.Span edges, B.Span[] obstacles)
    {
        var parent = Directory.GetParent(transfer.FileName)!;
        var cmd = new FileInfo(Path.Combine(parent.FullName, "creation-resume.txt"));
        if (!cmd.Exists) return;
        stage = "creation-restart";
        if (cmd.LinkTarget != null || cmd.Length != 97 || !ProfileDrill.ReadyForBlocks) throw new IOException();
        var fields = File.ReadAllText(cmd.FullName, Encoding.ASCII).Split(' ');
        if (fields is not [_, { Length: 64 }] || !Guid.TryParseExact(fields[0], "N", out var round) ||
            round == Guid.Empty || round == transfer.Round) throw new InvalidDataException();
        var root = Path.Combine(parent.Parent!.FullName, $"round-{round:N}", "creation");
        byte[] Read(string name)
        {
            var file = new FileInfo(Path.Combine(root, name));
            ProfileFixture.CheckFolder(file.DirectoryName!);
            if (file.LinkTarget != null || file.Length is <= 0 or > 16384) throw new IOException();
            return File.ReadAllBytes(file.FullName);
        }
        var bytes = Read("receipt.json");
        if (Convert.ToHexString(SHA256.HashData(bytes)) != fields[1]) throw new InvalidDataException();
        var receipt = JsonSerializer.Deserialize<CreationReceipt>(bytes);
        if (receipt is not { Version: 1, Digest.Length: 32, Campaign: {
                EnvironmentId: "private-start", Difficulty: 2, NativeSlot: 0 } id } || !FiveIslandResumeIdentity.Valid(id) ||
            !bytes.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(receipt)) ||
            !Read(Path.Combine("identity", "five-island-ui1.json")).SequenceEqual(
                JsonSerializer.SerializeToUtf8Bytes(new { Version = 1, Campaign = id }))) throw new InvalidDataException();
        stage = "creation-splice";
        var backup = ProfileFixture.Input(Path.Combine(root, "archive", id.BackupId.ToString("N"), "files", ProfileFixture.Global),
            receipt.Before);
        var created = ProfileFixture.Input(Path.Combine(root, "result", ProfileFixture.Global), receipt.After);
        if (!Splice.Verify(backup, created, 0, 10, FirstDigest(backup), FirstDigest(created)) ||
            !FiveIslandWorldInventory.Valid(created, id, receipt.Digest) ||
            !Splice.TryReadEntry(created, 0, 10, out var first)) throw new InvalidDataException();
        stage = "creation-decode";
        var row = JsonUtility.FromJson(new UTF8Encoding(false, true).GetString(first),
            Il2CppType.Of<CampaignSaveData>()).Cast<CampaignSaveData>();
        var game = FiveIslandNativeProgress.Restore(new(1, 0, row.challengeId, (int)row.difficultyLevel, row.currentLand,
            row.maxIslands), id, row.customChallengeSettingsString, receipt.Digest) ?? throw new InvalidDataException();
        CampaignProgressAdapter.CheckMenu(row, game);
        var data = row.GetIsland(0);
        Creation.CheckStart(data, game);
        var layout = RouteLayout(game, 1);
        var saved = ReadPrimaries(game, 1, data);
        if (!ProfileDrill.ReadyForBlocks) throw new InvalidOperationException();
        var rebuilt = CloneBlocks(game, id.Owner, layout, MeasurePrimaries(layout, out _), saved.Reverse().ToArray(),
            edges, obstacles, data);
        if (rebuilt.Count != 8 || !ProfileDrill.ReadyForBlocks ||
            !ReadPrimaries(game, 1, data).SequenceEqual(saved)) throw new InvalidDataException();
        log.LogInfo("Creation restart PASS firstOnly=true primaries=8 chest=3 inactive=true live=false");
    }

    // The loaded campaign is only a witness. Create on a new native roster after verifying the private backup.
    internal static void CheckCreation(ProfileFixture source, Func<bool> current, Action<string> note)
    {
        var parent = Directory.GetParent(source.Folder)!;
        var command = new FileInfo(Path.Combine(parent.FullName, "creation-source.txt"));
        if (!command.Exists) return;
        if (!source.Restore || command.LinkTarget != null || command.Length != 97) throw new IOException();
        var fields = File.ReadAllText(command.FullName, Encoding.ASCII).Split(' ');
        if (fields is not [_, { Length: 64 }] || !Guid.TryParseExact(fields[0], "N", out var round) ||
            round == Guid.Empty || parent.Name == $"round-{round:N}") throw new InvalidDataException();
        var export = Path.Combine(parent.Parent!.FullName, $"round-{round:N}");
        ProfileFixture.CheckFolder(export);
        var transfer = new WorldTransfer(Path.Combine(export, "start-fixture.json"), round, fields[1]);
        var test = new Creation(source, current, Path.Combine(parent.FullName, "creation"));
        try { test.Run(transfer); }
        catch (Exception error)
        {
            note($"creation rejected stage={test.Step} type={error.GetType().Name}");
            throw;
        }
        note("creation PASS backup=true native=1 firstOnly=true primaries=8 resume=true replay=false live=false");
    }

    private sealed class Creation(ProfileFixture source, Func<bool> current, string root)
        : IFirstSlotSaveAdapter, FiveIslandResumeIdentity.IAuthority
    {
        private const string Context = "private-start";
        private const string Global = ProfileFixture.Global;
        private readonly Guid operation = Guid.NewGuid();
        private readonly int thread = Environment.CurrentManagedThreadId;
        private readonly IntPtr[] live = Enumerable.Range(0, 10).Select(i => GlobalSaveData._loaded.campaigns[i].Pointer).ToArray();
        private readonly string resultDir = Path.Combine(root, "result");
        private readonly string archive = Path.Combine(root, "archive");
        private readonly string sidecar = Path.Combine(root, "identity");
        private FirstSlotOperationPlan plan = null!;
        private FirstSlotFileBackup backup = null!;
        private CompletedFirstSlotBackup? verified;
        private FirstSlotAdapterReceipt? receipt;
        private FirstSlotTransactionResult? result;
        private Identity? issued;
        private IslandSaveData island = null!;
        private V game = null!;
        private byte[] before = null!, originalDigest = null!, digest = null!, packed = null!;
        private object selection = null!;
        internal string Step = "source";

        private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

        private static void Empty(string path)
        {
            ProfileFixture.CheckFolder(Path.GetDirectoryName(path)!);
            if (Directory.Exists(path)) throw new IOException();
            Directory.CreateDirectory(path);
            ProfileFixture.CheckFolder(path);
            if (Directory.EnumerateFileSystemEntries(path).Any()) throw new IOException();
        }

        private static void Write(string path, byte[] bytes)
        {
            ProfileFixture.CheckFolder(Path.GetDirectoryName(path)!);
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes);
            stream.Flush(true);
        }

        private static FileStream Lock(string directory, string name)
        {
            ProfileFixture.CheckFolder(directory);
            var file = new FileInfo(Path.Combine(directory, name));
            if (file.LinkTarget != null || file.Length <= 0) throw new IOException();
            return file.Open(FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        private void Check()
        {
            if (thread != Environment.CurrentManagedThreadId || !current() || !ProfileDrill.ReadyForCreation ||
                !source.Matches(GlobalSaveData._loaded) || live.Distinct().Count() != 10 ||
                live.Where((p, i) => p != GlobalSaveData._loaded.campaigns[i].Pointer).Any() ||
                !IslandFileTable.MatchesV35(out _)) throw new InvalidOperationException();
            ProfileFixture.CheckFolder(source.Folder);
            if (new DirectoryInfo(source.Folder).GetFileSystemInfos().Single().Name != Global ||
                !File.ReadAllBytes(Path.Combine(source.Folder, Global)).SequenceEqual(source.Packed)) throw new IOException();
        }

        private FirstSlotCurrent Observe(object nonce)
        {
            Check();
            var sides = FirstSlotFileBackup.ObserveSides(source.Folder, 0);
            if (sides.Present != 0) throw new InvalidDataException();
            var binding = new FirstSlotWritePolicy.Binding(operation, selection, nonce);
            EvidenceReference Evidence(EvidencePurpose purpose) => new("private-copy", Context, purpose, binding);
            const CreationPath path = CreationPath.IndependentFiveIslandOverwrite;
            var original = new Snapshot(Convert.ToHexString(originalDigest), sides.Digest);
            return new(1, new(Operation.CreateModCampaign, 0, Context, operation, 0, path, binding, 2),
                new(new(1, 0, Evidence(EvidencePurpose.SlotMapping)), null, new(Evidence(EvidencePurpose.PreserveOtherSlots)),
                    new(0, Evidence(EvidencePurpose.FirstSlotSideFiles)), new(operation, 0, 10, Evidence(EvidencePurpose.NativeSlotRange), true),
                    new(operation, 0, SlotState.Occupied, 0, path, Evidence(EvidencePurpose.OccupiedSlot), true, original)));
        }

        internal void Run(WorldTransfer transfer)
        {
            using var input = Lock(source.Folder, Global);
            Check();
            before = ProfileFixture.Input(input.Name, Hash(source.Packed));
            originalDigest = FirstDigest(before);
            var (roster, id, voyage) = transfer.Load();
            island = roster.campaigns[0].GetIsland(0);
            CheckStart(island, voyage);
            // Issue a fresh run even when repeating the same seed and prefab layout.
            var owner = id.Owner with { RunId = Guid.NewGuid() };
            var keys = RouteLayout(voyage, 1).Points.ToDictionary(p => SiteInventory.Key(id.Owner.RunId, 1, p.Id),
                p => SiteInventory.Key(owner.RunId, 1, p.Id));
            var links = JsonSerializer.Deserialize<BlockInventory.Link[]>(voyage.At(1).State)!;
            string state = JsonSerializer.Serialize(links.Select(link => link with {
                Row = link.Row with { Site = link.Row.Site with { Key = keys[link.Row.Site.Key] } }
            }).ToArray());
            game = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline)).ObserveIsland(owner, 1, state, false);
            CheckStart(island, game);
            Step = "plan";
            Empty(root);
            Empty(archive);
            Empty(resultDir);
            Empty(sidecar);
            var session = FirstSlotSession.Simulate(nonce =>
            {
                var observation = Observe(nonce);
                if (backup.PendingBackupId is Guid key)
                {
                    Step = "verify";
                    verified = backup.Verify(observation, nonce, key) ?? throw new InvalidDataException();
                    observation = observation with { Facts = observation.Facts with { Backup = verified } };
                }
                return Task.FromResult<FirstSlotCurrent?>(observation);
            });
            selection = session.Selection;
            var first = Observe(new object());
            var original = first.Facts.Observation!.Original;
            plan = new(operation, owner.Mode, 1, Context, 0, first.Request, first.Facts,
                new(first.Request, 1, original, new("private-copy", Context, EvidencePurpose.OverwriteConfirmation, first.Request.Binding)));
            var scope = new Scope(Context, 0, "input", "archive", new(first.Request, first.Facts.Mapping!, original));
            backup = new(plan, source.Folder, archive, new(scope, "layout", LayoutKind.OrdinaryCampaignV35,
                Enumerable.Range(0, 11).ToArray()), new(scope, "table", 11), new(source.Packed.Length, Hash(source.Packed)));
            using var coordinator = new FirstSlotTransactionCoordinator(this, session);
            result = coordinator.StartAsync(plan).GetAwaiter().GetResult();
            if (result.State != FirstSlotTransactionState.Committed || result.CancelTooLate || issued == null ||
                coordinator.StartAsync(plan).GetAwaiter().GetResult().State != FirstSlotTransactionState.Rejected)
                throw new InvalidOperationException();
            Step = "publish";
            var store = new FiveIslandResumeIdentity(sidecar, this);
            if (!store.TryPublish(issued, plan, result, receipt) || store.ReadForResume(owner, 2) != issued ||
                store.ReadForResume(id.Owner, 2) != null || store.ReadForResume(owner, 1) != null)
                throw new InvalidDataException();
            Check();
            Write(Path.Combine(root, "receipt.json"), JsonSerializer.SerializeToUtf8Bytes(new {
                Version = 1, Campaign = issued, Digest = digest, Before = Hash(source.Packed), After = Hash(packed)
            }));
        }

        internal static void CheckStart(IslandSaveData data, V voyage)
        {
            if (voyage.Current != 1 || voyage.VisitedCount != 1 || voyage.At(1).BonusReleased ||
                voyage.At(1).ObjectiveMet || data.land != 0 || !data.ValidateSavedWithRevisions() ||
                data.objects.Count != 8 || ReadPrimaries(voyage, 1, data).Single(p => p.Gems.HasValue).Gems != 3)
                throw new InvalidDataException();
        }

        public Task<FirstSlotAdapterReceipt> PrepareBackupAsync(FirstSlotOperationPlan p, Guid key)
        {
            Step = "backup";
            Check();
            return backup.PrepareBackupAsync(p, key);
        }

        public Task<FirstSlotAdapterReceipt> CommitAsync(FirstSlotOperationPlan p, Guid key)
        {
            Step = "native";
            if (verified?.BackupId != key || key == Guid.Empty || backup.PendingBackupId != null ||
                issued != null || !ReferenceEquals(plan, p)) throw new InvalidOperationException();
            Check();
            issued = new(game.Capture().Owner, 2, 0, Context, 0, Guid.NewGuid(), operation, key);
            digest = SHA256.HashData(FiveIslandProgressDocument.Encode(issued, game));
            var fresh = NewRoster();
            var initial = Encoding.UTF8.GetBytes(JsonUtility.ToJson(fresh, false));
            var item = NativeSlotDrill.CreateDetached(fresh, issued, live);
            item.playTimeDays = 1;
            item._islands = new();
            item.SetIsland(island, 0);
            CampaignProgressAdapter.ApplyProgress(item, issued, game);
            Step = "splice";
            var encoded = Encoding.UTF8.GetBytes(JsonUtility.ToJson(fresh, false));
            if (!Splice.Verify(initial, encoded, 0, 10, FirstDigest(initial), FirstDigest(encoded)) ||
                !Splice.TryReadEntry(encoded, 0, 10, out var entry)) throw new InvalidDataException();
            var bytes = Splice.ReplaceEntry(before, 0, 10, originalDigest, entry) ?? throw new InvalidDataException();
            Step = "inventory";
            if (!FiveIslandWorldInventory.Valid(bytes, issued, digest)) throw new InvalidDataException();
            packed = Util.CompressData(new UTF8Encoding(false, true).GetString(bytes));
            Check();
            Step = "disk";
            var path = Path.Combine(resultDir, Global);
            Write(path, packed);
            var loaded = ProfileFixture.Input(path, Hash(packed));
            if (!loaded.SequenceEqual(bytes)) throw new InvalidDataException();
            Step = "readback";
            VerifyRoster(loaded, issued);
            Check();
            receipt = new(operation, Context, 0, FirstSlotReceiptPhase.Commit, true, "private readback",
                plan.PolicyRequest.Binding, key, verified.Original);
            return Task.FromResult(receipt);
        }

        private void VerifyRoster(byte[] bytes, Identity id)
        {
            static GlobalSaveData Decode(byte[] data) => JsonUtility.FromJson(new UTF8Encoding(false, true).GetString(data),
                Il2CppType.Of<GlobalSaveData>()).Cast<GlobalSaveData>();
            var original = Decode(before);
            var loaded = Decode(bytes);
            if (loaded.Pointer == GlobalSaveData._loaded.Pointer || loaded.campaigns.Count != 10 ||
                loaded._currentCampaign != 0 || loaded._currentChallenge != 0) throw new InvalidDataException();
            for (int i = 0; i < 10; i++)
                if (!loaded.TryGetCampaign(i, 0, out var row) || row.Pointer != loaded.campaigns[i].Pointer ||
                    live.Contains(row.Pointer) || i > 0 && JsonUtility.ToJson(row, false) != JsonUtility.ToJson(original.campaigns[i], false))
                    throw new InvalidDataException();
            var item = loaded.campaigns[0];
            var restored = FiveIslandNativeProgress.Restore(new(1, 0, item.challengeId, (int)item.difficultyLevel,
                item.currentLand, item.maxIslands), id, item.customChallengeSettingsString, digest) ?? throw new InvalidDataException();
            CampaignProgressAdapter.CheckMenu(item, restored);
            CheckStart(item.GetIsland(0), restored);
        }

        public FiveIslandResumeIdentity.ILease? AcquireFirstSlot()
        {
            if (issued == null || result?.State != FirstSlotTransactionState.Committed) return null;
            return new Lease(this, Path.Combine(archive, issued.BackupId.ToString("N")));
        }

        private sealed class Lease : FiveIslandResumeIdentity.ILease
        {
            private readonly Creation test;
            private readonly List<FileStream> files = new();
            internal Lease(Creation test, string path)
            {
                this.test = test;
                try
                {
                    files.Add(Lock(test.resultDir, Global));
                    files.Add(Lock(Path.Combine(path, "files"), Global));
                    files.Add(Lock(path, "manifest"));
                }
                catch { Dispose(); throw; }
            }
            public Identity? ReadVerified()
            {
                test.Check();
                ProfileFixture.CheckFolder(test.sidecar);
                // Commit already checked the splice, inventory and Unity round trip. Compare the
                // exact locked bytes on each read, without reparsing the global for each lease.
                if (files.Count != 3 || test.verified == null || test.receipt?.BackupId != test.verified.BackupId ||
                    !File.ReadAllBytes(files[0].Name).AsSpan().SequenceEqual(test.packed) ||
                    !File.ReadAllBytes(files[1].Name).AsSpan().SequenceEqual(test.BackupBytes) ||
                    Hash(File.ReadAllBytes(files[2].Name)) != test.verified.Evidence.SourceId) return null;
                return test.issued;
            }
            public bool AuthenticCommit(FirstSlotOperationPlan p, FirstSlotTransactionResult r, FirstSlotAdapterReceipt a,
                Identity creation) => ReferenceEquals(test.plan, p) && ReferenceEquals(test.result, r) &&
                ReferenceEquals(test.receipt, a) && ReferenceEquals(test.issued, creation);
            public void Dispose()
            {
                foreach (var file in files) file.Dispose();
                files.Clear();
            }
        }
        private byte[] BackupBytes => source.Packed;
    }
}
#endif
