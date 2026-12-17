using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using static KingdomThreeIslands.Core.SlotPairing;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

internal static class Pairing
{
    internal const string Unknown = "uniqueSameOrder=unknown";

    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args is ["test"]) { await Cases.Run(); return 0; }
            if (args is ["check"])
            {
                var snapshot = VerifiedCopy();
                Console.WriteLine($"disk={snapshot.Length} diskNull={snapshot.Count(x => x is null)} diskDuplicates={snapshot.Length - snapshot.Distinct().Count()} {Unknown}");
                return 0;
            }
            if (args is not ["pair"]) throw new InvalidDataException();
            var session = Session ?? throw new InvalidDataException();
            var rows = VerifiedCopy();
            using var server = new NamedPipeServerStream(session, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var result = Receive(server, rows, DateTime.UtcNow.Ticks, timeout.Token);
            if (!result.IsCompleted) Console.WriteLine("verifiedCopies=1 readyReceivers=1");
            Console.WriteLine(await result);
            return 0;
        }
        catch (Exception) { Console.WriteLine(Unknown); return 1; }
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle,
        [Out] uint[] info);

    private static void Private(System.Security.AccessControl.FileSystemSecurity acl)
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        var sid = typeof(System.Security.Principal.SecurityIdentifier);
        Need(identity.User != null && identity.User.Equals(acl.GetOwner(sid)));
        foreach (System.Security.AccessControl.FileSystemAccessRule rule in acl.GetAccessRules(true, true, sid))
            Need(rule.AccessControlType != System.Security.AccessControl.AccessControlType.Allow ||
                rule.IdentityReference.Equals(identity.User));
    }

    internal static Row?[] VerifiedCopy()
    {
        string temp = Path.GetFullPath(Path.GetTempPath());
        if (!OperatingSystem.IsWindows() || temp.StartsWith(@"\\") ||
            !Path.TrimEndingDirectorySeparator(temp).Equals(Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "Temp"), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var dir = new DirectoryInfo(Path.Combine(temp, "KTI-T03-isolated"));
        for (var d = dir; d != null; d = d.Parent)
            if ((d.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
        Private(dir.GetAccessControl());
        var path = Path.Combine(dir.FullName, "snapshot.gz");
        const FileAttributes mask = FileAttributes.ReadOnly | FileAttributes.ReparsePoint | FileAttributes.Directory;
        if ((File.GetAttributes(path) & mask) != FileAttributes.ReadOnly) throw new InvalidDataException();
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var info = new uint[13]; // BY_HANDLE_FILE_INFORMATION: attributes and nNumberOfLinks
        if (!GetFileInformationByHandle(file.SafeFileHandle, info) || info[10] != 1 ||
            ((FileAttributes)info[0] & mask) != FileAttributes.ReadOnly || file.Length is < 18 or > 16*1024*1024)
            throw new InvalidDataException();
        Private(file.GetAccessControl());
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var expected = Convert.FromHexString(Environment.GetEnvironmentVariable("KTI_T03_EXPECTED") ?? "");
        if (!CryptographicOperations.FixedTimeEquals(expected, SHA256.HashData(bytes))) throw new InvalidDataException();
        return Decode(bytes);
    }

    internal static Row?[] Decode(byte[] bytes)
    {
        int size = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 4));
        if (size is < 1 or > 64*1024*1024) throw new InvalidDataException();
        using var stream = new MemoryStream(bytes, false);
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        var buffer = new byte[size];
        gzip.ReadExactly(buffer);
        if (gzip.ReadByte() != -1) throw new InvalidDataException();
        return Parse(buffer);
    }

    internal static Row?[] Parse(ReadOnlySpan<byte> json)
    {
        if (json.StartsWith("\uFEFF"u8)) json = json[3..];
        var r = new Utf8JsonReader(json);
        Need(r.Read() && r.TokenType == JsonTokenType.StartObject);
        List<Row?>? rows = null;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            bool ordinary = r.ValueTextEquals("campaigns"u8);
            Need(r.Read());
            if (!ordinary) { r.Skip(); continue; }
            Need(rows == null && r.TokenType == JsonTokenType.StartArray);
            rows = new();
            while (r.Read() && r.TokenType != JsonTokenType.EndArray)
            {
                Need(rows.Count < Limit);
                if (r.TokenType == JsonTokenType.Null) { rows.Add(null); continue; }
                Need(r.TokenType == JsonTokenType.StartObject);
                int? start = null, biome = null, challenge = null;
                while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                {
                    if (r.ValueTextEquals("realStartDateTime"u8)) start = Integer(ref r, start);
                    else if (r.ValueTextEquals("biomeIndex"u8)) biome = Integer(ref r, biome);
                    else if (r.ValueTextEquals("challengeId"u8)) challenge = Integer(ref r, challenge);
                    else { Need(r.Read()); r.Skip(); }
                }
                if (start == null || biome == null || challenge == null) throw new InvalidDataException();
                rows.Add(new Row(start.Value, biome.Value, challenge.Value));
            }
        }
        Need(r.TokenType == JsonTokenType.EndObject && !r.Read() && rows?.Count > 0);
        return rows!.ToArray();
    }

    private static int Integer(ref Utf8JsonReader r, int? previous)
    {
        Need(previous == null && r.Read() && r.TokenType == JsonTokenType.Number);
        return r.GetInt32();
    }

    private static void Need(bool valid)
    {
        if (!valid) throw new InvalidDataException();
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out int pid);

    internal static async Task<string> Receive(NamedPipeServerStream server, Row?[] rows, long verified, CancellationToken token)
    {
        await server.WaitForConnectionAsync(token);
        var header = new byte[1];
        Need(GetNamedPipeClientProcessId(server.SafePipeHandle, out int pid));
        using var client = System.Diagnostics.Process.GetProcessById(pid);
        long start = client.StartTime.ToUniversalTime().Ticks;
        Need(start > verified && start <= DateTime.UtcNow.Ticks);
        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            await server.WriteAsync(key, token);
            await server.ReadExactlyAsync(header.AsMemory(0, 1), token);
            Need(header[0] is > 0 and <= Limit);
            var memory = new byte[33 * header[0]];
            await server.ReadExactlyAsync(memory.AsMemory(), token);
            token.ThrowIfCancellationRequested();
            return Compare(Project(rows, key), memory);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    internal static string Compare(byte[] disk, byte[] memory)
    {
        static ReadOnlySpan<byte> Item(byte[] a, int i) => a.AsSpan(i * 33, 33);
        static (int count, int empty, int duplicates) Count(byte[] a)
        {
            Need(a.Length is > 0 and <= Limit * 33 && a.Length % 33 == 0);
            int n = a.Length / 33, empty = 0, duplicates = 0;
            for (int i = 0; i < n; ++i)
            {
                var item = Item(a, i);
                Need(item[0] == 1 || (item[0] == 0 && !item.ContainsAnyExcept((byte)0)));
                if (item[0] == 0) empty++;
                for (int j = 0; j < i; j++)
                    if (item.SequenceEqual(Item(a, j))) { duplicates++; break; }
            }
            return (n, empty, duplicates);
        }
        var d = Count(disk);
        var m = Count(memory);
        int matches = 0;
        for (int i = 0; i < Math.Min(d.count, m.count); i++)
            if (Item(disk, i).SequenceEqual(Item(memory, i))) matches++;
        string result = d.duplicates + m.duplicates > 0 || d.empty == d.count || m.empty == m.count
            ? "unknown" : d.count == m.count && matches == d.count ? "true" : "false";
        return $"disk={d.count} memory={m.count} diskNull={d.empty} memoryNull={m.empty} " +
            $"diskDuplicates={d.duplicates} memoryDuplicates={m.duplicates} matches={matches} uniqueSameOrder={result}";
    }
}
