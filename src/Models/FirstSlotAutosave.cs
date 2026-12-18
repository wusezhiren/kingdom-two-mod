using System.Security.Cryptography;
using System.Text.Json;
using KingdomThreeIslands.Core;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Row = KingdomThreeIslands.Core.SlotPairing.Row;
using Splice = KingdomThreeIslands.Models.FirstSlotSpliceVerifier;
using Trace = KingdomThreeIslands.Core.FirstSlotRequestTrace;

namespace KingdomThreeIslands.Models;

// 仅拼接已解压的内存副本。每次安装复用一个实例，保留请求跟踪器的单次消费和严格时序。
// 来源、选档、备份和写入互斥须另行认证。任何失焦、选档或代际变化（含切回）均须 Invalidate。
internal sealed class FirstSlotAutosave
{
    // 摘要为大写 SHA-256 十六进制。前两项来自上次已验证的提交，第三项来自本次冻结的五岛进度。
    // Campaign.OperationId 标识开档，Request 的映射证据绑定本次独立的保存操作。
    internal sealed record Selection(Trace.Context Request, Identity Campaign,
        string FirstDigest, string PreviousProgress, string CurrentProgress);

    private sealed class Pending(Selection selection, byte[] sourceDigest)
    {
        internal readonly Selection Selection = selection;
        internal readonly byte[] SourceDigest = sourceDigest;
        internal byte[]? OutputDigest;
    }

    private const int Count = ProbeSampling.Target.Count;
    private readonly Func<Selection?> read;
    private readonly Trace trace;
    private Pending? active;
    private long events;

    internal FirstSlotAutosave(Func<Selection?> read)
    {
        this.read = read;
        trace = new(() => Volatile.Read(ref active)?.Selection is { } expected && read() == expected
            ? expected.Request : null);
    }

    internal void Begin(Selection? selected, ReadOnlySpan<byte> source)
    {
        Interlocked.Increment(ref events);
        if (selected?.Request?.Panel.Mapping?.Evidence?.Binding is not { } binding ||
            !FiveIslandResumeIdentity.Valid(selected.Campaign) || selected.Campaign.NativeSlot != 0 ||
            selected.Request.EnvironmentId != selected.Campaign.EnvironmentId ||
            selected.Request.Save.Land is not (>= 0 and < FiveIslandVoyage.Count) ||
            binding.OperationId == selected.Campaign.OperationId ||
            selected.FirstDigest is not { Length: 64 } || selected.PreviousProgress is not { Length: 64 } ||
            selected.CurrentProgress is not { Length: 64 } || source.Length is 0 or > Splice.MaxBytes ||
            Interlocked.CompareExchange(ref active, new(selected, SHA256.HashData(source)), null) != null)
        {
            Invalidate();
            return;
        }
        trace.Begin(selected.Request);
    }

    internal void SaveEntered(Trace.Call call)
    {
        Interlocked.Increment(ref events);
        trace.SaveEntered(call);
    }

    // 由同一次派发的原始载荷计算，不能回头从待拼接的读回件产生。
    internal void Dispatched(Trace.Dispatch job, ReadOnlySpan<byte> outputDigest)
    {
        Interlocked.Increment(ref events);
        if (Volatile.Read(ref active) is { } pending && outputDigest.Length == 32)
            Interlocked.CompareExchange(ref pending.OutputDigest, outputDigest.ToArray(), null);
        trace.Dispatched(job);
    }

    internal void SaveReturned(Trace.Call call)
    {
        Interlocked.Increment(ref events);
        trace.SaveReturned(call);
    }

    internal void TaskResult(nint task, FirstSlotSaveResultSource source, TaskStatus status, uint flags)
    {
        Interlocked.Increment(ref events);
        trace.TaskResult(task, source, status, flags);
    }

    internal void WrapperReturned(nint wrapper, FirstSlotSaveResultSource source, uint flags)
    {
        Interlocked.Increment(ref events);
        trace.WrapperReturned(wrapper, source, flags);
    }

