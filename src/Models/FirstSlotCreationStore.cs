using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;
using Coverage = KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using Files = KingdomThreeIslands.Models.FirstSlotFileBackup;
using Fingerprint = KingdomThreeIslands.Models.FirstSlotBackupCoverage.Fingerprint;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using NativeProgress = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Outcome = KingdomThreeIslands.Models.FirstSlotRuntimeStore.Outcome;
using Runtime = KingdomThreeIslands.Models.FirstSlotRuntimeStore;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;
using Voyage = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Models;

// The host authenticates the V35 UI pairing, ordinary local session, dispatch,
// native readback and both roots under the same exclusive lease as RuntimeStore.
// A creation consumes the coordinator's verified backup and fresh current read.
// Undo is separately authorized and can only undo that exact first entry.
internal sealed class FirstSlotCreationStore(string directory, Func<FirstSlotCreationStore.Proof?> readVerified,
    Func<FirstSlotCreationStore.Undo?>? readUndo = null)
{
    internal sealed record Proof(string Directory, FirstSlotOperationPlan Plan, FirstSlotCurrent Current,
        string BackupDirectory, Identity Campaign, Fingerprint Original, Fingerprint Native, Runtime.Version Created);
    internal sealed record Undo(Proof Creation, FirstSlotOperationPlan Plan, FirstSlotCurrent Current,
        string BackupDirectory, Fingerprint Latest, Fingerprint Restored);

    private int busy, invalid, attempted;
    private const string Global = "global-v35";

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException();
    }

    internal static Fingerprint Hash(byte[] packed) => new(packed.Length, Convert.ToHexString(SHA256.HashData(packed)));

    // No I/O. Freeze the candidate fingerprint before dispatch, in both directions.
    // The donor's other slots and shared fields are deliberately discarded.
    internal static byte[]? Candidate(byte[] originalPacked, byte[] nativePacked, string originalFirst, string createdFirst)
    {
        try
        {
            var original = Runtime.Unpack(originalPacked);
            var donor = Runtime.Unpack(nativePacked);
            if (!Splice.TryReadEntry(donor, 0, 10, out var first) ||
                Convert.ToHexString(SHA256.HashData(first)) != createdFirst) return null;
            var result = Splice.ReplaceEntry(original, 0, 10, Convert.FromHexString(originalFirst), first);
            if (result == null) return null;
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Fastest, true)) gzip.Write(result);
            return output.Length <= 16 << 20 ? output.ToArray() : null;
        }
        catch (Exception) { return null; }
    }

    internal Outcome Commit(Proof p, byte[] nativePacked) =>
        Execute(p, null, Outcome.Rejected, (store, proof) =>
        {
            if (Interlocked.Exchange(ref attempted, 1) != 0 || nativePacked.Length != p.Native.Length ||
                nativePacked.Length is < 18 or > 16 << 20) return Outcome.Rejected;
            var donor = nativePacked.ToArray();
            if (Hash(donor) != p.Native || NativeProgress.InspectEmbedded(Runtime.Unpack(donor), p.Campaign,
                    Convert.FromHexString(p.Created.ProgressDigest)) != NativeProgress.EmbeddedState.WorldData)
                return Outcome.Rejected;
            return Replace(store, proof, Archived(p.BackupDirectory, p.Original), donor);
        });

    internal Outcome Rollback(Undo undo) =>
        Execute(undo?.Creation, undo, Outcome.Rejected, (store, proof) =>
        {
            if (Interlocked.Exchange(ref attempted, 1) != 0) return Outcome.Rejected;
            return Replace(store, proof, Archived(undo!.BackupDirectory, undo.Latest),
                Archived(undo.Creation.BackupDirectory, undo.Creation.Original));
        });

    private static Outcome Replace(Runtime store, Runtime.Proof p, byte[] original, byte[] donor)
    {
        var packed = Candidate(original, donor, p.Before.FirstDigest, p.After.FirstDigest);
        return packed == null ? Outcome.Rejected : store.Commit(p, packed);
    }

    // Fresh independent opens. An uncommitted operation never yields a readback.
    internal byte[]? Read(Proof p) => Execute<byte[]?>(p, null, null, (store, proof) => store.ReadCommitted(proof));
    internal Outcome Recover(Proof p) => Execute(p, null, Outcome.Unknown, (store, proof) => store.Recover(proof));
    internal byte[]? ReadRollback(Undo u) => Execute<byte[]?>(u?.Creation, u, null, (store, proof) => store.ReadCommitted(proof));
    internal Outcome RecoverRollback(Undo u) => Execute(u?.Creation, u, Outcome.Unknown, (store, proof) => store.Recover(proof));

    private T Execute<T>(Proof? creation, Undo? undo, T failure, Func<Runtime, Runtime.Proof, T> operation)
    {
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0)
        {
            Interlocked.Exchange(ref invalid, 1);
            return failure;
        }
        try
        {
            if (creation == null || directory != creation.Directory) return failure;
            var transfer = new Transfer(creation, undo);
            var proof = transfer.Request;
            Runtime.Proof? Authenticate() => readVerified() == creation && (undo == null || readUndo?.Invoke() == undo) &&
                Volatile.Read(ref invalid) == 0 ? proof : null;
            if (Authenticate() == null) return failure;
            transfer.Verify(proof);
            return operation(new Runtime(directory, Authenticate, transfer), proof);
        }
        catch (Exception) { return failure; }
        finally { Volatile.Write(ref busy, 0); }
    }

    private static byte[] Archived(string files, Fingerprint expected)
    {
        Files.CheckDirectory(files);
        Require(new DirectoryInfo(files).GetFileSystemInfos().Single().Name == Global);
        var packed = Runtime.Load(Path.Combine(files, Global));
        Require(Hash(packed) == expected);
        return packed;
    }

    internal static void VerifyStart(ReadOnlySpan<byte> row, Identity identity, byte[] digest)
    {
        using var json = JsonDocument.Parse(row.ToArray(), new JsonDocumentOptions { MaxDepth = 128 });
        var field = json.RootElement.GetProperty("customChallengeSettingsString").GetString();
        var game = NativeProgress.Restore(new(1, 0, 0, identity.Difficulty, 0, Voyage.Count), identity, field, digest)
            ?? throw new InvalidDataException();
        var start = Voyage.Start(identity.Owner, 1, new(Voyage.Technology.Wood, identity.Owner.CursedBaseline));
        if (game.At(1).State != "") start = start.ObserveIsland(identity.Owner, 1, game.At(1).State, false);
        Require(SHA256.HashData(FiveIslandProgressDocument.Encode(identity, start)).AsSpan().SequenceEqual(digest));
    }

    // The old first row can be an ordinary non-mod campaign. Its exact bytes are
    // authorized by the original snapshot, never by the new campaign's marker.
    internal sealed class Transfer(Proof creation, Undo? undo)
    {
        internal bool Reverse => undo != null;
        internal Runtime.Proof Request
        {
            get
            {
                var current = undo?.Current ?? creation.Current;
                var archived = new Runtime.Version(creation.Original,
                    creation.Current.Facts.Backup!.Original.ContentDigest, "");
                return new(creation.Directory, creation.Campaign, current.Facts.Mapping!, current.Request.Binding!,
                    current.Facts.Backup!, undo?.BackupDirectory ?? creation.BackupDirectory,
                    undo == null ? archived : creation.Created with { Packed = undo.Latest },
                    undo == null ? creation.Created : archived with { Packed = undo.Restored });
            }
        }

        internal void Verify(Runtime.Proof p)
        {
            var id = creation.Campaign;
            Require(p == Request && FiveIslandResumeIdentity.Valid(id) && id.NativeSlot == 0 &&
                creation.Plan.OperationId == id.OperationId && creation.Current.Facts.Backup!.BackupId == id.BackupId &&
                creation.Plan.PolicyRequest.SelectedDifficulty == id.Difficulty &&
                creation.Native.Length is >= 18 and <= 16 << 20 && creation.Native.Sha256.Length == 64 &&
                creation.Native.Sha256.All(Uri.IsHexDigit));
            CheckArchive(creation.Plan, creation.Current, creation.BackupDirectory, creation.Original);
            if (undo == null) return;
            Require(undo.Creation == creation && undo.Plan.OperationId != id.OperationId &&
                undo.Current.Facts.Backup!.BackupId != id.BackupId &&
                undo.Plan.PolicyRequest.Path == CreationPath.IndependentFiveIslandOverwrite &&
                undo.Plan.PolicyRequest.SelectedDifficulty == id.Difficulty &&
                undo.Current.Facts.Backup.Original.ContentDigest == creation.Created.FirstDigest &&
                undo.Current.Facts.Backup.Original.SideManifestDigest == creation.Current.Facts.Backup!.Original.SideManifestDigest);
            CheckArchive(undo.Plan, undo.Current, undo.BackupDirectory, undo.Latest);
            var original = Runtime.Unpack(Archived(creation.BackupDirectory, creation.Original));
            Require(Splice.TryReadEntry(original, 0, 10, out var first) &&
                Convert.ToHexString(SHA256.HashData(first)) == p.After.FirstDigest);
        }

        private void CheckArchive(FirstSlotOperationPlan plan, FirstSlotCurrent current, string files, Fingerprint expected)
        {
            var request = current.Request;
            var backup = current.Facts.Backup!;
            Require(plan.NativeSlot == 0 && plan.ContextId == creation.Campaign.EnvironmentId && current.UiSlot == 1 &&
                plan.Facts.Range is { Start: 0, EndExclusive: 10 } && current.Facts.Range is { Start: 0, EndExclusive: 10 } &&
                Validate(plan.PolicyRequest, plan.Facts, false, plan.Intent).Allow &&
                Validate(request, current.Facts, true, plan.Intent).Allow &&
                request == (plan.PolicyRequest with { Binding = request.Binding }) &&
                ReferenceEquals(request.Binding!.Selection, plan.PolicyRequest.Binding!.Selection) &&
                !ReferenceEquals(request.Binding.Read, plan.PolicyRequest.Binding.Read) &&
                backup.Original == plan.Facts.Observation!.Original);
            Files.CheckDirectory(files);
            var root = Directory.GetParent(files)!;
            Require(Path.GetFileName(files) == "files" && root.Name == backup.BackupId.ToString("N") &&
                root.GetFileSystemInfos().Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal)
                    .SequenceEqual(new[] { "files", "manifest" }));
            using var manifest = Files.Open(Path.Combine(root.FullName, "manifest"));
            Require(manifest.Length is > 0 and <= 1 << 20);
            using var hash = SHA256.Create();
            Require(Convert.ToHexString(hash.ComputeHash(manifest)) == backup.Evidence.SourceId);
            manifest.Position = 0;
            using var reader = new BinaryReader(manifest, new UTF8Encoding(false, true));
            Require(reader.ReadString() == "first-slot-file-v1" && reader.ReadString() == root.Name &&
                reader.ReadString() == plan.OperationId.ToString("N") && reader.ReadString() == plan.ModeId &&
                reader.ReadString() == plan.ContextId && reader.ReadInt32() == 1 && reader.ReadInt32() == 0 &&
                reader.ReadInt32() == (int)request.Path && reader.ReadString() == plan.Facts.Mapping!.Evidence.SourceId &&
                reader.ReadString() == (plan.Intent?.Evidence.SourceId ?? "") &&
                reader.ReadString() == backup.Original.ContentDigest && reader.ReadString() == backup.Original.SideManifestDigest &&
                reader.ReadString() == creation.Directory && reader.ReadString() == root.FullName);

            // The manifest seals the packed global as well as the original slot.
            // A substituted pair of identical files cannot replace that observation.
            var sourceId = reader.ReadString();
            var archiveId = reader.ReadString();
            var layout = reader.ReadString();
            var limit = reader.ReadString();
            Require(!string.Equals(sourceId, archiveId, StringComparison.OrdinalIgnoreCase) && layout != limit);
            int count = reader.ReadInt32();
            Require(count is > 0 and <= 16384);
            var names = new string[count];
            for (int i = 0; i < count; i++)
            {
                names[i] = reader.ReadString();
                var fingerprint = new Fingerprint(reader.ReadInt64(), reader.ReadString());
                if (names[i] == Global) Require(fingerprint == expected);
            }
            var inventory = Coverage.SelectV35Targets(new(new(plan.ContextId, 0, sourceId, archiveId),
                "creation", true, names, Array.Empty<string>()));
            Require(inventory?.Originals is [Global]);
            void Check(string name, Coverage.Role role, Fingerprint? fingerprint = null)
            {
                var presence = fingerprint == null ? Coverage.Presence.ConfirmedAbsent : Coverage.Presence.Present;
                Require(reader.ReadString() == name && reader.ReadInt32() == (int)role &&
                    reader.ReadInt32() == (int)presence && reader.ReadInt64() == (fingerprint?.Length ?? 0) &&
                    reader.ReadString() == (fingerprint?.Sha256 ?? ""));
            }
            Check(Global, Coverage.Role.SharedBackupOnly, expected);
            Check(Global + "-temp", Coverage.Role.Temporary);
            for (int i = 0; i < 11; i++)
            {
                var name = FormattableString.Invariant($"island-v35-c0-l{i}");
                Check(name, Coverage.Role.Island);
                Check(name + "-temp", Coverage.Role.Temporary);
            }
            Require(manifest.Position == manifest.Length);
        }
    }
}
