using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Cryptography;

namespace KingdomThreeIslands.Core;

internal static class SlotPairing
{
    internal const int Limit = 128;
    internal static string? Session => Resolve(Environment.GetCommandLineArgs(),
        Environment.GetEnvironmentVariable("KTI_T03_PAIR"));

    internal static string? Resolve(string[] args, string? value)
    {
        const string flag = "-kti-t03-pair";
        for (int i = 1; i < args.Length; i++)
        {
            if (!args[i].Contains(flag, StringComparison.OrdinalIgnoreCase)) continue;
            if (args[i] != flag || value != null || ++i == args.Length) return null;
            value = args[i];
        }
        return value?.Length == 32 && Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty
            ? "KTI.T03." + id.ToString("N") : null;
    }
    internal readonly record struct Row(int Start, int Biome, int Challenge);

    // One byte presence tag followed by a session-only MAC. No identity or index in the projection.
    internal static byte[] Project(Row?[] rows, byte[] key)
    {
        if (rows.Length is < 1 or > Limit || key.Length != 32) throw new InvalidDataException();
        var data = new byte[rows.Length * 33];
        Span<byte> input = stackalloc byte[12];
        for (int i = 0; i < rows.Length; i++)
        {
            if (rows[i] is not Row row) continue;
            BinaryPrimitives.WriteInt32LittleEndian(input, row.Start);
            BinaryPrimitives.WriteInt32LittleEndian(input[4..], row.Biome);
            BinaryPrimitives.WriteInt32LittleEndian(input[8..], row.Challenge);
            data[33 * i] = 1;
            HMACSHA256.HashData(key, input, data.AsSpan(33 * i + 1, 32));
        }
        return data;
    }

    private static int _claimed;
    internal static void Once(Func<Row?[]?> read)
    {
        if (Volatile.Read(ref _claimed) != 0 || Session is not string session) return;
        Row?[]? rows;
        try { rows = read(); }
        catch (Exception) { return; }
        // Retry only invalid snapshots within the existing Structure budget. Never retry transport.
        if (rows is not { Length: > 0 and <= Limit } || Interlocked.Exchange(ref _claimed, 1) != 0) return;
        // Only detached integers leave Update. No game APIs, logging or file paths on the worker.
        _ = Task.Run(() => Send(session, rows));
    }

    private static async Task Send(string session, Row?[] rows)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var token = timeout.Token;
            using var pipe = new NamedPipeClientStream(".", session, PipeDirection.InOut,
                PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            await pipe.ConnectAsync(token);
            await Exchange(pipe, rows, token);
        }
        catch (Exception) { /* Receiver reports unknown on timeout or incomplete exchange. */ }
    }

    internal static async Task Exchange(Stream pipe, Row?[] rows, CancellationToken token)
    {
        var key = new byte[32];
        try
        {
            for (int n = 0; n < key.Length;)
            {
                int got = await pipe.ReadAsync(key.AsMemory(n), token);
                if (got == 0) throw new EndOfStreamException();
                n += got;
            }
            await pipe.WriteAsync(new byte[] { (byte)rows.Length }, token);
            await pipe.WriteAsync(Project(rows, key).AsMemory(), token);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
