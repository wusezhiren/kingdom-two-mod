using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using static KingdomThreeIslands.Models.FirstSlotWritePolicy;
using Coverage = KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using Files = KingdomThreeIslands.Models.FirstSlotFileBackup;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;

namespace KingdomThreeIslands.Models;

// Only for an authenticated ordinary campaign with all worlds embedded.
// The host holds an exclusive lease over the selection, both roots and all writers.
// Before Commit it must persist the operation, backup, frozen candidate evidence and
// the verified V35 UI mapping independently. After restart it must reauthenticate
// those facts and bind them to a fresh read. Neither file can confer ownership.
internal sealed class FirstSlotRuntimeStore(string directory, Func<FirstSlotRuntimeStore.Proof?> readVerified)
{
    internal sealed record Version(Coverage.Fingerprint Packed, string FirstDigest, string ProgressDigest);
    internal sealed record Proof(string Directory, Identity Campaign, VerifiedUiSlotMapping Mapping,
        Binding Request, CompletedFirstSlotBackup Backup, string BackupDirectory, Version Before, Version After);

    internal enum Outcome { Rejected, Uncommitted, Committed, Unknown }
    private readonly FirstSlotCreationStore.Transfer? transfer;

    // Only a transfer that also verifies the creation plan and archive can change
    // the first row's native lookup key or admit a non-five-island original.
    internal FirstSlotRuntimeStore(string directory, Func<Proof?> readVerified, FirstSlotCreationStore.Transfer transfer)
        : this(directory, readVerified) => this.transfer = transfer;

