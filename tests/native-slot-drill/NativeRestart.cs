using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KingdomThreeIslands.Models;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;

namespace KingdomThreeIslands.Core;

// Test receipt only. The harness pins its hash after the first process exits.
internal static partial class NativeSlotDrill
{
    private sealed record Result(int Version, Guid Round, int Pid, FiveIslandResumeIdentity.Identity Identity,
        byte[] Progress, byte[] Original, byte[] Proposed);

    internal static void RecordResult(DirectoryInfo root, Guid round, FiveIslandResumeIdentity.Identity identity,
        byte[] progress, byte[] original, byte[] proposed)
    {
        if (root.Name != $"round-{round:N}" || root.LinkTarget != null) throw new IOException();
        var result = new Result(1, round, Environment.ProcessId, identity, progress,
            SHA256.HashData(original), SHA256.HashData(proposed));
        using var output = new FileStream(Path.Combine(root.FullName, "resume-result.json"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None);
        output.Write(JsonSerializer.SerializeToUtf8Bytes(result));
        output.Flush(true);
    }

    private static byte[] ReadDetached(string file, int limit)
    {
        var info = new FileInfo(file);
        for (var parent = info.Directory; parent != null; parent = parent.Parent)
            if (!parent.Exists || (parent.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
        if (info.LinkTarget != null || !info.Exists) throw new IOException();
        using var stream = File.OpenRead(file);
        if (stream.Length <= 0 || stream.Length > limit) throw new InvalidDataException();
        using var reader = new BinaryReader(stream);
        var bytes = reader.ReadBytes((int)stream.Length);
        if (bytes.Length != stream.Length) throw new EndOfStreamException();
        return bytes;
    }

    private static GlobalSaveData CheckRestart(string directory, Guid current, string previous, string receiptHash, byte[] compressed, byte[] original,
        GlobalSaveData live, IntPtr[] ids, int difficulty, ref string stage)
    {
        if (!Guid.TryParseExact(previous, "N", out var round) || round == Guid.Empty || round == current ||
            receiptHash.Length != 64) throw new InvalidDataException();
        var root = Path.Combine(directory, $"round-{round:N}");
        stage = "restart receipt";
        var bytes = ReadDetached(Path.Combine(root, "resume-result.json"), 16384);
        if (!SHA256.HashData(bytes).SequenceEqual(Convert.FromHexString(receiptHash))) throw new InvalidDataException();
        var r = JsonSerializer.Deserialize<Result>(bytes);
        if (r is not { Version: 1, Pid: > 0, Progress.Length: 32, Identity: { NativeSlot: 0,
                EnvironmentId: "fixture" } id } || r.Pid == Environment.ProcessId || r.Round != round ||
            id.Difficulty != difficulty || !FiveIslandResumeIdentity.Valid(id) || !JsonSerializer.SerializeToUtf8Bytes(r).SequenceEqual(bytes) ||
            !SHA256.HashData(compressed).SequenceEqual(r.Original)) throw new InvalidDataException();
        stage = "restart files";
        var archive = Path.Combine(root, "archive", id.BackupId.ToString("N"), "files", "global-v35");
        if (!ReadDetached(archive, 16 << 20).SequenceEqual(compressed)) throw new InvalidDataException();
        var disk = Path.Combine(root, $"disk-{id.OperationId:N}");
        var packed = ReadDetached(Path.Combine(disk, "global-v35"), 16 << 20);
        if (Directory.GetFileSystemEntries(disk).Length != 1 || !SHA256.HashData(packed).SequenceEqual(r.Proposed))
            throw new InvalidDataException();
        var doc = Inflate(packed, BinaryPrimitives.ReadInt32LittleEndian(packed.AsSpan(^4)));
        if (!Splice.Verify(original, doc, 0, Count, HashEntry(original), HashEntry(doc))) throw new InvalidDataException();
        stage = "restart world payload";
        if (FiveIslandNativeProgress.InspectEmbedded(doc, id, r.Progress) != FiveIslandNativeProgress.EmbeddedState.HeadersOnly)
            throw new InvalidDataException();
        stage = "restart native lookup";
        var copy = Decode(new UTF8Encoding(false, true).GetString(doc));
        if (copy.Pointer == live.Pointer || copy.campaigns.Pointer == live.campaigns.Pointer || copy.campaigns.Count != Count ||
            copy._currentCampaign != 0 || copy._currentChallenge != 0) throw new InvalidDataException();
        for (int i = 0; i < Count; i++)
            if (!copy.TryGetCampaign(i, 0, out var row) || row == null || row.Pointer != copy.campaigns[i].Pointer ||
                ids.Contains(row.Pointer)) throw new InvalidDataException();
        var item = copy.campaigns[0];
        stage = "restart progress";
        var v = FiveIslandNativeProgress.Restore(new(1, 0, item.challengeId, (int)item.difficultyLevel, item.currentLand,
            item.maxIslands), id, item.customChallengeSettingsString, r.Progress);
        if (v is not { Current: 2, VisitedCount: 3, FurthestUnlocked: 4 } || v.At(3).Facility != V.Technology.Stone ||
            v.Capture().Progress.Purchased != V.Technology.Stone || !v.At(2).Mixed || V.OpenBonus(ref v, id.Owner, 2) != 0 ||
            V.CollectBonus(ref v, id.Owner, 2, 1) || !v.PendingDrops(2).SequenceEqual(new[] { 0, 2 })) throw new InvalidDataException();
        Adapters.CampaignProgressAdapter.CheckMenu(item, v);
        stage = "restart embedded islands";
        CheckIslandHeaders(item, v);
        var next = v.Sail(id.Owner, 2, 4, true, V.Outcome.Arrived);
        if (next.At(4).Facility != V.Technology.Iron || !next.CanSail(5) || next.Current != 4) throw new InvalidDataException();
        return copy;
    }
}
