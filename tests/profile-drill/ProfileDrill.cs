using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using KingdomThreeIslands.Patches;
using Agent = Filer.DotNetAgent;
using Bytes = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>;
using DeleteState = Filer.DotNetAgent.ObjectCompilerGeneratedNPrivateSealedIEnumeratorIDisposableInYiRe1SareDoStfiObUnique;
using StreamState = Filer.DotNetAgent.ObjectCompilerGeneratedNPrivateSealedIEnumeratorIDisposableInYiRe1SareDoStfiMeUnique;
using DiskState = Filer.DotNetAgent._SaveFileToDisk_d__10;
using SaveTask = Il2CppSystem.Threading.Tasks.Task<Coatsink.Common.SaveLoadResult>;

namespace KingdomThreeIslands.Core;

// Process-lifetime test build only. The receiver of each coroutine is a private agent;
// neither the global agent nor its folder is replaced, even temporarily. Never unpatch during shutdown.
internal static partial class ProfileDrill
{
    private static readonly Harmony Hooks = new(PluginInfo.PLUGIN_GUID + ".profile-drill");
    private static ManualLogSource log = null!;
    private static ProfileFixture fixture = null!;
    private static Agent? reader, writer, probe;
    private static IntPtr original;
    private static string? originalFolder;
    private static int reads, writes;
    private static bool paired;
    private static bool surveyed;
    private static ProfileMenu? menu;
    private static volatile bool failed;
    private static readonly HashSet<string> emptyInit = new();
    private static void Note(string message) => CampaignProbePatches.TryLog(log, LogLevel.Info, "Profile drill " + message);

#if PRIVATE_BLOCK_DRILL
    // 选择页的跨岛演练和恢复后的独立地形场景不能同时运行。
    internal static bool ReadyForBlocks => paired && ioPassed && !failed && !fixture.Restore && activeStart == null &&
        reads == 1 && writes == 0 && fixture.Matches(GlobalSaveData._loaded);
    internal static bool ReadyForCreation => paired && ioPassed && surveyed && !failed && fixture.Restore &&
        pendingSurvey == null && writes == 0 && Filer.agent?.Pointer == original &&
        reader?.folder == fixture.Folder && writer?.folder == fixture.Scratch && Filer.agent.Cast<Agent>().folder == originalFolder;
    private static IslandSceneDrill? sandbox;
    private static IslandSceneDrill.SurveyCase? pendingSurvey;

    internal static void QueueSurvey(IslandSceneDrill.SurveyCase test)
    {
        if (!surveyed || pendingSurvey != null || sandbox != null || menu == null || !fixture.Restore || writes != 0)
            throw new InvalidOperationException();
        pendingSurvey = test;
        sandbox = new(log);
    }

    private static LevelWindow.Sample? restoredTerrain, pausedTerrain;
    private static Adapters.ActiveIslandSurvey.Survey? pausedObstacles;
    internal static bool SurveyPaused(Level level)
    {
        if (restoredTerrain is not { } initial || writes != 0 || !fixture.Restore ||
            !Adapters.LevelTerrainReader.TrySampleSurvey(level, out var sample, out _) ||
            initial with { Registered = sample.Registered, Ids = sample.Ids, Objects = sample.Objects } != sample ||
            !Adapters.LevelTerrainReader.TryReadSurvey(level, sample, out var local)) throw new InvalidDataException();
        if (sandbox != null) return pendingSurvey == null;
        var current = Adapters.ActiveIslandSurvey.Read(level, sample, local);
        if (pausedTerrain != sample || pausedObstacles?.SameAs(current) != true)
        {
            pausedTerrain = sample;
            pausedObstacles = current;
            return false;
        }
        Note("survey-paused stable=true");
        ProfileIslandPlan.Check(level, sample, local, Note);
        if (pendingSurvey == null) throw new InvalidDataException();
        return false;
    }
#endif

