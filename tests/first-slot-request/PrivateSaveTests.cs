using KingdomThreeIslands.Core;
using World = KingdomThreeIslands.Core.PrivateSaveTrace.World;

internal static class PrivateSaveTests
{
    internal static void Run()
    {
        var world = new World(14, 20, 21, new Fixture().Current.Save);
        var island = new SaveObservation.IslandCall(0, 0, 0);
        var forward = new PrivateSaveTrace.Forward(1, 40, 41, 42, 41, 42, 43, 43);
        var trace = new PrivateSaveTrace();
        Func<bool>[] steps = [
            () => trace.Begin(world, island, 100),
            () => trace.Enter(world, 1, 40),
            () => trace.Return(world, 1),
            () => trace.Forwarded(forward, 8),
            () => trace.Dispatch(8, 20, 21, 43, 44),
            () => trace.Leave(8),
            () => trace.Wrapper(41, 72),
            () => trace.Finish(world, 300, 44, true, 72, true)
        ];
        int n = 0;
        void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException($"Private save test {n}");
            n++;
        }
        void Start(int count)
        {
            trace = new();
            foreach (var step in steps.Take(count)) Check(step());
        }
        void Reject(int i, Func<bool> invalid)
        {
            Start(i);
            Check(!invalid());
            Check(trace.Failure != null && !trace.Ready);
            foreach (var step in steps.Skip(i)) Check(!step());
        }
        for (int i = 0; i < 5; i++)
        for (int j = 0; j < 5; j++)
        {
            var from = world with { Context = world.Context with { Land = i } };
            var to = world with { Context = world.Context with { Land = j } };
            Check(PrivateSaveTrace.CanArrive(from, to, j) == (i != j));
            Check(!PrivateSaveTrace.CanArrive(from, to with { Revision = 15 }, j));
            Check(!PrivateSaveTrace.CanArrive(from, to with { Writer = 22 }, j));
            Check(!PrivateSaveTrace.CanArrive(from, to with { Agent = 28 }, j));
            Check(!PrivateSaveTrace.CanArrive(from, to with { Context = to.Context with { Challenge = 1 } }, j));
            Check(!PrivateSaveTrace.CanArrive(from, to with { Context = to.Context with {
                Candidate = to.Context.Candidate!.Value with { First = 456 } } }, j));
            Check(!PrivateSaveTrace.CanArrive(from, to, 5));
            Check(!PrivateSaveTrace.CanArrive(from, to, -1));
        }
        Start(steps.Length);
        Check(!steps[^1]());
        for (int i = 0; i < steps.Length; i++)
        {
            if (i > 0) Reject(i, steps[i - 1]);
            if (i + 1 < steps.Length) Reject(i, steps[i + 1]);
        }
        Reject(0, () => trace.Begin(world, island with { Index = 1 }, 100));
        Reject(0, () => trace.Begin(world, island with { Challenge = 1 }, 100));
        Reject(0, () => trace.Begin(world, island with { Land = 1 }, 100));
        Reject(0, () => trace.Begin(world with { Writer = world.Agent }, island, 100));
        Reject(1, () => trace.Enter(world, 2, 40));
        Reject(2, () => trace.Return(world with { Revision = 15 }, 1));
        foreach (var bad in new[] { forward with { Root = 2 }, forward with { Callback = 50 },
            forward with { Closure = 0 }, forward with { Wrapper = 40 }, forward with { Target = 44 },
            forward with { PassedWrapper = 50 }, forward with { Data = 0 }, forward with { RootData = 44 } })
            Reject(3, () => trace.Forwarded(bad, 8));
        Reject(4, () => trace.Dispatch(7, 20, 21, 43, 44));
        Reject(4, () => trace.Dispatch(8, 22, 21, 43, 44));
        Reject(4, () => trace.Dispatch(8, 20, 22, 43, 44));
        Reject(4, () => trace.Dispatch(8, 20, 21, 42, 44));
        Reject(4, () => trace.Dispatch(8, 20, 21, 43, 0));
        Reject(5, () => trace.Leave(9));
        Reject(6, () => trace.Wrapper(42, 72));
        bool Disk() => trace.DiskStart(world, 20, 21, 50, 51, 51);
        bool Returned() => trace.DiskReturn(world, 21, 50, 51, 0x48);
        Start(1);
        Check(Disk() && !trace.DiskReady && Returned() && trace.DiskReady && trace.FinishDisk(world, 200, true));
        Check(!trace.FinishDisk(world, 201, true));
        Reject(0, Disk);
        Reject(1, Returned);
        Reject(2, Disk);
        Reject(1, () => trace.DiskStart(world, 20, 22, 50, 51, 51));
        Reject(1, () => trace.DiskStart(world, 20, 21, 50, 51, 52));
        foreach (Func<bool> bad in new Func<bool>[] {
            Disk, () => trace.DiskReturn(world, 21, 49, 51, 72),
            () => trace.DiskReturn(world, 20, 50, 51, 72),
            () => trace.DiskReturn(world, 21, 50, 52, 72),
            () => trace.DiskReturn(world, 21, 50, 51, 0x288),
            () => trace.DiskReturn(world with { Revision = 15 }, 21, 50, 51, 72),
            () => trace.FinishDisk(world, 201, true)
        }) {
            Start(1);
            Check(Disk() && !bad() && !Returned() && !trace.DiskReady);
        }
        Start(1);
        Check(Disk() && Returned() && !trace.FinishDisk(world, 201, false));
        Start(1);
        Check(Disk() && Returned() && !trace.FinishDisk(world, 30101, true));
        Reject(6, () => trace.Check(world, 30101));
        Reject(6, () => trace.Check(world with { Revision = 16 }, 301));
        Reject(7, () => trace.Finish(world, 300, 45, true, 72, true));
        Reject(7, () => trace.Finish(world, 300, 44, false, 72, true));
        Reject(7, () => trace.Finish(world, 300, 44, true, 72, false));
        Reject(7, () => trace.Finish(world, 300, 44, true, 1, true));
        Start(6);
        Check(trace.Wrapper(41, 0x288));
        Check(!trace.Finish(world, 300, 44, true, 0x288, true));
        Console.WriteLine($"PASS {n} private async and coroutine save checks");
    }
}
