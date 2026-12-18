using HarmonyLib;
using KingdomThreeIslands.Patches;
using Bytes = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>;
using Callback = Il2CppSystem.Action<Coatsink.Common.SaveLoadResult>;
using Closure = GlobalSaveData.__c__DisplayClass90_0;
using SaveTask = Il2CppSystem.Threading.Tasks.Task<Coatsink.Common.SaveLoadResult>;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private static readonly object traceLock = new();
    private static PrivateSaveTrace? trace;
    private static PrivateSaveTrace.World baseline;
    private static bool armed, ended;
    private static int ownerThread;
    private static SaveTask? issued;
    private static byte[]? dispatched;
    private static int completedWrites;
    private static Callback? initialCallback;
    private static Closure? allocated;
    private static GlobalSaveData._Save_d__92? diskGlobal;
    private static Filer._Save_d__45? diskForward;
    private static bool diskComplete;

    private static void EnterDiskGlobal(GlobalSaveData._Save_d__92 __instance)
    {
        if (__instance.__1__state != 0) return;
        Watch("global-coroutine", () =>
        {
            if (trace == null || diskGlobal != null || CurrentWorld() != baseline ||
                __instance.__4__this?.Pointer != baseline.Context.Candidate?.Root) return false;
            diskGlobal = __instance;
            return true;
        });
    }

    private static void EnterDiskFiler(Filer._Save_d__45 __instance)
    {
        if (__instance.__1__state != 0 || __instance.filename != ProfileFixture.Global) return;
        Watch("filer-coroutine", () =>
        {
            if (diskGlobal == null || diskForward != null || CurrentWorld() != baseline ||
                __instance.data == null || trace == null) return false;
            diskForward = __instance;
            return true;
        });
    }

    private static void ExitDiskGlobal(GlobalSaveData._Save_d__92 __instance, bool __result)
    {
        if (__result) return;
        Watch("global-coroutine-end", () =>
        {
            if (diskGlobal?.Pointer != __instance.Pointer || diskForward == null || trace?.DiskReady != true ||
                __instance.__4__this?.Pointer != baseline.Context.Candidate?.Root || CurrentWorld() != baseline) return false;
            diskComplete = true;
            return true;
        });
    }

    private static void InstallSaveTrace()
    {
        ownerThread = Environment.CurrentManagedThreadId;
        var save = AccessTools.DeclaredMethod(typeof(GlobalSaveData), nameof(GlobalSaveData.SaveAsync), [typeof(Callback)]);
        var forward = AccessTools.DeclaredMethod(typeof(Filer), nameof(Filer.SaveAsync),
            [typeof(string), typeof(string), typeof(string), typeof(Bytes), typeof(Callback)]);
        var serialize = AccessTools.DeclaredMethod(typeof(Closure), "_SaveAsync_b__1", Type.EmptyTypes);
        var send = AccessTools.DeclaredMethod(typeof(Closure), "_SaveAsync_b__2", [typeof(Il2CppSystem.Threading.Tasks.Task)]);
        if (save?.MetadataToken != 0x06007FFD || forward?.MetadataToken != 0x06007FA2 ||
            serialize?.MetadataToken != 0x06010627 || send?.MetadataToken != 0x06010628 ||
            !forward.IsStatic || save.IsStatic || serialize.IsStatic || send.IsStatic) throw new NotSupportedException();
        void Patch(System.Reflection.MethodBase target, string? before, string? after)
        {
            var pre = before == null ? null : new HarmonyMethod(typeof(ProfileDrill), before);
            var post = after == null ? null : new HarmonyMethod(typeof(ProfileDrill), after);
            Hooks.Patch(target, pre, post);
            var info = Harmony.GetPatchInfo(target);
            if (info?.Prefixes.Count != (pre == null ? 0 : 1) || info.Postfixes.Count != (post == null ? 0 : 1) ||
                pre != null && (info.Prefixes[0].owner != Hooks.Id || info.Prefixes[0].PatchMethod != pre.method) ||
                post != null && (info.Postfixes[0].owner != Hooks.Id || info.Postfixes[0].PatchMethod != post.method) ||
                info.Finalizers.Count + info.Transpilers.Count + info.ILManipulators.Count != 0)
                throw new InvalidOperationException();
        }
        Patch(save, nameof(EnterGlobal), null);
        Patch(serialize, nameof(CaptureClosure), null);
        Patch(send, nameof(CheckContinuation), nameof(EndContinuation));
        Patch(forward, nameof(EnterFiler), nameof(LeaveFiler));
        var disk = AccessTools.DeclaredMethod(typeof(GlobalSaveData._Save_d__92), "MoveNext");
        var filer = AccessTools.DeclaredMethod(typeof(Filer._Save_d__45), "MoveNext");
        if (disk?.MetadataToken != 0x0601064B || filer?.MetadataToken != 0x0601059E ||
            disk.ReturnType != typeof(bool) || filer.ReturnType != typeof(bool)) throw new NotSupportedException();
        Patch(disk, nameof(EnterDiskGlobal), nameof(ExitDiskGlobal));
        Patch(filer, nameof(EnterDiskFiler), null);
        Note("natural observer installed=true private=true");
    }

    private static PrivateSaveTrace.World CurrentWorld()
    {
        if (ownerThread != Environment.CurrentManagedThreadId || (!fixture.Restore
#if PRIVATE_BLOCK_DRILL
            && activeStart == null
#endif
            ) || failed || !paired || !ioPassed ||
            writer == null || writer.folder != fixture.Scratch || Filer.agent?.Pointer != original) throw new InvalidDataException();
        var rev = CampaignProbePatches.SelectionRevision;
        var context = CampaignProbePatches.ReadPrivateContext();
        if (rev != CampaignProbePatches.SelectionRevision || context.Candidate == null) throw new InvalidDataException();
        return new(rev, original, writer.Pointer, context);
    }

    internal static void ArmSaveTrace()
    {
        lock (traceLock)
        {
            if (armed || writes != 0) throw new InvalidOperationException();
            baseline = CurrentWorld();
            armed = true;
        }
    }