    internal static void Survey(Level level, LevelWindow.Sample sample, Campaigns.PlacementPlanner.Span local)
    {
        if (surveyed || !paired || !ioPassed || failed || !fixture.Restore ||
            ProgramDirector.state != ProgramDirector.State.RunningGame || !fixture.Matches(GlobalSaveData._loaded)) return;
        surveyed = true;
#if PRIVATE_BLOCK_DRILL
        if (activeStart != null)
        {
            activeStart.Loaded(level);
            return;
        }
        restoredTerrain = sample;
#else
        ProfileIslandPlan.Check(level, sample, local, Note);
#endif
    }

    internal static void Install(ManualLogSource source)
    {
        log = source;
        if (typeof(Agent).Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858") ||
            original != IntPtr.Zero || fixture != null) throw new NotSupportedException();
        fixture = new ProfileFixture();
#if PRIVATE_BLOCK_DRILL
        activeStart = ActiveStart.Open(fixture);
#endif
        // Do not detour the coroutine factories: Routine.Return<T> is a native value type.
        // Bind each reference-type iterator before its first MoveNext, including cached delegates.
        var targets = new (Type Type, string Prefix, int Token)[] {
            (typeof(StreamState), nameof(StreamSave), 0x06012A6B),
            (typeof(DeleteState), nameof(Delete), 0x06012A35),
            (typeof(Agent), nameof(AsyncSave), 0x06010588),
            (typeof(DiskState), nameof(Save), 0x06012A81),
            (typeof(ExistsState), nameof(Has), 0x06012A47),
            (typeof(LoadState), nameof(Read), 0x06012A59)
        };
        foreach (var (type, prefix, token) in targets)
        {
            var name = type == typeof(Agent) ? nameof(Agent.SaveFileToDiskAsync) : "MoveNext";
            var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (method == null || method.MetadataToken != token || type != typeof(Agent) &&
                (method.ReturnType != typeof(bool) || method.GetParameters().Length != 0)) throw new MissingMethodException();
            var callback = new HarmonyMethod(typeof(ProfileDrill), prefix);
            var after = type == typeof(DiskState) ? new HarmonyMethod(typeof(ProfileDrill), nameof(DiskReturned)) : null;
            Hooks.Patch(method, prefix: callback, postfix: after);
            var info = Harmony.GetPatchInfo(method);
            if (info?.Prefixes.Count != 1 || info.Prefixes[0].owner != Hooks.Id || info.Prefixes[0].PatchMethod != callback.method ||
                info.Postfixes.Count != (after == null ? 0 : 1) ||
                after != null && (info.Postfixes[0].owner != Hooks.Id || info.Postfixes[0].PatchMethod != after.method) ||
                info.Finalizers.Count != 0 || info.Transpilers.Count != 0 || info.ILManipulators.Count != 0)
                throw new InvalidOperationException();
        }
        Note($"installed routes=6 restore={fixture.Restore} private=true");
#if PRIVATE_BLOCK_DRILL
        if (activeStart != null)
        {
            ActiveStart.InstallGeneration();
            InstallTravelHooks();
            Adapters.FiveIslandWaves.Install(Hooks);
            Adapters.FiveIslandPlayer.Install(Hooks);
        }
#endif
        Note($"panel observer installed={Adapters.FirstSlotPanelReader.TryInstall()}");
        if (fixture.Restore
#if PRIVATE_BLOCK_DRILL
            || activeStart != null
#endif
            ) InstallSaveTrace();
    }

    // Haglet primes each iterator on first use, including load after Filer initialization.
    // A sentinel is not an I/O request. Never forward it, even on a repeated/invalid call.
    private static bool SkipEmpty(string kind, string? name, int state, bool noPayload = true)
    {
        if (reads == 0 && !paired)
            Note($"startup call={kind} empty={string.IsNullOrEmpty(name)} global={name == ProfileFixture.Global} state={state} noPayload={noPayload} phase={ProgramDirector.state}");
        if (!string.IsNullOrEmpty(name)) return false;
        lock (Hooks)
        {
            if (!noPayload || state != int.MaxValue || !emptyInit.Add(kind))
                throw new InvalidOperationException();
            Note($"suppressed empty init={kind} native=false");
            return true;
        }
    }