    internal void Invalidate()
    {
        Interlocked.Increment(ref events);
        Interlocked.Exchange(ref active, null);
        trace.Invalidate();
    }

    // source 为 Begin 时的副本，output 为私有任务读回，latest 为本次独立重新读取的目标。
    // 成功只返回候选字节。后续仍须复核最新快照、逐槽内容及可见性，不能以此授权写入。
    internal byte[]? Finish(Trace.Call call, ReadOnlySpan<byte> source, ReadOnlySpan<byte> output,
        ReadOnlySpan<byte> latest)
    {
        // 跟踪器在 Finish 成功时即消费本次结果。拼接期间晚到或重入的事件也使候选作废。
        long revision = Interlocked.Increment(ref events);
        var pending = Volatile.Read(ref active);
        try
        {
            if (trace.Finish(call) != Trace.Observation.MatchedLocalApiReturn ||
                pending?.OutputDigest is not { } expected ||
                source.Length > Splice.MaxBytes || output.Length > Splice.MaxBytes || latest.Length > Splice.MaxBytes)
                return null;
            var before = source.ToArray();
            var saved = output.ToArray();
            var selected = pending.Selection;
            if (!pending.SourceDigest.AsSpan().SequenceEqual(SHA256.HashData(before)) ||
                !expected.AsSpan().SequenceEqual(SHA256.HashData(saved))) return null;
            var candidate = Merge(selected.Campaign, selected.Request.Save.Land!.Value, selected.FirstDigest,
                selected.PreviousProgress, selected.CurrentProgress, before, saved, latest.ToArray());
            if (candidate == null || read() != selected ||
                Interlocked.CompareExchange(ref active, null, pending) != pending ||
                Volatile.Read(ref events) != revision) return null;
            return candidate;
        }
        catch (Exception) { return null; }
        finally
        {
            if (pending != null) Interlocked.CompareExchange(ref active, null, pending);
        }
    }

    internal static byte[]? Merge(Identity identity, int land, string firstDigest, string oldProgress, string newProgress,
        byte[] before, byte[] saved, byte[] current)
    {
        var previous = Convert.FromHexString(oldProgress);
        var next = Convert.FromHexString(newProgress);
        if (!ValidDonor(before, saved, identity, land, firstDigest, previous, next) ||
            !Splice.TryReadEntry(saved, 0, Count, out var replacement)) return null;

        // ReplaceEntry 检查最新原项摘要、完整数组、重复键以及替换边界以外的逐字节一致性。
        var merged = Splice.ReplaceEntry(current, 0, Count, Convert.FromHexString(firstDigest), replacement);
        if (merged == null || Native.InspectEmbedded(merged, identity, next) != Native.EmbeddedState.WorldData) return null;
        using var candidate = JsonDocument.Parse(merged, new JsonDocumentOptions { MaxDepth = 128 });
        return Keys(candidate.RootElement.GetProperty("campaigns")).Distinct().Count() == Count ? merged : null;
    }

    // 只核对两份独占内存副本的内容。异步流程仍须独立核验本次任务、派发载荷、最新目标与选档绑定。
    internal static bool ValidDonor(byte[] before, byte[] saved, Identity identity, int land,
        string firstDigest, byte[] previous, byte[] next)
    {
        try
        {
            if (!FiveIslandResumeIdentity.Valid(identity) || identity.NativeSlot != 0 ||
                land is < 0 or >= FiveIslandVoyage.Count ||
                !Splice.TryReadEntry(before, 0, Count, out var first) ||
                Convert.ToHexString(SHA256.HashData(first)) != firstDigest ||
                Native.InspectEmbedded(before, identity, previous) != Native.EmbeddedState.WorldData ||
                Native.InspectEmbedded(saved, identity, next) != Native.EmbeddedState.WorldData) return false;

            var options = new JsonDocumentOptions { MaxDepth = 128 };
            using var source = JsonDocument.Parse(before, options);
            using var output = JsonDocument.Parse(saved, options);
            var oldRows = source.RootElement.GetProperty("campaigns");
            var savedRows = output.RootElement.GetProperty("campaigns");
            var keys = Keys(oldRows);
            return keys.Distinct().Count() == Count && keys.SequenceEqual(Keys(savedRows)) &&
                SameIslandUpdate(oldRows[0], savedRows[0], identity, land, previous, next);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or
            FormatException or ArgumentException or IndexOutOfRangeException) { return false; }
    }

