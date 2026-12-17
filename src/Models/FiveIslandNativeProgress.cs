using System.Text.Json;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;

namespace KingdomThreeIslands.Models;

// 原生战役的进度载荷。只在已独立验证的普通首槽中解析，不从标记本身推断归属。
internal static class FiveIslandNativeProgress
{
    private const string Prefix = "KTI5/2/";
    private const int MaxText = 1_400_000;

    internal readonly record struct Location(int UiSlot, int NativeSlot, int Challenge, int Difficulty,
        int Land, int IslandCount);

    // Native menu fields use zero-based lands. Visited order and per-land completion use different orders.
    internal sealed record MenuProgress(int FurthestLand, int[] Visited, bool[] Secured, FiveIslandVoyage.Technology Purchased);

    // For embedded records only. A missing island cannot be inferred from the voyage marker.
    internal readonly record struct IslandRecord(int Land, double Days, double? LastPlayedDay = null);

    internal enum EmbeddedState { Invalid, HeadersOnly, WorldData }

    // 仅检查本次读回的内嵌数据；有世界载荷不代表原生加载或写入授权已通过。
    internal static EmbeddedState InspectEmbedded(byte[] document, Identity identity, ReadOnlySpan<byte> digest)
    {
        const EmbeddedState invalid = EmbeddedState.Invalid;
        if (!FirstSlotSpliceVerifier.TryReadEntry(document, 0, 10, out var entry) ||
            !document.AsSpan().Overlaps(entry, out int start)) return invalid;
        try
        {
            var reader = new Utf8JsonReader(document, new JsonReaderOptions { MaxDepth = 128 });
            bool active = false, ordinary = false;
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1) continue;
                bool slot = reader.ValueTextEquals("_currentCampaign"), challenge = reader.ValueTextEquals("_currentChallenge");
                if (reader.ValueTextEquals("currentCampaign") || reader.ValueTextEquals("currentChallenge")) return invalid;
                if (!reader.Read()) return invalid;
                if (slot) active = reader.GetInt32() == 0;
                if (challenge) ordinary = reader.GetInt32() == 0;
                reader.Skip();
            }
            if (!active || !ordinary) return invalid;
            using var json = JsonDocument.Parse(document.AsMemory(start, entry.Length), new JsonDocumentOptions { MaxDepth = 128 });
            var row = json.RootElement;
            int land = row.GetProperty("currentLand").GetInt32();
            var place = new Location(1, 0, row.GetProperty("challengeId").GetInt32(),
                row.GetProperty("difficultyLevel").GetInt32(), land, row.GetProperty("maxIslands").GetInt32());
            var voyage = Restore(place, identity, row.GetProperty("customChallengeSettingsString").GetString(), digest);
            if (voyage == null || row.TryGetProperty("islands", out _)) return invalid;
            var menu = Project(voyage);
            int tech = menu.Purchased switch
            {
                FiveIslandVoyage.Technology.Wood => 1,
                FiveIslandVoyage.Technology.Stone => 2,
                FiveIslandVoyage.Technology.Iron => 3,
                _ => throw new InvalidOperationException()
            };
            if (row.GetProperty("furthestUnlockedLand").GetInt32() != menu.FurthestLand ||
                row.GetProperty("furthestUnlockedTech").GetInt32() != tech ||
                !row.GetProperty("visitedIslands").EnumerateArray().Select(i => i.GetInt32()).SequenceEqual(menu.Visited) ||
                !row.GetProperty("securedIslands").EnumerateArray().Select(i => i.GetBoolean()).SequenceEqual(menu.Secured)) return invalid;
            var islands = row.GetProperty("_islands");
            if (islands.GetArrayLength() is < 1 or > FiveIslandVoyage.Count) return invalid;
            var records = new IslandRecord?[islands.GetArrayLength()];
            EmbeddedState? state = null;
            for (int i = 0; i < records.Length; i++)
            {
                var island = islands[i];
                if (island.ValueKind == JsonValueKind.Null) continue;
                if (!voyage.At(i + 1).Visited && IsEmptyIsland(island)) continue;
                records[i] = new(island.GetProperty("land").GetInt32(), island.GetProperty("playTimeDays").GetDouble(),
                    island.TryGetProperty("lastPlayedTimeDays", out var last) ? last.GetDouble() : null);
                var next = InspectWorld(island);
                // 当前岛与返航目标必须完整；不能用当前岛的世界替代其他岛。
                if (next == invalid || (state.HasValue && state != next)) return invalid;
                state = next;
            }
            return MatchesEmbedded(voyage, row.GetProperty("playTimeDays").GetDouble(), land, records)
                ? state ?? invalid : invalid;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return invalid;
        }
    }

    // Unity 可把 1→3 中间的空位序列化为默认对象。拒绝非默认字段和未知载荷。
    internal static bool IsEmptyIsland(JsonElement island)
    {
        if (island.ValueKind != JsonValueKind.Object || island.EnumerateObject().Count() != 10 ||
            !island.TryGetProperty("_levelEdges", out var edges) || edges.ValueKind != JsonValueKind.Object ||
            edges.EnumerateObject().Count() != 2) return false;
        static bool Number(JsonElement obj, string key, decimal expected = 0) => obj.TryGetProperty(key, out var value) &&
            value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var n) && n == expected && value.GetDouble() == (double)expected;
        static bool Empty(JsonElement obj, string key) => obj.TryGetProperty(key, out var value) &&
            value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0;
        return Number(island, "land") && Number(island, "playTimeDays") && Number(island, "lastPlayedTimeDays") &&
            Number(island, "_islandTimePlayed") && Number(island, "biome") && Number(island, "lastPlayedReign", -1) &&
            island.TryGetProperty("repopGrassHack", out var grass) && grass.ValueKind == JsonValueKind.False &&
            Number(edges, "min") && Number(edges, "max") && Empty(island, "savedWithRevisions") && Empty(island, "objects");
    }

    private static EmbeddedState InspectWorld(JsonElement island)
    {
        var revisions = island.GetProperty("savedWithRevisions");
        var objects = island.GetProperty("objects");
        if (revisions.GetArrayLength() == 0)
            return objects.GetArrayLength() == 0 ? EmbeddedState.HeadersOnly : EmbeddedState.Invalid;
        foreach (var revision in revisions.EnumerateArray())
            if (!revision.TryGetInt32(out int value) || value < 0) return EmbeddedState.Invalid;
        bool populated = false;
        foreach (var obj in objects.EnumerateArray())
        {
            if (obj.GetProperty("name").ValueKind != JsonValueKind.String) return EmbeddedState.Invalid;
            foreach (var component in obj.GetProperty("componentData2").EnumerateArray())
            {
                var name = component.GetProperty("name");
                var data = component.GetProperty("data");
                if (name.ValueKind != JsonValueKind.String || data.ValueKind != JsonValueKind.String ||
                    component.GetProperty("type").ValueKind != JsonValueKind.String) return EmbeddedState.Invalid;
                populated |= !name.ValueEquals("") && !data.ValueEquals("");
            }
        }
        return populated ? EmbeddedState.WorldData : EmbeddedState.Invalid;
    }

    internal static bool MatchesEmbedded(FiveIslandVoyage voyage, double campaignDays, int current,
        IReadOnlyList<IslandRecord?> islands)
    {
        if (!double.IsFinite(campaignDays) || campaignDays <= 0 || voyage.ArrivalDay > campaignDays || current != voyage.Current - 1 ||
            islands.Count > FiveIslandVoyage.Count || current >= islands.Count) return false;
        for (int i = 0; i < FiveIslandVoyage.Count; i++)
        {
            var record = i < islands.Count ? islands[i] : null;
            if (voyage.At(i + 1).Visited != record.HasValue) return false;
            if (record is { } row && (row.Land != i || !double.IsFinite(row.Days) || row.Days < 0)) return false;
            if (voyage.At(i + 1).AwaySince is double left && record?.LastPlayedDay != left) return false;
        }
        return true;
    }

    internal static MenuProgress Project(FiveIslandVoyage voyage)
    {
        var snapshot = voyage.Capture();
        var visits = new int[voyage.VisitedCount];
        var secured = new bool[FiveIslandVoyage.Count];
        for (int i = 0; i < snapshot.Islands.Length; i++)
        {
            var island = snapshot.Islands[i];
            if (island.Visited) visits[island.FirstVisit - 1] = i;
            secured[i] = island.ObjectiveMet;
        }
        return new(voyage.FurthestUnlocked - 1, visits, secured, snapshot.Progress.Purchased);
    }

    private static bool Matches(Location place, Identity id) => FiveIslandResumeIdentity.Valid(id) &&
        place is { UiSlot: 1, NativeSlot: 0, Challenge: 0, IslandCount: FiveIslandVoyage.Count,
            Land: >= 0 and < FiveIslandVoyage.Count } && id.NativeSlot == place.NativeSlot &&
        place.Difficulty == id.Difficulty;

    internal static string Encode(Location place, Identity id, FiveIslandVoyage voyage)
    {
        if (!Matches(place, id) || voyage.Current != place.Land + 1) throw new InvalidDataException();
        return Prefix + Convert.ToBase64String(FiveIslandProgressDocument.Encode(id, voyage));
    }

    internal static FiveIslandVoyage? Restore(Location place, Identity id, string? text, ReadOnlySpan<byte> digest)
    {
        if (!Matches(place, id) || text is not { Length: > 0 and <= MaxText } || digest.Length != 32 ||
            !text.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(text[Prefix.Length..]); }
        catch (FormatException) { return null; }
        if (!text.AsSpan(Prefix.Length).SequenceEqual(Convert.ToBase64String(bytes))) return null;
        var voyage = FiveIslandProgressDocument.ReadVerified(bytes, digest, out var stored);
        return stored == id && voyage?.Current == place.Land + 1 ? voyage : null;
    }
}
