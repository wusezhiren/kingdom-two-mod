using System.IO.Compression;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using static KingdomThreeIslands.Core.SlotPairing;
using static Pairing;

internal static class Cases
{
    private static int checks;
    private static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException();
        checks++;
    }

    private sealed class BlockWrite(int blockAt, CancellationToken expected) : MemoryStream(new byte[32])
    {
        internal int Writes;
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken token = default)
        {
            Check(token == expected);
            return ++Writes == blockAt ? new ValueTask(Task.Delay(Timeout.Infinite, token)) : ValueTask.CompletedTask;
        }
    }

    private static async Task ExpectDeadline(Task pending, CancellationToken deadline)
    {
        try { await pending.WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { checks++; return; }
        throw new InvalidOperationException();
    }

    private static async Task Deadlines(Row?[] rows)
    {
        foreach (int position in new[] { 1, 2 })
        {
            using var deadline = new CancellationTokenSource(150);
            using var sink = new BlockWrite(position, deadline.Token);
            await ExpectDeadline(Exchange(sink, rows, deadline.Token), deadline.Token);
            Check(sink.Writes == position);
        }
        var name = Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var timeout = new CancellationTokenSource(3000);
        var token = timeout.Token;
        var result = Receive(server, rows, 0, token);
        await client.ConnectAsync(token);
        await client.ReadExactlyAsync(new byte[32], token);
        await client.WriteAsync(new byte[] { 1, 1 }, token); // header and only one byte of payload
        timeout.CancelAfter(150);
        await ExpectDeadline(result, token);
    }

    internal static async Task Run()
    {
        Environment.SetEnvironmentVariable("KTI_T03_PAIR", null);
        Check(Session is null);
        int disabledReads = 0;
        Once(() => { disabledReads++; return null; });
        Check(disabledReads == 0);
        const string flag = "-kti-t03-pair";
        var guid = Guid.NewGuid();
        var id = guid.ToString("N");
        var second = Guid.NewGuid().ToString("N");
        Check(Resolve(["game", "-other", flag, id.ToUpperInvariant()], null) == "KTI.T03." + id);
        Check(Resolve(["game"], id) == "KTI.T03." + id);
        Check(Resolve(["game", flag, id], id) == null && Resolve(["game", flag, id], second) == null);
        foreach (string[] args in new string[][] {
            ["game", flag], ["game", flag, id, flag, id], ["game", flag, id, flag, second],
            ["game", flag, guid.ToString()], ["game", flag, new string('0',32)], ["game", flag, " " + id],
            ["game", flag, new string('z',32)], ["game", flag + "=" + id], ["game", flag.ToUpperInvariant(), id],
            ["game", flag, id, flag + "=" + second], ["game", "-" + flag, id] })
            Check(Resolve(args, null) == null);
        var key = RandomNumberGenerator.GetBytes(32);
        Row a = new(1, 2, 0), b = new(2, 2, 0);
        Row?[] rows = [a, null, b];
        var bytes = Project(rows, key);
        Check(!Project(rows, RandomNumberGenerator.GetBytes(32)).SequenceEqual(bytes));
        foreach (var (other, result) in new (Row?[], string)[] {
            (rows, "true"), ([b,null,a], "false"), ([a,b,null], "false"), ([a,null], "false"),
            ([a,null,b,new Row(3,2,0)], "false"), ([a,null,a], "unknown"), ([null,null,b], "unknown"),
            ([null], "unknown"), ([a,null,new Row(2,3,0)], "false"), ([a,null,new Row(2,2,1)], "false") })
        {
            var p = Project(other, key);
            Check(Compare(bytes,p).EndsWith("=" + result) && Compare(p,bytes).EndsWith("=" + result));
        }
        const string item = "\"challengeId\":-0,\"biomeIndex\":2,\"realStartDateTime\":1";
        var json = Encoding.UTF8.GetBytes("{\"challenges\":[{}],\"campaigns\":[{" + item + "},null,{" + item[..^1] + "2}]}");
        using var compressed = new MemoryStream();
        using (var gz = new GZipStream(compressed, CompressionLevel.Fastest,true)) gz.Write(json);
        Check(Decode(compressed.ToArray()).SequenceEqual(rows));
        foreach (var bad in new[] { "{}", "{\"campaigns\":[],\"campaigns\":[null]}", "{\"campaigns\":[]}",
            "{\"campaigns\":[{}]}", "{\"campaigns\":[{" + item + ",\"challengeId\":1}]}",
            "{\"campaigns\":[{" + item + "e1}]}", "{\"campaigns\":[" + string.Join(',', Enumerable.Repeat("null",129)) + "]}" })
        {
            bool rejected = false;
            try { Parse(Encoding.UTF8.GetBytes(bad)); }
            catch (Exception) { rejected = true; }
            Check(rejected);
        }
        bool truncated = false;
        try { Decode(compressed.ToArray()[..^1]); }
        catch (Exception) { truncated = true; }
        Check(truncated);
        await Deadlines(rows);
        Environment.SetEnvironmentVariable("KTI_T03_PAIR", Guid.NewGuid().ToString("N"));
        using var pipe = new NamedPipeServerStream(Session!,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var timeout = new CancellationTokenSource(5000);
        using var local = new NamedPipeClientStream(".", Session!, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var stale = Receive(pipe, rows, DateTime.UtcNow.Ticks, timeout.Token);
        await local.ConnectAsync(timeout.Token);
        bool rejectedStart = false;
        try { await stale; }
        catch (InvalidDataException) { rejectedStart = true; }
        Check(rejectedStart);
        pipe.Disconnect();
        var task = Receive(pipe, rows, 0, timeout.Token);
        int invalid = 0;
        Once(() => { invalid++; return null; });
        Once(() => { invalid++; throw new InvalidDataException(); });
        Once(() => { invalid++; return []; });
        Once(() => { invalid++; return new Row?[Limit + 1]; });
        Check(invalid == 4);
        int reads = 0;
        Once(() => { reads++; return rows; });
        Once(() => { reads++; return null; });
        Check((await task) == "disk=3 memory=3 diskNull=1 memoryNull=1 diskDuplicates=0 memoryDuplicates=0 matches=3 uniqueSameOrder=true" && reads == 1);
        Console.WriteLine($"checks={checks}");
    }
}