    private static Row[] Keys(JsonElement rows) => rows.EnumerateArray().Select(row => new Row(
        row.GetProperty("realStartDateTime").GetInt32(), row.GetProperty("biomeIndex").GetInt32(),
        row.GetProperty("challengeId").GetInt32())).ToArray();

    // 此处两份文档已通过 InspectEmbedded。分别核对原生岛数据和战役标记里的逐岛进度。
    // 同岛保存不能扩展、缩短或重排原生岛列表，也不能把未访问占位替换为另一种表示。
    private static bool SameIslandUpdate(JsonElement before, JsonElement saved, Identity identity, int land,
        byte[] previousDigest, byte[] nextDigest)
    {
        if (before.GetProperty("currentLand").GetInt32() != land ||
            saved.GetProperty("currentLand").GetInt32() != land ||
            before.GetProperty("playTimeDays").GetDouble() > saved.GetProperty("playTimeDays").GetDouble()) return false;
        var oldIslands = before.GetProperty("_islands");
        var newIslands = saved.GetProperty("_islands");
        if (oldIslands.GetArrayLength() != newIslands.GetArrayLength()) return false;
        for (int i = 0; i < oldIslands.GetArrayLength(); i++)
            if (i != land && oldIslands[i].GetRawText() != newIslands[i].GetRawText()) return false;

        var place = new Native.Location(1, 0, 0, identity.Difficulty, land, FiveIslandVoyage.Count);
        FiveIslandVoyage? Restore(JsonElement row, byte[] digest) =>
            Native.Restore(place, identity, row.GetProperty("customChallengeSettingsString").GetString(), digest);
        var oldVoyage = Restore(before, previousDigest);
        var newVoyage = Restore(saved, nextDigest);
        if (oldVoyage == null || newVoyage == null || oldVoyage.ArrivalDay != newVoyage.ArrivalDay ||
            oldVoyage.At(land + 1).FirstVisit != newVoyage.At(land + 1).FirstVisit) return false;
        for (int island = 1; island <= FiveIslandVoyage.Count; island++)
            if (island != land + 1 && oldVoyage.At(island) != newVoyage.At(island)) return false;

        var previous = oldIslands[land];
        var current = newIslands[land];
        return Unchanged(before, saved, "reign") && Unchanged(previous, current, "biome") &&
            previous.GetProperty("playTimeDays").GetDouble() <= current.GetProperty("playTimeDays").GetDouble() &&
            !Components(previous).SequenceEqual(Components(current));
    }

    private static bool Unchanged(JsonElement before, JsonElement after, string field) =>
        before.TryGetProperty(field, out var a) == after.TryGetProperty(field, out var b) &&
        (a.ValueKind == JsonValueKind.Undefined || a.GetRawText() == b.GetRawText());

    private static IEnumerable<(string?, string?, string?, string?)> Components(JsonElement island)
    {
        foreach (var item in island.GetProperty("objects").EnumerateArray())
        {
            yield return (item.GetProperty("name").GetString(), null, null, null);
            foreach (var component in item.GetProperty("componentData2").EnumerateArray())
                yield return (null, component.GetProperty("name").GetString(),
                    component.GetProperty("type").GetString(), component.GetProperty("data").GetString());
        }
    }
}
