using KingdomThreeIslands.Models;

namespace KingdomThreeIslands.Core;

// One natural save in one private process. No selection ticket, slot mapping or write authority.
// The game can return from SaveAsync before Filer starts. Never reorder this into a synchronous dispatch.
internal sealed class PrivateSaveTrace
{
    internal readonly record struct World(long Revision, nint Agent, nint Writer, SaveObservation.Context Context);
    internal static bool CanArrive(World departure, World arrival, int land) =>
        land is >= 0 and < 5 && departure.Context.Land is >= 0 and < 5 && departure.Context.Land != land &&
        departure.Context.Challenge == 0 && departure.Context.Candidate is
            { Index: 0, Challenge: 0, FirstChallenge: 0, Root: not 0, First: not 0, Size: 10 } &&
        departure.Revision >= 0 && departure.Agent != 0 && departure.Writer != 0 && departure.Agent != departure.Writer &&
        arrival == (departure with { Context = departure.Context with { Land = land } });
    internal readonly record struct Forward(nint Root, nint Callback, nint Closure, nint Wrapper, nint Target,
        nint PassedWrapper, nint Data, nint RootData);
    private enum Step { Initial, Island, Entered, Returned, Forwarding, Dispatched, Waiting, Wrapped, Disk, Written, Finished, Failed }
    private Step state;
    private World world;
    private long started;
    private nint callback, closure, payload, task;
    private int thread;
    private uint flags;
    internal string? Failure { get; private set; }
    internal bool Ready => state == Step.Wrapped;
    internal bool DiskReady => state == Step.Written;

    // The private coroutine does not issue a task or invoke the async wrapper.
    // Prove the actual receiver change and match the native buffer and iterator.
    internal bool DiskStart(World sample, nint agent, nint writer, nint iterator, nint data, nint rootData)
    {
        closure = iterator;
        payload = data;
        return Move(state == Step.Island && world == sample && agent == world.Agent && writer == world.Writer &&
            iterator != 0 && data != 0 && data == rootData && data != iterator,
            Step.Disk, "disk-start");
    }

    internal bool DiskReturn(World sample, nint writer, nint iterator, nint data, uint result) =>
        Move(state == Step.Disk && world == sample && writer == world.Writer && iterator == closure &&
            data == payload && result == 0x48, Step.Written, "disk-return");

    internal bool FinishDisk(World sample, long now, bool same) =>
        Move(DiskReady && same && Check(sample, now), Step.Finished, "disk-readback");

    internal bool Reject(string issue)
    {
        Failure ??= issue;
        state = Step.Failed;
        return false;
    }

    private bool Move(bool valid, Step next, string issue)
    {
        if (!valid || state == Step.Failed) return Reject(issue);
        state = next;
        return true;
    }

    internal bool Begin(World sample, SaveObservation.IslandCall island, long now)
    {
        world = sample;
        started = now;
        return Move(state == Step.Initial && sample.Revision >= 0 && sample.Agent != 0 && sample.Writer != 0 &&
            sample.Agent != sample.Writer && island.Matches(sample.Context) && sample.Context.Candidate is
                { Root: not 0, First: not 0, Index: 0, Size: 10, Capacity: >= 10, List: not 0, Items: not 0 },
            Step.Island, "island");
    }

    internal bool Enter(World sample, nint root, nint original)
    {
        callback = original;
        return Move(state == Step.Island && world == sample && root == world.Context.Candidate?.Root &&
            original != 0 && original != root, Step.Entered, "entry");
    }

    internal bool Return(World sample, nint root) =>
        Move(state == Step.Entered && world == sample && root == world.Context.Candidate?.Root, Step.Returned, "return");

    internal bool Forwarded(Forward call, int caller)
    {
        (closure, payload, thread) = (call.Closure, call.Data, caller);
        return Move(state == Step.Returned && caller > 0 && call.Root == world.Context.Candidate?.Root &&
            call.Callback == callback && closure != 0 && closure == call.Target && call.Wrapper != 0 &&
            call.Wrapper == call.PassedWrapper && call.Wrapper != callback && payload != 0 &&
            payload == call.RootData && closure != callback && closure != call.Wrapper, Step.Forwarding, "filer");
    }

    internal bool Dispatch(int caller, nint agent, nint writer, nint data, nint result)
    {
        task = result;
        return Move(state == Step.Forwarding && caller == thread && agent == world.Agent && writer == world.Writer &&
            data == payload && result != 0 && result != agent && result != writer && result != payload &&
            result != closure && result != callback, Step.Dispatched, "dispatch");
    }

    internal bool Leave(int caller) =>
        Move(state == Step.Dispatched && caller == thread, Step.Waiting, "filer-return");

    internal bool Wrapper(nint instance, uint result)
    {
        flags = result;
        return Move(state == Step.Waiting && instance == closure, Step.Wrapped, "wrapper");
    }

    internal bool Check(World sample, long now) => state != Step.Failed &&
        (world == sample || Reject("identity-changed")) &&
        (now >= started && now - started <= 30000 || Reject("timeout"));

    internal bool Finish(World sample, long now, nint actualTask, bool ranToCompletion,
        uint taskResult, bool readBack) =>
        Move(Ready && Check(sample, now) && actualTask == task && ranToCompletion && flags == taskResult &&
            FirstSlotNativeSaveResultClassifier.Classify(FirstSlotSaveResultSource.DotNetAgentTask, taskResult)
                .LocalApiSequenceReturnedSuccessfully && readBack, Step.Finished, "completion");
}