#if PRIVATE_BLOCK_DRILL
    // A successful selection and the native boat signal are both required. A late
    // dispatch from the source can never complete a destination checkpoint.
    private static bool crossing;
    private static void PauseTravelSaves()
    {
        lock (traceLock)
        {
            if (crossing) return;
            if (!armed || ended || trace != null || issued != null || writes != completedWrites)
                throw new InvalidOperationException();
            crossing = true;
            armed = false;
        }
    }

    private static void ResumeTravelSaves(int land)
    {
        lock (traceLock)
        {
            var next = CurrentWorld();
            if (!crossing || armed || ended || trace != null || issued != null ||
                writes < completedWrites || !PrivateSaveTrace.CanArrive(baseline, next, land))
                throw new InvalidDataException();
            baseline = next;
            completedWrites = writes;
            crossing = false;
            armed = true;
        }
    }
#endif

    // No observation failure can change the private route or signal successful persistence.
    private static void Watch(string point, Func<bool> action)
    {
        lock (traceLock)
        {
            if (!armed || ended) return;
            try
            {
                if (action()) return;
            }
            catch (Exception) { }
            ended = true;
            Note($"natural rejected point={point} reason={trace?.Failure ?? "identity"} writeAllowed=false");
        }
    }

    internal static void ObserveIsland(SaveObservation.IslandCall call) => Watch("island", () =>
        trace == null && CurrentWorld() == baseline &&
        (trace = new()).Begin(baseline, call, Environment.TickCount64));

    private static void EnterGlobal(GlobalSaveData __instance, Callback __0) => Watch("entry", () =>
    {
        initialCallback = __0;
        return trace != null && trace.Enter(CurrentWorld(), __instance.Pointer, __0.Pointer);
    });

    private static int continuationThread;
    private static void CaptureClosure(Closure __instance) => Watch("serialize", () =>
    {
        if (initialCallback == null || allocated != null || __instance.__4__this?.Pointer != baseline.Context.Candidate?.Root ||
            __instance.callback?.Pointer != initialCallback.Pointer) return false;
        allocated = __instance;
        return allocated != null;
    });

    private static void CheckContinuation(Closure __instance, Il2CppSystem.Threading.Tasks.Task __0) =>
        Watch("continuation", () =>
        {
            if (allocated?.Pointer != __instance.Pointer || continuationThread != 0 ||
                __0 == null || !__0.IsCompleted || __0.IsCanceled || __0.IsFaulted) return false;
            continuationThread = Environment.CurrentManagedThreadId;
            return true;
        });

    private static void EndContinuation(Closure __instance) => Watch("continuation-end", () =>
    {
        if (continuationThread != Environment.CurrentManagedThreadId ||
            allocated?.Pointer != __instance.Pointer || issued == null) return false;
        continuationThread = -1;
        return true;
    });

    internal static void ObserveReturn(GlobalSaveData receiver) => Watch("return", () =>
        trace != null && initialCallback != null && trace.Return(CurrentWorld(), receiver.Pointer));

    private static void EnterFiler(string __0, Bytes __3, Callback __4) => Watch("filer", () =>
    {
        if (__0 != ProfileFixture.Global || trace == null || allocated == null ||
            continuationThread != Environment.CurrentManagedThreadId) return false;
        var root = allocated.__4__this;
        return trace.Forwarded(new(root.Pointer, allocated.callback.Pointer, allocated.Pointer,
            allocated.callbackWrapper.Pointer, __4.m_target.Pointer, __4.Pointer, __3.Pointer, root._saveData.Pointer),
            Environment.CurrentManagedThreadId);
    });

    private static void ObserveDispatch(nint sender, nint output, Bytes bytes, SaveTask task) => Watch("dispatch", () =>
    {
        if (trace == null || issued != null || writes != completedWrites + 1 || bytes.Length is <= 0 or > 16 << 20 ||
            !trace.Dispatch(Environment.CurrentManagedThreadId, sender, output,
            bytes.Pointer, task.Pointer)) return false;
        issued = task;
        byte[] copy = bytes;
        dispatched = copy.ToArray();
        return true;
    });

    private static void LeaveFiler() => Watch("filer-return", () =>
        trace != null && trace.Leave(Environment.CurrentManagedThreadId));

    internal static void ObserveWrapper(nint instance, uint result) =>
        Watch("wrapper", () => trace != null && trace.Wrapper(instance, result));

    private static void CheckSaveTrace() => Watch("check", () =>
    {
        if (trace == null) return true;
        if (!trace.Check(CurrentWorld(), Environment.TickCount64)) return false;
        bool disk = trace.DiskReady;
        if (disk && !diskComplete) return true;
        if (!disk && (!trace.Ready || continuationThread != -1)) return true;
        if (dispatched == null || writes != completedWrites + 1 || dispatched.Length is <= 0 or > 16 << 20 ||
            (disk ? issued != null || continuationThread != 0 :
                issued == null || !issued.IsCompleted || issued.IsCanceled || issued.IsFaulted)) return false;
        ProfileFixture.CheckFolder(fixture.Scratch);
        var output = new FileInfo(Path.Combine(fixture.Scratch, ProfileFixture.Global));
        if (output.LinkTarget != null || output.Length != dispatched.Length || File.Exists(output.FullName + "-temp"))
            return false;
        byte[] bytes = dispatched;
        bool same = File.ReadAllBytes(output.FullName).AsSpan().SequenceEqual(bytes);
        if (disk ? !trace.FinishDisk(CurrentWorld(), Environment.TickCount64, same) :
            !trace.Finish(CurrentWorld(), Environment.TickCount64, issued!.Pointer, true, (uint)issued.Result, same))
            return false;
#if PRIVATE_BLOCK_DRILL
        // The selection and boat signals can span an autosave. Validate its I/O,
        // but keep the last stable receipt until both signals resolve.
        bool deferred = activeStart?.Travel is { Pending: true } or { Current.ReadyToSettle: true } ||
#if RA_SITE_DRILL
            activeStart?.RaMovePending == true ||
#endif
            activeStart?.ThorClaimPending == true;
        if (!deferred) activeStart?.Capture(bytes, completedWrites + 1);
#endif
        ended = true;
        completedWrites++;
        diskComplete = false;
        diskGlobal = null;
        diskForward = null;
        initialCallback = null;
        allocated = null;
        issued = null;
        dispatched = null;
        continuationThread = 0;
        trace = null;
#if PRIVATE_BLOCK_DRILL
        if (activeStart != null && CurrentWorld() == baseline && writes == completedWrites)
            ended = false;
        if (deferred)
        {
            Note("checkpoint deferred pending travel, ending, cargo or equipment");
            return true;
        }
#endif
        if (completedWrites == 1 && disk)
            Note("natural PASS scope=private coroutine=true readback=true writeAllowed=false");
        else if (completedWrites == 1)
            Note("natural PASS scope=private asynchronous=true closure=true task=true readback=true writeAllowed=false");
        else Note($"natural subsequent PASS sequence={completedWrites} readback=true writeAllowed=false");
        return true;
    });
}
