using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;

namespace KingdomThreeIslands.Models;

// 离线检查定向替换。输入为已解压的 UTF-8；数组序号和预期摘要由外部提供。
// 只与此次替换前的文档比较，不把旧备份的其他槽当作恢复目标。
internal static class FirstSlotSpliceVerifier
{
    internal const int MaxBytes = 64 << 20;
    private readonly record struct Slice(int Start, int End);

    // 只返回完整校验后的原始条目，不重新编码其他槽的数字或字符串。
    internal static bool TryReadEntry(ReadOnlySpan<byte> document, int index, int count,
        out ReadOnlySpan<byte> entry)
    {
        entry = default;
        if (document.Length > MaxBytes || count is < 1 or > 10000 || index < 0 || index >= count) return false;
        try
        {
            if (!Locate(document, index, count, out var slice)) return false;
            entry = document[slice.Start..slice.End];
            return true;
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    // 仅构造内存候选；预期原件摘要来自已冻结的选择。调用方仍须核实映射和写入权限。
    internal static byte[]? ReplaceEntry(ReadOnlySpan<byte> document, int index, int count,
        ReadOnlySpan<byte> original, ReadOnlySpan<byte> replacement)
    {
        if (original.Length != 32 || replacement.Length is 0 or > MaxBytes ||
            !TryReadEntry(document, index, count, out var old) ||
            !original.SequenceEqual(SHA256.HashData(old)) || !document.Overlaps(old, out int start)) return null;
        int length = document.Length - old.Length + replacement.Length;
        if (length > MaxBytes) return null;
        var candidate = new byte[length];
        document[..start].CopyTo(candidate);
        replacement.CopyTo(candidate.AsSpan(start));
        document[(start + old.Length)..].CopyTo(candidate.AsSpan(start + replacement.Length));
        return Verify(document, candidate, index, count, original, SHA256.HashData(replacement)) ? candidate : null;
    }

    internal static bool Verify(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after, int index, int count,
        ReadOnlySpan<byte> original, ReadOnlySpan<byte> replacement)
    {
        if (count is < 1 or > 10000 || index < 0 || index >= count ||
            original.Length != 32 || replacement.Length != 32 || original.SequenceEqual(replacement) ||
            before.Length > MaxBytes || after.Length > MaxBytes) return false;
        try
        {
            return Locate(before, index, count, out var a) && Locate(after, index, count, out var b) &&
                before[..a.Start].SequenceEqual(after[..b.Start]) && before[a.End..].SequenceEqual(after[b.End..]) &&
                original.SequenceEqual(SHA256.HashData(before[a.Start..a.End])) &&
                replacement.SequenceEqual(SHA256.HashData(after[b.Start..b.End]));
        }
        catch (JsonException) { return false; }
        catch (InvalidOperationException) { return false; } // invalid UTF-8 or unpaired escaped surrogate
    }

    private static bool Locate(ReadOnlySpan<byte> bytes, int index, int count, out Slice slice)
    {
        slice = default;
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 128 });
        int budget = 5_000_000;
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return false;
        return ReadValue(ref reader, ref budget, index, count, ref slice) && slice.End > 0 && !reader.Read();
    }

    // 只保留当前对象链的键。包括被替换条目在内的每个值都要检查。
    private static bool ReadValue(ref Utf8JsonReader r, ref int budget, int index, int count,
        ref Slice slice, bool campaigns = false, bool target = false)
    {
        if (--budget < 0 || (campaigns && r.TokenType != JsonTokenType.StartArray) ||
            (target && r.TokenType != JsonTokenType.StartObject)) return false;
        switch (r.TokenType)
        {
            case JsonTokenType.StartObject:
                var keys = new HashSet<string>(StringComparer.Ordinal);
                while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                {
                    if (r.TokenType != JsonTokenType.PropertyName || keys.Count >= 100_000) return false;
                    var name = r.GetString()!;
                    bool list = r.CurrentDepth == 1 && name == "campaigns";
                    if (!keys.Add(name) || !r.Read() || !ReadValue(ref r, ref budget, index, count, ref slice, list))
                        return false;
                }
                return r.TokenType == JsonTokenType.EndObject && (!target || keys.Count > 0);
            case JsonTokenType.StartArray:
                int n = 0;
                while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                {
                    if (campaigns && n >= count) return false;
                    bool selected = campaigns && n == index;
                    int start = (int)r.TokenStartIndex;
                    if (!ReadValue(ref r, ref budget, index, count, ref slice, target: selected)) return false;
                    if (selected) slice = new(start, (int)r.BytesConsumed);
                    n++;
                }
                return r.TokenType == JsonTokenType.EndArray && (!campaigns || n == count);
            case JsonTokenType.String:
                _ = r.GetString();
                return true;
            case JsonTokenType.Number:
                return r.ValueSpan.Length <= 4096;
            default:
                return r.TokenType is JsonTokenType.True or JsonTokenType.False or JsonTokenType.Null;
        }
    }
}
