using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace KingdomThreeIslands.Models;

internal enum FirstSlotGlobalDocumentStatus
{
    Unverifiable = 0,
    UnchangedOutsideFirstSlot,
    Changed
}

internal enum FirstSlotGlobalDocumentReason
{
    NotEvaluated = 0,
    OutsideFirstSlotMatches,
    OutsideFirstSlotDiffers,
    CampaignCountDiffers,
    MissingInput,
    CharacterLimitExceeded,
    NodeLimitExceeded,
    InvalidJsonOrDepthLimit,
    RootNotObject,
    DuplicateObjectKey,
    InvalidCampaigns
}

internal readonly record struct FirstSlotGlobalDocumentResult(
    FirstSlotGlobalDocumentStatus Status,
    FirstSlotGlobalDocumentReason Reason);

/// <summary>
/// 离线比较两份已解码的 Global JSON 文档，仅排除顶层 campaigns 数组的第 0 个元素。
/// 0 只是本比较规则下的数组序号，不是完整的 UI 槽位映射证明。
/// </summary>
/// <remarks>
/// 未变化仅是文档保留诊断，不代表完整持久化相等，也不能认证捕获来源、版本、槽位映射、
/// 独立岛文件、完整存档或写权限。数值只比较原始词元，不推断数值语义是否相等。
/// 每份文档最多 16 Mi 个 UTF-16 代码单元、64 层容器、250,000 个值节点（含被排除元素）。
/// 无法在这些限制内验证的输入不得视为相同。
/// </remarks>
internal static class FirstSlotGlobalDocumentComparer
{
    private const string CampaignsKey = "campaigns";
    private const int MaxChars = 16 * 1024 * 1024;
    private const int MaxDepth = 64;
    private const int MaxNodes = 250_000;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static FirstSlotGlobalDocumentResult Compare(string? before, string? after)
    {
        if (before is null || after is null)
            return Unverifiable(FirstSlotGlobalDocumentReason.MissingInput);
        if (before.Length > MaxChars || after.Length > MaxChars)
            return Unverifiable(FirstSlotGlobalDocumentReason.CharacterLimitExceeded);

        try
        {
            using var left = ParseWithinBudget(before);
            if (left is null)
                return Unverifiable(FirstSlotGlobalDocumentReason.NodeLimitExceeded);
            using var right = ParseWithinBudget(after);
            if (right is null)
                return Unverifiable(FirstSlotGlobalDocumentReason.NodeLimitExceeded);

            var reason = ValidateRoot(left.RootElement, out var leftCampaigns);
            if (reason != FirstSlotGlobalDocumentReason.NotEvaluated)
                return Unverifiable(reason);
            reason = ValidateRoot(right.RootElement, out var rightCampaigns);
            if (reason != FirstSlotGlobalDocumentReason.NotEvaluated)
                return Unverifiable(reason);

            if (leftCampaigns.GetArrayLength() != rightCampaigns.GetArrayLength())
                return new(FirstSlotGlobalDocumentStatus.Changed, FirstSlotGlobalDocumentReason.CampaignCountDiffers);

            return ObjectsMatch(left.RootElement, right.RootElement, isRoot: true)
                ? new(FirstSlotGlobalDocumentStatus.UnchangedOutsideFirstSlot, FirstSlotGlobalDocumentReason.OutsideFirstSlotMatches)
                : new(FirstSlotGlobalDocumentStatus.Changed, FirstSlotGlobalDocumentReason.OutsideFirstSlotDiffers);
        }
        catch (JsonException)
        {
            return Unverifiable(FirstSlotGlobalDocumentReason.InvalidJsonOrDepthLimit);
        }
        catch (EncoderFallbackException)
        {
            return Unverifiable(FirstSlotGlobalDocumentReason.InvalidJsonOrDepthLimit);
        }
    }

    private static FirstSlotGlobalDocumentResult Unverifiable(FirstSlotGlobalDocumentReason reason) =>
        new(FirstSlotGlobalDocumentStatus.Unverifiable, reason);

