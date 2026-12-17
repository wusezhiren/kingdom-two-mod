global using ExistsState = Filer.DotNetAgent.ObjectCompilerGeneratedNPrivateSealedIEnumeratorIDisposableInYiRe1BoreDoStfiObUnique;
global using LoadState = Filer.DotNetAgent.ObjectCompilerGeneratedNPrivateSealedIEnumeratorIDisposableInYiRe1LoreDoStfiObUnique;
using Agent = Filer.DotNetAgent;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Stream = Il2CppSystem.IO.MemoryStream;
using Result = Coatsink.Common.Routine.Return<Coatsink.Common.SaveLoadResult>;
using SaveTask = Il2CppSystem.Threading.Tasks.Task<Coatsink.Common.SaveLoadResult>;
using Routine = Il2CppSystem.Collections.Generic.IEnumerator<Coatsink.Common.Routine.Yield>;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    // Even a missing hook must have no way to dispatch this test into the game folder.
    private const string Canary = "kti-route-check";
    private static readonly HashSet<string> seen = new();
    private static readonly byte[] payload = Enumerable.Range(0, 8301).Select(i => (byte)(i * 31)).ToArray();
    private static string stage = "pair", probeFolder = "";
    private static SaveTask? pending;
    private static bool ioPassed;

    // The generated Return<T>.value getter calls PointerToValueGeneric(true,false), which
    // boxes a value type twice in this interop version. Read the field as one boxed object.
    private static IntPtr ReadValue<T>(Il2CppObjectBase result)
    {
        var klass = IL2CPP.il2cpp_object_get_class(result.Pointer);
        var field = IL2CPP.il2cpp_class_get_field_from_name(klass, "value");
        var expected = Il2CppClassPointerStore<T>.NativeClassPtr;
        if (field == IntPtr.Zero || expected == IntPtr.Zero ||
            IL2CPP.il2cpp_class_from_type(IL2CPP.il2cpp_field_get_type(field)) != expected)
            throw new InvalidDataException();
        var boxed = IL2CPP.il2cpp_field_get_value_object(field, result.Pointer);
        GC.KeepAlive(result);
        if (boxed == IntPtr.Zero || IL2CPP.il2cpp_object_get_class(boxed) != expected) throw new InvalidDataException();
        return boxed;
    }

    private static void ProbeRoutes()
    {
        string input = Path.Combine(fixture.Folder, Canary), output = Path.Combine(fixture.Scratch, Canary);
        void Check(bool ok, string reason)
        {
            if (ok && !failed) return;
            stage = reason;
            throw new InvalidDataException();
        }
        void Run(string kind, Routine routine)
        {
            stage = kind;
            var iterator = routine.Cast<Il2CppSystem.Collections.IEnumerator>();
            for (int i = 0; iterator.MoveNext(); i++) Check(i < 32, kind + ".budget");
            Check(seen.Contains(kind) && !Directory.EnumerateFileSystemEntries(probeFolder).Any(), kind + ".route");
        }

        if (pending == null)
        {
            stage = "private-agent";
            probeFolder = Path.Combine(Path.GetDirectoryName(fixture.Scratch)!, "empty");
            Check(!Directory.Exists(probeFolder) && !File.Exists(output), "scratch.collision");
            Directory.CreateDirectory(probeFolder);
            ProfileFixture.CheckFolder(probeFolder);
            probe = new Agent { folder = probeFolder };
            Check(probe.Pointer != original && probe.Pointer != writer!.Pointer && probe.Pointer != reader!.Pointer, "private.pointer");
            using (var file = new FileStream(input, FileMode.CreateNew, FileAccess.Write, FileShare.None)) file.Write(payload);
            var exists = probe.Filer_IAgent_TryGetExists(Canary, new(false)).Cast<ExistsState>();
            Run("exists", exists.Cast<Routine>());
            Check(new Il2CppSystem.Object(ReadValue<bool>(exists.@return)).Unbox<bool>(), "exists.result");
            var load = probe.Filer_IAgent_TryLoad(Canary, new(new Coatsink.Common.LoadResult())).Cast<LoadState>();
            Run("load", load.Cast<Routine>());
            stage = "load.result";
            var loaded = new Coatsink.Common.LoadResult(ReadValue<Coatsink.Common.LoadResult>(load.@return));
            var source = loaded.stream;
            try
            {
                Check((uint)loaded.result == 0x50 && source != null && source.Length == payload.Length, "load.result");
                var read = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte>(payload.Length);
                source!.Position = 0;
                for (int offset = 0; offset < payload.Length;)
                {
                    int n = source.Read(read, offset, payload.Length - offset);
                    Check(n > 0, "load.short");
                    offset += n;
                }
                Check(read.SequenceEqual(payload), "load.readback");
            }
            finally { source?.Close(); }
            var stream = new Stream();
            try
            {
                stream.Write(payload, 0, payload.Length);
                stream.Position = 0;
                Run("stream", probe.Filer_IAgent_TrySave(Canary, "", "", stream, new Result()));
            }
            finally { stream.Close(); }
            Check(File.ReadAllBytes(output).AsSpan().SequenceEqual(payload), "stream.readback");
            Run("disk", probe.SaveFileToDisk(Canary, "", "", new byte[] { 2, 1 }, new Result()));
            Check(File.ReadAllBytes(output).AsSpan().SequenceEqual(new byte[] { 2, 1 }), "disk.readback");
            Run("delete", probe.Filer_IAgent_TryDelete(Canary, new Result()));
            Check(!File.Exists(output), "delete.readback");
            stage = "async";
            pending = probe.SaveFileToDiskAsync(Canary, "", "", payload);
            Check(pending != null && seen.Count == 6 && seen.Contains("async"), "async.dispatch");
            return;
        }
        if (!pending.IsCompleted) return;
        Check(!pending.IsCanceled && !pending.IsFaulted && (uint)pending.Result == 0x48 &&
            File.ReadAllBytes(output).AsSpan().SequenceEqual(payload) && !File.Exists(output + "-temp") &&
            !Directory.EnumerateFileSystemEntries(probeFolder).Any() && File.ReadAllBytes(input).AsSpan().SequenceEqual(payload), "async.readback");
        stage = "cleanup";
        File.Delete(input);
        File.Delete(output);
        Check(File.ReadAllBytes(Path.Combine(fixture.Folder, ProfileFixture.Global)).AsSpan().SequenceEqual(fixture.Packed), "input.stable");
        probe = null;
        ioPassed = true;
        stage = "verified";
        Note("IO PASS routes=6 inputStable=true outputVerified=true bypass=0");
    }
}