    private const string Global = "global-v35";
    private const int PackedLimit = 16 << 20;
    private int busy, invalid, attempted;
    private string Live => Path.Combine(directory, Global);
    private static string StageName(Proof p) => $"{Global}.kti5-{p.Request.OperationId:N}.tmp";

    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException();
    }

    private bool Enter()
    {
        if (Interlocked.CompareExchange(ref busy, 1, 0) == 0) return true;
        Interlocked.Exchange(ref invalid, 1);
        return false;
    }

    // Once a stage may exist, errors require recovery. Never retry a dispatch or
    // substitute a non-atomic copy/delete sequence for the same-directory replace.
    internal Outcome Commit(Proof proof, byte[] packedCandidate)
    {
        if (!Enter()) return Outcome.Rejected;
        var failure = Outcome.Rejected;
        try
        {
            if (Interlocked.Exchange(ref attempted, 1) != 0) return failure;
            Validate(proof);
            Require(packedCandidate.Length == proof.After.Packed.Length);
            byte[] candidate = packedCandidate.ToArray();
            var archive = Snapshot(proof, false, out var live, out _);
            Require(live.AsSpan().SequenceEqual(archive));
            var before = Inspect(archive, proof, proof.Before);
            VerifyChange(proof, before, candidate);

            string stage = Path.Combine(directory, StageName(proof));
            Confirm(proof, archive, live, null);
            using (var output = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                failure = Outcome.Unknown;
                output.Write(candidate);
                output.Flush(true);
            }
            Confirm(proof, archive, live, candidate);
            File.Replace(stage, Live, null);

            var reopened = Snapshot(proof, false, out var saved, out _);
            Require(reopened.AsSpan().SequenceEqual(archive) && saved.AsSpan().SequenceEqual(candidate));
            VerifyChange(proof, before, saved);
            Confirm(proof, archive, saved, null);
            return Outcome.Committed;
        }
        catch (Exception) { return failure; }
        finally { Volatile.Write(ref busy, 0); }
    }

    // An unknown or partial stage cannot establish a commit, and is left untouched.
    // Recovery never promotes a stage and never restores the shared global backup.
    internal Outcome Recover(Proof proof) => Resolve(proof, true, out _);

    internal byte[]? Read(Proof proof)
    {
        Resolve(proof, false, out var document);
        return document;
    }

    internal byte[]? ReadCommitted(Proof proof) =>
        Resolve(proof, false, out var data) == Outcome.Committed ? data : null;

    private Outcome Resolve(Proof proof, bool recover, out byte[]? document)
    {
        document = null;
        if (!Enter()) return Outcome.Unknown;
        try
        {
            Validate(proof);
            byte[] archive = Snapshot(proof, recover, out var live, out var stage);
            var before = Inspect(archive, proof, proof.Before);
            bool original = live.AsSpan().SequenceEqual(archive);
            var current = original ? before : VerifyChange(proof, before, live);
            if (stage != null)
            {
                VerifyChange(proof, before, stage);
                Confirm(proof, archive, live, stage);
                File.Delete(Path.Combine(directory, StageName(proof)));
            }
            Confirm(proof, archive, live, null);
            document = current.Data;
            return original ? Outcome.Uncommitted : Outcome.Committed;
        }
        catch (Exception) { return Outcome.Unknown; }
        finally { Volatile.Write(ref busy, 0); }
    }

    private void Validate(Proof p)
    {
        static bool Digest(string value) => value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');
        static bool Valid(Version e, bool original) => e.Packed.Length is >= 18 and <= PackedLimit &&
            Digest(e.Packed.Sha256) && Digest(e.FirstDigest) && (original ? e.ProgressDigest == "" : Digest(e.ProgressDigest));
        bool Evidence(EvidenceReference e, EvidencePurpose purpose) => e.Purpose == purpose &&
            !string.IsNullOrWhiteSpace(e.SourceId) && e.ContextId == p.Campaign.EnvironmentId && e.Binding == p.Request;
        Require(p.Directory == directory && FiveIslandResumeIdentity.Valid(p.Campaign) && p.Campaign.NativeSlot == 0 &&
            p.Request is { Selection: not null, Read: not null } && p.Request.OperationId != Guid.Empty &&
            (p.Request.OperationId == p.Campaign.OperationId) == (transfer is { Reverse: false }) &&
            p.Mapping is { UiSlot: 1, NativeSlot: 0 } && Evidence(p.Mapping.Evidence, EvidencePurpose.SlotMapping) &&
            p.Backup.NativeSlot == 0 && p.Backup.BackupId != Guid.Empty &&
            (p.Backup.BackupId == p.Campaign.BackupId) == (transfer is { Reverse: false }) &&
            Evidence(p.Backup.Evidence, EvidencePurpose.FirstSlotBackup) &&
            Valid(p.Before, transfer is { Reverse: false }) && Valid(p.After, transfer is { Reverse: true }) &&
            p.Before.FirstDigest != p.After.FirstDigest &&
            p.Before.Packed.Sha256 != p.After.Packed.Sha256 && p.Backup.Original.ContentDigest == p.Before.FirstDigest);
        string a = directory + Path.DirectorySeparatorChar, b = p.BackupDirectory + Path.DirectorySeparatorChar;
        Require(!a.StartsWith(b, StringComparison.OrdinalIgnoreCase) && !b.StartsWith(a, StringComparison.OrdinalIgnoreCase));
        var sides = new SortedDictionary<string, Coverage.Fingerprint?>(StringComparer.Ordinal);
        for (int i = 0; i < 11; i++)
        {
            string name = FormattableString.Invariant($"island-v35-c0-l{i}");
            sides.Add(name, null);
            sides.Add(name + "-temp", null);
        }
        Require(p.Backup.Original.SideManifestDigest == Coverage.SideDigest(sides));
    }

    private void Confirm(Proof p, byte[] archive, byte[] live, byte[]? stage)
    {
        var copy = Snapshot(p, stage != null, out var current, out var temp);
        Require(copy.AsSpan().SequenceEqual(archive) && current.AsSpan().SequenceEqual(live) &&
            temp.AsSpan().SequenceEqual(stage));
    }

    // Re-read after the host callback, including the last check before replacement.
    // File.Replace cannot compare-and-swap against a writer outside the host lease.
    private byte[] Snapshot(Proof p, bool allowStage, out byte[] live, out byte[]? stage)
    {
        Require(readVerified() == p && Volatile.Read(ref invalid) == 0);
        transfer?.Verify(p);
        Files.CheckDirectory(directory);
        Files.CheckDirectory(p.BackupDirectory);
        Require(new DirectoryInfo(p.BackupDirectory).GetFileSystemInfos().Single().Name == Global);
        string name = StageName(p);
        var names = new DirectoryInfo(directory).GetFileSystemInfos().Select(f => f.Name).ToList();
        bool staged = allowStage && names.Remove(name);
        var selected = Coverage.SelectV35Targets(new(new(p.Campaign.EnvironmentId, 0, "source", "archive"),
            "runtime", true, names.ToArray(), Array.Empty<string>()));
        Require(selected?.Originals is [Global]);
        byte[] archive = Load(Path.Combine(p.BackupDirectory, Global));
        stage = staged ? Load(Path.Combine(directory, name)) : null;
        live = Load(Live);
        Require(Volatile.Read(ref invalid) == 0);
        return archive;
    }

    internal static byte[] Load(string path)
    {
        using var file = Files.Open(path);
        long size = file.Length;
        Require(size is >= 18 and <= PackedLimit);
        byte[] data = ReadBytes(file, (int)size);
        Require(file.Length == size);
        return data;
    }

    private static byte[] ReadBytes(Stream input, int length)
    {
        var data = new byte[length];
        for (int offset = 0; offset < length;)
        {
            int count = input.Read(data, offset, length - offset);
            if (count == 0) throw new EndOfStreamException();
            offset += count;
        }
        Require(input.ReadByte() == -1);
        return data;
    }

    // GZipStream accepts concatenated members and some incomplete trailers. Decode
    // exactly one RFC 1952 member, checking the actual end of the DEFLATE stream.
    internal static byte[] Unpack(byte[] bytes)
    {
        Require(bytes.Length is >= 18 and <= PackedLimit);
        int end = bytes.Length - 8, flags = bytes[3], offset = 10;
        int length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(end + 4));
        Require(length is > 0 and <= Splice.MaxBytes && bytes[0] == 31 && bytes[1] == 139 &&
            bytes[2] == 8 && (flags & 0xe0) == 0);
        if ((flags & 4) != 0) offset += 2 + BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset));
        foreach (int bit in new[] { 8, 16 })
        {
            if ((flags & bit) == 0) continue;
            int terminator = Array.IndexOf(bytes, (byte)0, offset);
            Require(terminator >= offset && terminator < end);
            offset = terminator + 1;
        }
        if ((flags & 2) != 0)
        {
            Require(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset)) ==
                (Crc(bytes.AsSpan(0, offset)) & 0xffff));
            offset += 2;
        }
        Require(offset < end);
        using var raw = new Payload(bytes, offset, end - offset);
        using var inflater = new DeflateStream(raw, CompressionMode.Decompress);
        var document = ReadBytes(inflater, length);
        Require(raw.Position == raw.Length && Crc(document) == BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(end)));
        return document;
    }

    // Supply the last compressed byte separately so read-ahead cannot conceal a
    // trailing byte. An attempt to read beyond the boundary indicates truncation.
    private sealed class Payload(byte[] bytes, int start, int length) : MemoryStream(bytes, start, length, false)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            int remaining = (int)(Length - Position);
            if (remaining == 0) throw new EndOfStreamException();
            return base.Read(buffer, offset, Math.Min(count, Math.Max(1, remaining - 1)));
        }
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(value =>
    {
        uint n = (uint)value;
        for (int i = 0; i < 8; i++) n = (n >> 1) ^ ((n & 1) == 0 ? 0u : 0xedb88320u);
        return n;
    }).ToArray();

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        uint crc = uint.MaxValue;
        foreach (byte b in bytes) crc = CrcTable[(crc ^ b) & 255] ^ (crc >> 8);
        return ~crc;
    }

    private sealed record Checked(byte[] Data, (int Start, int Biome, int Challenge) First);

    private Checked VerifyChange(Proof p, Checked before, byte[] candidate)
    {
        var after = Inspect(candidate, p, p.After);
        Require((transfer != null || before.First == after.First) && Splice.Verify(before.Data, after.Data, 0, 10,
            Convert.FromHexString(p.Before.FirstDigest), Convert.FromHexString(p.After.FirstDigest)));
        return after;
    }

    private Checked Inspect(byte[] packed, Proof p, Version version)
    {
        Require(packed.Length == version.Packed.Length && Convert.ToHexString(SHA256.HashData(packed)) == version.Packed.Sha256);
        var data = Unpack(packed);
        Require(Splice.TryReadEntry(data, 0, 10, out var row) &&
            Convert.ToHexString(SHA256.HashData(row)) == version.FirstDigest);
        if (version.ProgressDigest != "")
        {
            var digest = Convert.FromHexString(version.ProgressDigest);
            Require(Native.InspectEmbedded(data, p.Campaign, digest) == Native.EmbeddedState.WorldData);
            if (transfer != null) FirstSlotCreationStore.VerifyStart(row, p.Campaign, digest);
        }
        using var json = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 128 });
        var root = json.RootElement;
        Require(root.GetProperty("_currentCampaign").GetInt32() == 0 && root.GetProperty("_currentChallenge").GetInt32() == 0 &&
            !root.TryGetProperty("currentCampaign", out _) && !root.TryGetProperty("currentChallenge", out _));
        var keys = json.RootElement.GetProperty("campaigns").EnumerateArray().Select(item => (
            item.GetProperty("realStartDateTime").GetInt32(), item.GetProperty("biomeIndex").GetInt32(),
            item.GetProperty("challengeId").GetInt32())).ToArray();
        Require(keys.Distinct().Count() == 10 && keys[0].Item3 == 0);
        return new(data, keys[0]);
    }
}
