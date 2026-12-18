using System.IO.Compression;
using System.Security.Cryptography;
using KingdomThreeIslands.Core;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;
using Trace = KingdomThreeIslands.Core.PrivateSaveTrace;

namespace KingdomThreeIslands.Models;

// One detached operation. The caller must independently authenticate an active five-island session.
// A dismissed menu, a vanilla world or a callback alone cannot supply the session.
internal sealed class FirstSlotAsyncCandidate(Func<FirstSlotAsyncCandidate.Active?> read)
{
    internal sealed record Active(Identity Campaign, FirstSlotWritePolicy.VerifiedUiSlotMapping Mapping,
        FirstSlotWritePolicy.Binding Request, bool OrdinaryLocal, nint ActiveCampaign,
        Trace.World World, string FirstDigest, string PreviousProgress, string CurrentProgress);

    private readonly Trace trace = new();
    private readonly int owner = Environment.CurrentManagedThreadId;
    private Active? active;
    private byte[]? source, dispatched;
    private int busy, invalid;
    private const int PackedLimit = 16 << 20;

    internal void Invalidate() => Interlocked.Exchange(ref invalid, 1);

    private bool Observe(Func<bool> action)
    {
        if (Volatile.Read(ref invalid) != 0 || Interlocked.CompareExchange(ref busy, 1, 0) != 0)
        {
            Invalidate();
            return false;
        }
        try
        {
            if (!action()) Invalidate();
            return Volatile.Read(ref invalid) == 0;
        }
        catch (Exception) { Invalidate(); return false; }
        finally { Volatile.Write(ref busy, 0); }
    }

    private bool Same() => Environment.CurrentManagedThreadId == owner && active != null && read() == active;

    internal bool Begin(Active selected, SaveObservation.IslandCall island, byte[] before, long now) => Observe(() =>
    {
        if (active != null || before.Length is 0 or > Splice.MaxBytes ||
            !FiveIslandResumeIdentity.Valid(selected.Campaign) || selected.Campaign.NativeSlot != 0 ||
            selected.Mapping is not { UiSlot: 1, NativeSlot: 0, Evidence: {
                Purpose: FirstSlotWritePolicy.EvidencePurpose.SlotMapping,
                Binding: { Selection: not null, Read: not null } binding } evidence } ||
            string.IsNullOrWhiteSpace(evidence.SourceId) || evidence.ContextId != selected.Campaign.EnvironmentId ||
            binding != selected.Request || binding.OperationId == Guid.Empty || binding.OperationId == selected.Campaign.OperationId ||
            !selected.OrdinaryLocal || selected.World.Context.Candidate is not
                { Receiver: 0, ReceiverChallenge: 0, First: not 0 } target || selected.ActiveCampaign != target.First ||
            island.Land is < 0 or >= FiveIslandVoyage.Count ||
            selected.FirstDigest.Length != 64 || selected.PreviousProgress.Length != 64 ||
            selected.CurrentProgress.Length != 64) return false;
        var later = target.Later;
        nint[] refs = [target.Root, target.List, target.Items, target.First, later.S1, later.S2, later.S3, later.S4,
            later.S5, later.S6, later.S7, later.S8, later.S9, selected.World.Agent, selected.World.Writer];
        if (refs.Contains(0) || refs.Distinct().Count() != refs.Length) return false;
        active = selected;
        source = before.ToArray();
        return Same() && Splice.TryReadEntry(source, 0, 10, out var row) &&
            Convert.ToHexString(SHA256.HashData(row)) == selected.FirstDigest &&
            FiveIslandNativeProgress.InspectEmbedded(source, selected.Campaign,
                Convert.FromHexString(selected.PreviousProgress)) == FiveIslandNativeProgress.EmbeddedState.WorldData &&
            trace.Begin(selected.World, island, now);
    });

    internal bool Enter(nint root, nint callback) =>
        Observe(() => Same() && trace.Enter(active!.World, root, callback));
    internal bool Returned(nint root) => Observe(() => Same() && trace.Return(active!.World, root));
    internal bool Check(long now) => Observe(() => Same() && trace.Check(active!.World, now));

    // Worker callbacks use only detached values. Freeze the bytes as observed at dispatch.
    internal bool Forwarded(Trace.Forward call) =>
        Observe(() => trace.Forwarded(call, Environment.CurrentManagedThreadId));
    internal bool Dispatch(nint agent, nint writer, nint data, nint task, byte[] bytes) => Observe(() =>
    {
        if (bytes.Length is < 18 or > PackedLimit ||
            !trace.Dispatch(Environment.CurrentManagedThreadId, agent, writer, data, task)) return false;
        dispatched = SHA256.HashData(bytes);
        return true;
    });
    internal bool Leave() => Observe(() => trace.Leave(Environment.CurrentManagedThreadId));
    internal bool Wrapper(nint closure, uint flags) => Observe(() => trace.Wrapper(closure, flags));

    internal byte[]? Finish(long now, nint task, TaskStatus status, uint flags, byte[] output, byte[] latest)
    {
        byte[]? candidate = null;
        bool ok = Observe(() =>
        {
            if (!Same() || source == null || dispatched == null || output.Length is < 18 or > PackedLimit ||
                latest.Length is 0 or > Splice.MaxBytes) return false;
            var copy = output.ToArray();
            if (!trace.Finish(active!.World, now, task, status == TaskStatus.RanToCompletion, flags,
                dispatched.AsSpan().SequenceEqual(SHA256.HashData(copy)))) return false;
            int length = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(copy.AsSpan(copy.Length - 4));
            if (length is <= 0 or > Splice.MaxBytes) return false;
            using var gzip = new GZipStream(new MemoryStream(copy), CompressionMode.Decompress);
            var saved = new byte[length];
            for (int cursor = 0; cursor < length;)
            {
                int chunk = gzip.Read(saved, cursor, length - cursor);
                if (chunk == 0) return false;
                cursor += chunk;
            }
            if (gzip.ReadByte() != -1 || active.World.Context.Land is not int land) return false;
            candidate = FirstSlotAutosave.Merge(active.Campaign, land, active.FirstDigest,
                active.PreviousProgress, active.CurrentProgress, source, saved, latest.ToArray());
            return candidate != null && Same();
        });
        return ok && Interlocked.Exchange(ref invalid, 1) == 0 ? candidate : null;
    }
}
