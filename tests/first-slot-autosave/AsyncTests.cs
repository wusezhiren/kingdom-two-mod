using System.IO.Compression;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using Candidate = KingdomThreeIslands.Models.FirstSlotAsyncCandidate;
using static Fixture;

internal static class AsyncTests
{
    private static byte[] Pack(string text)
    {
        using var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, true)) gzip.Write(Bytes(text));
        return stream.ToArray();
    }

    internal static void Run()
    {
        int valid = 0, invalid = 0;
        void Trial(int island, int difficulty, int second, string? fault = null)
        {
            var f = new Fixture(island, difficulty, true, second);
            var selected = f.Selected;
            var world = new PrivateSaveTrace.World(18, 90, 91, selected.Request.Save);
            var mapping = selected.Request.Panel.Mapping!;
            var current = new Candidate.Active(f.Id, mapping, mapping.Evidence.Binding!, true, 4, world,
                selected.FirstDigest, selected.PreviousProgress, selected.CurrentProgress);
            bool finishing = false;
            Candidate? adapter = null;
            adapter = new(() =>
            {
                if (finishing && fault == "reentrant") adapter!.Invalidate();
                return current;
            });
            if (fault == "mapping") current = current with { Mapping = current.Mapping with { NativeSlot = 1 } };
            if (fault == "binding") current = current with { Request = new(current.Request.OperationId, new(), new()) };
            if (fault == "network") current = current with { OrdinaryLocal = false };
            if (fault == "other campaign") current = current with { ActiveCampaign = 5 };
            if (fault is "alias" or "missing")
            {
                var target = world.Context.Candidate!.Value;
                target = target with { Later = target.Later with { S7 = fault == "alias" ? target.First : 0 } };
                current = current with { World = world with { Context = world.Context with { Candidate = target } } };
            }
            if (fault == "identity") current = current with { Campaign = f.Id with { Generation = Guid.NewGuid() } };
            if (fault == "wrong island") f.Output = f.Output.Replace("away", "edited");
            var data = Pack(f.Output);
            if (fault == "damaged") data[^8] ^= 1;
            if (fault == "oversized") data[^1] = 16;
            if (fault == "short") data = new byte[10];
            var source = Bytes(f.Before);
            adapter.Begin(current, new(0, island - 1, 0), source, 100);
            source[0] = 0;
            adapter.Enter(1, 40);
            if (fault != "late return") adapter.Returned(1);
            adapter.Check(101);
            Task.Run(() =>
            {
                adapter.Forwarded(new(1, 40, 41, 42, 41, 42, 43, 43));
                adapter.Dispatch(90, 91, 43, 44, data);
                adapter.Leave();
            }).GetAwaiter().GetResult();
            if (fault == "late return") adapter.Returned(1);
            if (fault == "back") adapter.Invalidate();
            if (fault == "context") current = current with { World = world with { Revision = 19 } };
            if (fault == "different file") data = Pack(f.Output + " ");
            if (fault == "mutated buffer") data[5] ^= 1;
            adapter.Wrapper(fault == "closure" ? 49 : 41, 0x48);
            if (fault == "duplicate") adapter.Wrapper(41, 0x48);
            if (fault == "stale") f.Latest = f.Latest.Replace("original", "replaced");
            finishing = true;
            var candidate = adapter.Finish(fault == "expired" ? 30101 : 200, fault == "task" ? 45 : 44,
                fault == "failed" ? TaskStatus.Faulted : TaskStatus.RanToCompletion, 0x48, data, Bytes(f.Latest));
            if (fault == null)
            {
                if (candidate == null || !candidate.SequenceEqual(Bytes(f.Expected))) throw new Exception("async merge");
                valid++;
            }
            else
            {
                if (candidate != null) throw new Exception(fault);
                invalid++;
            }
            if (adapter.Finish(201, 44, TaskStatus.RanToCompletion, 0x48, data, Bytes(f.Latest)) != null)
                throw new Exception("async replay");
        }
        foreach (int second in new[] { 2, 3 })
        for (int island = 1; island <= 5; island++)
        for (int d = 0; d < 5; d++) Trial(island, d, second);
        foreach (var fault in new[] { "mapping", "binding", "network", "other campaign", "alias", "missing",
            "identity", "wrong island", "damaged", "oversized", "short",
            "late return", "back", "context", "different file", "mutated buffer", "closure", "duplicate", "stale",
            "expired", "task", "failed", "reentrant" }) Trial(5, 3, 2, fault);
        Console.WriteLine($"PASS asynchronous first-slot candidates: {valid} exact replacements, {invalid} rejected, no replay");
    }
}
