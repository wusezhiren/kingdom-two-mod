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
    private static ProfileMenu? menu;
    private static volatile bool failed;
    private static readonly HashSet<string> emptyInit = new();
    private static void Note(string message) => CampaignProbePatches.TryLog(log, LogLevel.Info, "Profile drill " + message);

    internal static void Install(ManualLogSource source)
    {
        log = source;
        if (typeof(Agent).Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858") ||
            original != IntPtr.Zero || fixture != null) throw new NotSupportedException();
        fixture = new ProfileFixture();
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
            Hooks.Patch(method, prefix: callback);
            var info = Harmony.GetPatchInfo(method);
            if (info?.Prefixes.Count != 1 || info.Prefixes[0].owner != Hooks.Id || info.Prefixes[0].PatchMethod != callback.method ||
                info.Postfixes.Count != 0 || info.Finalizers.Count != 0 || info.Transpilers.Count != 0 || info.ILManipulators.Count != 0)
                throw new InvalidOperationException();
        }
        Note($"installed routes=6 restore={fixture.Restore} private=true");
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
                !(fixture.Restore && filename == fixture.FirstIsland)))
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
            __instance.__4__this = Route(__instance.__4__this, __instance.filename, true, "disk", __instance.__1__state);
            return __instance.__4__this.Pointer == writer!.Pointer || Fault("disk");
        }
        catch (Exception error) { return Fault("disk", error); }
    }

    private static bool AsyncSave(Agent __instance, string __0, string __1, string __2, Bytes __3, ref SaveTask __result)
    {
        try
        {
            var target = Route(__instance, __0, true, "async");
            if (__instance.Pointer == target.Pointer) return true;
            __result = target.SaveFileToDiskAsync(__0, __1, __2, __3);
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
                else if (fixture.Restore)
                {
                    stage = "menu";
                    (menu ??= new ProfileMenu(fixture, Note)).Tick();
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