    private static JsonDocument? ParseWithinBudget(string text)
    {
        var utf8 = StrictUtf8.GetBytes(text);
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { MaxDepth = MaxDepth });
        var nodes = 0;
        // 先限制值节点数，再分配文档元数据。属性名和所有词元均受字符上限约束。
        while (reader.Read())
        {
            if (reader.TokenType is JsonTokenType.PropertyName or JsonTokenType.EndObject or JsonTokenType.EndArray)
                continue;
            if (++nodes > MaxNodes)
                return null;
        }

        return JsonDocument.Parse(utf8, new JsonDocumentOptions { MaxDepth = MaxDepth });
    }

    private static FirstSlotGlobalDocumentReason ValidateRoot(JsonElement root, out JsonElement campaigns)
    {
        campaigns = default;
        if (root.ValueKind != JsonValueKind.Object)
            return FirstSlotGlobalDocumentReason.RootNotObject;

        try
        {
            if (!HasUniqueKeysAndValidStrings(root))
                return FirstSlotGlobalDocumentReason.DuplicateObjectKey;
        }
        catch (InvalidOperationException)
        {
            // 词法解析可接受孤立的转义代理项，但读取属性名或字符串时会拒绝。
            return FirstSlotGlobalDocumentReason.InvalidJsonOrDepthLimit;
        }

        // 唯一键验证后才允许按精确名称查找。
        return root.TryGetProperty(CampaignsKey, out campaigns) &&
               campaigns.ValueKind == JsonValueKind.Array && campaigns.GetArrayLength() != 0
            ? FirstSlotGlobalDocumentReason.NotEvaluated
            : FirstSlotGlobalDocumentReason.InvalidCampaigns;
    }

    private static bool HasUniqueKeysAndValidStrings(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                // 使用有序集合，避免哈希碰撞退化；递归受解析器的容器深度限制。
                var names = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var property in value.EnumerateObject())
                {
                    if (!names.Add(property.Name) || !HasUniqueKeysAndValidStrings(property.Value))
                        return false;
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in value.EnumerateArray())
                {
                    if (!HasUniqueKeysAndValidStrings(item))
                        return false;
                }
                break;
            case JsonValueKind.String:
                _ = value.GetString();
                break;
        }

        return true;
    }

    private static bool ValuesMatch(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind)
            return false;

        return left.ValueKind switch
        {
            JsonValueKind.Object => ObjectsMatch(left, right),
            JsonValueKind.Array => ArraysMatch(left, right),
            JsonValueKind.String => string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal),
            JsonValueKind.Number => string.Equals(left.GetRawText(), right.GetRawText(), StringComparison.Ordinal),
            JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null => true,
            _ => false
        };
    }

    private static bool ObjectsMatch(JsonElement left, JsonElement right, bool isRoot = false)
    {
        // 每个对象只建立一次索引，避免逐键线性扫描。两个文档已通过唯一键验证。
        var rightProperties = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in right.EnumerateObject())
            rightProperties.Add(property.Name, property.Value);

        var leftCount = 0;
        foreach (var property in left.EnumerateObject())
        {
            leftCount++;
            var name = property.Name;
            if (!rightProperties.TryGetValue(name, out var other))
                return false;

            if (isRoot && string.Equals(name, CampaignsKey, StringComparison.Ordinal))
            {
                if (!ArraysMatch(property.Value, other, skipFirst: true))
                    return false;
            }
            else if (!ValuesMatch(property.Value, other))
            {
                return false;
            }
        }

        return leftCount == rightProperties.Count;
    }

    private static bool ArraysMatch(JsonElement left, JsonElement right, bool skipFirst = false)
    {
        if (left.GetArrayLength() != right.GetArrayLength())
            return false;

        var otherItems = right.EnumerateArray();
        // 顺序推进两个枚举器，避免对含子容器的数组反复按索引查找。
        foreach (var item in left.EnumerateArray())
        {
            otherItems.MoveNext();
            if (!skipFirst && !ValuesMatch(item, otherItems.Current))
                return false;
            skipFirst = false;
        }

        return true;
    }
}