    private static Agent Route(Agent instance, string filename, bool write, string kind, int state = 0)
    {
        lock (Hooks)
        {
            var id = instance.Pointer;
            // The game probes all island files at startup, also for unselected slots. Our
            // input directory contains only a global; never resolve a miss against live data.
            if (failed || id == IntPtr.Zero || string.IsNullOrEmpty(filename) || filename.Length > 96 ||
                filename.Any(c => c is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_')) ||
                (write && filename != ProfileFixture.Global && filename != Canary &&
                !(
#if PRIVATE_BLOCK_DRILL
                    activeStart != null ? activeStart.AcceptsIslandFile(filename) :
#endif
                    fixture.Restore && filename == fixture.FirstIsland)))
                throw new InvalidDataException();
            if (reader == null)
            {
                if (Filer.agent?.Pointer != id || MenuProbeSnapshot.ReadBackend() != StorageBackend.DotNetAgent)
                    throw new InvalidOperationException();
                original = id;
                originalFolder = instance.folder;
                reader = new Agent { folder = fixture.Folder };
                writer = new Agent { folder = fixture.Scratch };
            }
            if (writer == null || original == reader.Pointer || original == writer.Pointer || reader.Pointer == writer.Pointer ||
                reader.folder != fixture.Folder || writer.folder != fixture.Scratch) throw new InvalidOperationException();
            var target = write ? writer : reader;
            ProfileFixture.CheckFolder(target.folder);
            if (id == target.Pointer) return target;
            if (state != 0 || Filer.agent?.Pointer != original)
                throw new InvalidOperationException();
            if (id == probe?.Pointer)
            {
                if (filename != Canary || instance.folder != probeFolder) throw new InvalidOperationException();
                if (!seen.Add(kind)) throw new InvalidOperationException();
                return target;
            }
            if (id != original || instance.folder != originalFolder || filename == Canary) throw new InvalidOperationException();
            var global = filename == ProfileFixture.Global;
            if (write) Interlocked.Increment(ref writes);
            else if (global && kind == "load") Interlocked.Increment(ref reads);
            if ((global || write) && writes + reads <= 24) Note($"route={kind} global={global} output={write}");
            return target;
        }
    }

    // A failed diversion must not fall through to the original receiver.
    private static bool Fault(string kind, Exception? error = null)
    {
        if (failed) return false;
        failed = true;
        Note($"failed route={kind} error={error?.GetType().Name ?? "unknown"}");
        return false;
    }

    private static bool Read(LoadState __instance)
    {
        try
        {
            if (SkipEmpty("load", __instance.filename, __instance.__1__state)) return false;
            __instance.__4__this = Route(__instance.__4__this, __instance.filename, false, "load", __instance.__1__state);
            return __instance.__4__this.Pointer == reader!.Pointer || Fault("load");
        }
        catch (Exception error) { return Fault("load", error); }
    }

    private static bool Has(ExistsState __instance)
    {
        try
        {
            if (SkipEmpty("exists", __instance.filename, __instance.__1__state)) return false;
            __instance.__4__this = Route(__instance.__4__this, __instance.filename, false, "exists", __instance.__1__state);
            return __instance.__4__this.Pointer == reader!.Pointer || Fault("exists");
        }
        catch (Exception error) { return Fault("exists", error); }
    }

    private static bool Delete(DeleteState __instance)
    {
        try
        {
            if (SkipEmpty("delete", __instance.filename, __instance.__1__state)) return false;
            __instance.__4__this = Route(__instance.__4__this, __instance.filename, true, "delete", __instance.__1__state);
            return __instance.__4__this.Pointer == writer!.Pointer || Fault("delete");
        }
        catch (Exception error) { return Fault("delete", error); }
    }

    private static bool StreamSave(StreamState __instance)
    {
        try
        {
            if (SkipEmpty("stream", __instance.filename, __instance.__1__state, __instance.stream == null)) return false;
            __instance.__4__this = Route(__instance.__4__this, __instance.filename, true, "stream", __instance.__1__state);
            return __instance.__4__this.Pointer == writer!.Pointer || Fault("stream");
        }
        catch (Exception error) { return Fault("stream", error); }
    }

    private static bool Save(DiskState __instance)
    {
        try
        {
            if (SkipEmpty("disk", __instance.filename, __instance.__1__state, __instance.data == null)) return false;
            var sender = __instance.__4__this.Pointer;
            __instance.__4__this = Route(__instance.__4__this, __instance.filename, true, "disk", __instance.__1__state);
            if (sender == original && __instance.filename == ProfileFixture.Global)
                Watch("disk-start", () =>
                {
                    var data = __instance.data;
                    if (trace == null || writes != completedWrites + 1 || dispatched != null || issued != null ||
                        data == null || data.Length is <= 0 or > 16 << 20 ||
                        !trace.DiskStart(CurrentWorld(), sender, __instance.__4__this.Pointer, __instance.Pointer,
                            data.Pointer, diskForward?.data?.Pointer ?? IntPtr.Zero)) return false;
                    byte[] snapshot = data;
                    dispatched = snapshot.ToArray();
                    return true;
                });
            return __instance.__4__this.Pointer == writer!.Pointer || Fault("disk");
        }
        catch (Exception error) { return Fault("disk", error); }
    }

    private static void DiskReturned(DiskState __instance, bool __result)
    {
        if (__result || failed || !armed) return;
        Watch("disk-return", () =>
        {
            if (__instance.filename != ProfileFixture.Global) return true;
            var result = new Il2CppSystem.Object(ReadValue<Coatsink.Common.SaveLoadResult>(__instance.@return))
                .Unbox<Coatsink.Common.SaveLoadResult>();
            return trace != null && trace.DiskReturn(CurrentWorld(), __instance.__4__this.Pointer,
                __instance.Pointer, __instance.data.Pointer, (uint)result);
        });
    }

    private static bool AsyncSave(Agent __instance, string __0, string __1, string __2, Bytes __3, ref SaveTask __result)
    {
        try
        {
            var target = Route(__instance, __0, true, "async");
            if (__instance.Pointer == target.Pointer) return true;
            __result = target.SaveFileToDiskAsync(__0, __1, __2, __3);
            if (__0 == ProfileFixture.Global)
                ObserveDispatch(__instance.Pointer, target.Pointer, __3, __result);
        }
        catch (Exception error) { return Fault("async", error); }
        return false;
    }

    internal static void Tick()
    {
        if (failed || Volatile.Read(ref reads) == 0) return;
        try
        {
            if (Filer.agent?.Pointer != original || reader?.folder != fixture.Folder || writer?.folder != fixture.Scratch ||
                Filer.agent.Cast<Agent>().folder != originalFolder) throw new InvalidOperationException();
            if (paired)
            {
                if (!ioPassed) ProbeRoutes();
#if PRIVATE_BLOCK_DRILL
                else if (activeStart != null)
                {
                    activeStart.Tick();
                    CheckSaveTrace();
                }
#endif
                else if (fixture.Restore)
                {
#if PRIVATE_BLOCK_DRILL
                    if (!surveyed) return;
                    if (pendingSurvey != null)
                    {
                        stage = "survey-scene";
                        if (!sandbox!.TickSurvey(pendingSurvey, Note)) return;
                        pendingSurvey = null;
                    }
#endif
                    stage = "menu";
                    (menu ??= new ProfileMenu(fixture, Note)).Tick();
                    CheckSaveTrace();
                }
                return;
            }
            var global = GlobalSaveData._loaded;
            if (global == null || global.campaigns?.Count != 10 || !fixture.Matches(global)) return;
            if (!File.ReadAllBytes(Path.Combine(fixture.Folder, ProfileFixture.Global)).AsSpan().SequenceEqual(fixture.Packed))
                throw new InvalidDataException();
            paired = true;
            Note("paired rows=10 distinct=10 activeFirst=true inputStable=true agentStable=true");
        }
        catch (Exception error) { failed = true; Note($"failed check={error.GetType().Name} stage={stage}"); }
    }
}
