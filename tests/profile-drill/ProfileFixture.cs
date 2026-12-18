using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using KingdomThreeIslands.Models;

namespace KingdomThreeIslands.Core;

// Inputs are launch-time copies only. A command contains a round and fingerprints, never a path.
internal sealed class ProfileFixture
{
    internal const string Global = "global-v35";
    internal readonly string Folder;
    internal readonly string Scratch;
    internal readonly bool Restore;
    internal readonly string FirstIsland;
    internal readonly byte[] Packed;
    private readonly (int Start, int Biome, int Challenge)[] projection;

    internal static void CheckFolder(string path)
    {
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if (!dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
    }

    internal static byte[] Input(string path, string expected)
    {
        CheckFolder(Path.GetDirectoryName(path)!);
        var file = new FileInfo(path);
        if (file.LinkTarget != null || file.Length is < 18 or > 16 << 20) throw new IOException();
        var bytes = File.ReadAllBytes(path);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected) throw new InvalidDataException();
        using var gzip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        var length = BitConverter.ToInt32(bytes, bytes.Length - 4);
        if (length is <= 0 or > FirstSlotSpliceVerifier.MaxBytes) throw new InvalidDataException();
        var data = new byte[length];
        for (int i = 0; i < length;)
        {
            int n = gzip.Read(data, i, length - i);
            if (n == 0) throw new EndOfStreamException();
            i += n;
        }
        if (gzip.ReadByte() != -1) throw new InvalidDataException();
        return data;
    }

    internal ProfileFixture()
    {
        var temp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
        if (!OperatingSystem.IsWindows() || !Path.TrimEndingDirectorySeparator(Path.GetTempPath()).Equals(temp,
            StringComparison.OrdinalIgnoreCase)) throw new IOException();
        var home = Path.Combine(temp, "opencode", "ktc-menu-trial-1217");
        CheckFolder(home);
        var file = new FileInfo(Path.Combine(home, "profile-drill.txt"));
        if (file.LinkTarget != null || file.Length is not (97 or 162) ||
            Math.Abs((DateTime.UtcNow - file.LastWriteTimeUtc).TotalMinutes) > 5) throw new IOException();
        var parts = File.ReadAllText(file.FullName).Split(' ');
        if (parts is not [_, { Length: 64 }] and not [_, { Length: 64 }, { Length: 64 }] ||
            !Guid.TryParseExact(parts[0], "N", out var round) || round == Guid.Empty) throw new InvalidDataException();
        var parent = Path.Combine(home, $"round-{round:N}");
        var before = Input(Path.Combine(parent, "before", "saves", "Release", Global), parts[1]);
        if (!FirstSlotSpliceVerifier.TryReadEntry(before, 0, 10, out var old)) throw new InvalidDataException();
        Restore = parts.Length == 3;
        var data = before;
#if PRIVATE_BLOCK_DRILL
        if (ProfileDrill.ImportActive(parent, before, out var imported))
        {
            if (Restore) throw new InvalidDataException();
            data = imported;
            Restore = true;
        }
        else
#endif
        if (Restore)
        {
            var donor = Input(Path.Combine(parent, "donor.gz"), parts[2]);
            if (!FirstSlotSpliceVerifier.TryReadEntry(donor, 0, 10, out var first)) throw new InvalidDataException();
            data = FirstSlotSpliceVerifier.ReplaceEntry(before, 0, 10, SHA256.HashData(old), first)
                ?? throw new InvalidDataException();
        }
        using var json = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 128 });
        var root = json.RootElement;
        var rows = root.GetProperty("campaigns");
        int Int(JsonElement item, string key) => item.GetProperty(key).GetInt32();
        projection = rows.EnumerateArray().Select(row => (Int(row, "realStartDateTime"), Int(row, "biomeIndex"),
            Int(row, "challengeId"))).ToArray();
        if (Int(root, "_currentCampaign") != 0 || Int(root, "_currentChallenge") != 0 || projection[0].Challenge != 0 ||
            projection.Distinct().Count() != 10 || root.TryGetProperty("currentCampaign", out _) ||
            root.TryGetProperty("currentChallenge", out _)) throw new InvalidDataException();
        var islands = rows[0].GetProperty("_islands");
        int land = Int(rows[0], "currentLand");
        FirstIsland = FormattableString.Invariant($"island-v35-c0-l{land}");
        double days = rows[0].GetProperty("playTimeDays").GetDouble();
        if (land is < 0 or > 10 || (Restore ? !(days > 0 && double.IsFinite(days) && Int(islands[land], "land") == land &&
            islands[land].GetProperty("objects").GetArrayLength() > 0 && islands[land].GetProperty("savedWithRevisions").GetArrayLength() > 0)
            : days != 0 || land < islands.GetArrayLength())) throw new InvalidDataException();

        using var output = new MemoryStream();
        using (var zip = new GZipStream(output, CompressionLevel.Fastest, true)) zip.Write(data);
        Packed = output.ToArray();
        Folder = Path.Combine(parent, "input");
        Scratch = Path.Combine(parent, "output");
        foreach (var path in new[] { Folder, Scratch })
        {
            if (Directory.Exists(path)) throw new IOException();
            Directory.CreateDirectory(path);
            CheckFolder(path);
            if (Directory.EnumerateFileSystemEntries(path).Any()) throw new IOException();
        }
        using var seed = new FileStream(Path.Combine(Folder, Global), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        seed.Write(Packed);
        seed.Flush(true);
    }

    internal bool Matches(GlobalSaveData root)
    {
        var rows = root.campaigns;
        if (root._currentCampaign != 0 || root._currentChallenge != 0 || rows == null || rows.Count != 10) return false;
        int version = rows._version;
        for (int i = 0; i < 10; i++)
        {
            var row = rows[i];
            if (row == null || (row.realStartDateTime, row.biomeIndex, row.challengeId) != projection[i] ||
                !root.TryGetCampaign(i, 0, out var found) || found?.Pointer != row.Pointer) return false;
        }
        return version == rows._version && rows.Pointer == root.campaigns.Pointer && root.Pointer == GlobalSaveData._loaded?.Pointer;
    }
}
