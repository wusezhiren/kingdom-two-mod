using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using Backup = KingdomThreeIslands.Models.FirstSlotBackupCoverage;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using static Fixture;

// Only the isolated creation drill is eligible. The receipt hash must be supplied independently.
internal static class CreationTests
{
    private const string Global = "global-v35";
    private sealed record Receipt(int Version, Identity Campaign, byte[] Digest, string Before, string After);

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException();
    }

    private static void CheckFolder(string path, params string[] names)
    {
        for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
            Require(d.Exists && d.LinkTarget == null && !d.Attributes.HasFlag(FileAttributes.ReparsePoint));
        Require(new DirectoryInfo(path).EnumerateFileSystemInfos().Select(f => f.Name)
            .OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(names));
    }

    private static byte[] Read(string folder, string name, int limit = 1 << 16)
    {
        var file = new FileInfo(Path.Combine(folder, name));
        Require(file.Exists && file.LinkTarget == null && !file.Attributes.HasFlag(FileAttributes.ReparsePoint));
        using var input = file.Open(FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(input.Length > 0 && input.Length <= limit);
        return Exact(input, (int)input.Length);
    }

    private static byte[] Exact(Stream input, int size)
    {
        var bytes = new byte[size];
        for (int cursor = 0; cursor < size;)
        {
            int count = input.Read(bytes, cursor, size - cursor);
            if (count <= 0) throw new EndOfStreamException();
            cursor += count;
        }
        Require(input.ReadByte() == -1);
        return bytes;
    }

    private static byte[] Unpack(byte[] packed)
    {
        Require(packed.Length is >= 18 and <= 16 << 20);
        int size = BinaryPrimitives.ReadInt32LittleEndian(packed.AsSpan(packed.Length - 4));
        Require(size is > 0 and <= Splice.MaxBytes);
        using var gzip = new GZipStream(new MemoryStream(packed, false), CompressionMode.Decompress);
        return Exact(gzip, size);
    }

    private static byte[] Pack(byte[] data)
    {
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, true)) gzip.Write(data);
        return stream.ToArray();
    }

    private static byte[] First(byte[] document) =>
        Splice.TryReadEntry(document, 0, 10, out var entry) ? entry.ToArray() : throw new InvalidDataException();

    // Verify each direction against the exact first-entry bytes, including the prefix and suffix.
    private static void CheckReplacement(byte[] original, byte[] saved)
    {
        var old = First(original);
        var oldHash = SHA256.HashData(old);
        var freshHash = SHA256.HashData(First(saved));
        Require(Splice.Verify(original, saved, 0, 10, oldHash, freshHash) &&
            Splice.Verify(saved, original, 0, 10, freshHash, oldHash) &&
            Splice.ReplaceEntry(saved, 0, 10, freshHash, old)?.SequenceEqual(original) == true);
    }

    // FirstSlotFileBackup records the shared global plus explicit absence of every first-slot side file.
    private static void Manifest(string input, string archive, Receipt receipt, long length, byte[] first)
    {
        var id = receipt.Campaign;
        using var stream = new MemoryStream(Read(archive, "manifest"), false);
        using var reader = new BinaryReader(stream, new UTF8Encoding(false, true));
        void Text(string value) => Require(reader.ReadString() == value);
        void Number(int value) => Require(reader.ReadInt32() == value);
        Text("first-slot-file-v1");
        Text(id.BackupId.ToString("N"));
        Text(id.OperationId.ToString("N"));
        Text(id.Owner.Mode);
        Text(id.EnvironmentId);
        Number(1);
        Number(0);
        Number((int)FirstSlotWritePolicy.CreationPath.IndependentFiveIslandOverwrite);
        Text("private-copy");
        Text("private-copy");
        Text(Digest(first));
        var sides = new SortedDictionary<string, Backup.Fingerprint?>(StringComparer.Ordinal);
        for (int n = 0; n < 11; n++)
        {
            string name = $"island-v35-c0-l{n}";
            sides.Add(name, null);
            sides.Add(name + "-temp", null);
        }
        Text(Backup.SideDigest(sides));
        Text(input);
        Text(archive);
        Text("input");
        Text("archive");
        Text("layout");
        Text("table");
        Number(1);
        Text(Global);
        Require(reader.ReadInt64() == length);
        Text(receipt.Before);
        void Item(string name, Backup.Role role, bool exists = false)
        {
            Text(name);
            Number((int)role);
            Number((int)(exists ? Backup.Presence.Present : Backup.Presence.ConfirmedAbsent));
            Require(reader.ReadInt64() == (exists ? length : 0));
            Text(exists ? receipt.Before : "");
        }
        Item(Global, Backup.Role.SharedBackupOnly, true);
        Item(Global + "-temp", Backup.Role.Temporary);
        for (int n = 0; n < 11; n++)
        {
            string name = $"island-v35-c0-l{n}";
            Item(name, Backup.Role.Island);
            Item(name + "-temp", Backup.Role.Temporary);
        }
        Require(stream.Position == stream.Length);
    }

    private static V Restore(byte[] document, Identity id, byte[] progress)
    {
        Require(FiveIslandWorldInventory.Valid(document, id, progress));
        using var parsed = JsonDocument.Parse(First(document), new JsonDocumentOptions { MaxDepth = 128 });
        var row = parsed.RootElement;
        var game = Native.Restore(new(1, 0, 0, id.Difficulty, 0, V.Count), id,
            row.GetProperty("customChallengeSettingsString").GetString(), progress);
        if (game is not { Current: 1, VisitedCount: 1, Completed: false } || game.At(1).ObjectiveMet ||
            game.Capture().Progress.Purchased != V.Technology.Wood) throw new InvalidDataException();
        return game;
    }

    internal static void CheckChest(byte[] created, Identity id, byte[] progress)
    {
        var game = Restore(created, id, progress);
        Require(!game.At(1).BonusReleased && game.At(1).CollectedMask == 0);
        var links = JsonSerializer.Deserialize<BlockInventory.Link[]>(game.At(1).State)!;
        var chest = links.Single(l => l.Row.Site.Item == "core.chest");
        Require(links.Length == 8 && chest.Row.Gems == 3 && V.OpenBonus(ref game, id.Owner, 1) == 3 &&
            V.CollectBonus(ref game, id.Owner, 1, 1));
        var row = JsonNode.Parse(First(created))!;
        var objects = row["_islands"]![0]!["objects"]!.AsArray();
        var target = objects.Single(o => o!["uniqueID"]!.GetValue<string>() == chest.NativeId);
        Require(objects.Remove(target) && objects.Count == 7);
        var retained = links.Where(l => l != chest).ToArray();
        game = game.ObserveIsland(id.Owner, 1, JsonSerializer.Serialize(retained), false);
        var next = SHA256.HashData(FiveIslandProgressDocument.Encode(id, game));
        row["customChallengeSettingsString"] = Native.Encode(new(1, 0, 0, id.Difficulty, 0, V.Count), id, game);
        var expected = Splice.ReplaceEntry(created, 0, 10, SHA256.HashData(First(created)), Bytes(row.ToJsonString()))
            ?? throw new InvalidDataException();
        var merged = DetachedTests.SimulateSave(id, 0, progress, next, created, Pack(expected), created);
        var saved = Unpack(Pack(merged));
        Require(saved.SequenceEqual(expected));
        CheckReplacement(created, saved);
        var resumed = Restore(saved, id, next);
        Require(resumed.At(1) is { BonusReleased: true, CollectedMask: 2 } &&
            JsonSerializer.Deserialize<BlockInventory.Link[]>(resumed.At(1).State)!.SequenceEqual(retained) &&
            V.OpenBonus(ref resumed, id.Owner, 1) == 0 && !V.CollectBonus(ref resumed, id.Owner, 1, 1) &&
            resumed.PendingDrops(1).SequenceEqual(new[] { 0, 2 }) &&
            !FiveIslandWorldInventory.Valid(saved, id, progress) && !FiveIslandWorldInventory.Valid(created, id, next));
    }

    internal static bool Run(string name, string expected)
    {
        string stage = "arguments";
        try
        {
            if (!Guid.TryParseExact(name, "N", out var round) || round == Guid.Empty ||
                name != round.ToString("N") || expected.Length != 64 || !expected.All(Uri.IsHexDigit)) return false;
            var folder = Path.Combine(Path.GetTempPath(), "opencode", "ktc-menu-trial-1217", $"round-{round:N}");
            var input = Path.Combine(folder, "input");
            var root = Path.Combine(folder, "creation");
            var identity = Path.Combine(root, "identity");
            var result = Path.Combine(root, "result");
            stage = "receipt";
            CheckFolder(root, "archive", "identity", "receipt.json", "result");
            var bytes = Read(root, "receipt.json");
            Require(string.Equals(Digest(bytes), expected, StringComparison.OrdinalIgnoreCase));
            var receipt = JsonSerializer.Deserialize<Receipt>(bytes);
            if (receipt is not { Version: 1, Campaign: { NativeSlot: 0, EnvironmentId: "private-start", Difficulty: 2 } id,
                Digest.Length: 32, Before.Length: 64, After.Length: 64 } || !FiveIslandResumeIdentity.Valid(id) ||
                !bytes.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(receipt))) return false;
            stage = "identity";
            CheckFolder(identity, "five-island-ui1.json");
            Require(Read(identity, "five-island-ui1.json").SequenceEqual(
                JsonSerializer.SerializeToUtf8Bytes(new { Version = 1, Campaign = id })));
            stage = "backup";
            var key = id.BackupId.ToString("N");
            var archive = Path.Combine(root, "archive", key);
            var files = Path.Combine(archive, "files");
            CheckFolder(Path.Combine(root, "archive"), key);
            CheckFolder(archive, "files", "manifest");
            CheckFolder(files, Global);
            CheckFolder(input, Global);
            CheckFolder(result, Global);
            var original = Read(input, Global, 16 << 20);
            var packed = Read(result, Global, 16 << 20);
            Require(Digest(original) == receipt.Before && Digest(packed) == receipt.After &&
                original.SequenceEqual(Read(files, Global, 16 << 20)));
            var before = Unpack(original);
            stage = "manifest";
            Manifest(input, archive, receipt, original.LongLength, First(before));
            stage = "creation";
            var created = Unpack(packed);
            CheckReplacement(before, created);
            stage = "chest";
            CheckChest(created, id, receipt.Digest);
            stage = "recheck";
            Require(original.SequenceEqual(Read(input, Global, 16 << 20)) &&
                packed.SequenceEqual(Read(result, Global, 16 << 20)) && bytes.SequenceEqual(Read(root, "receipt.json")));
            Console.WriteLine("PASS isolated creation receipt, identity, original, backup, first-only replacement and reverse");
            Console.WriteLine("PASS in-memory chest save and reload, 8 to 7 primaries, no repeat payout or pickup, 2 gems pending");
            return true;
        }
        catch (Exception) { Console.Error.WriteLine($"Creation rejected at {stage}"); return false; }
    }
}
