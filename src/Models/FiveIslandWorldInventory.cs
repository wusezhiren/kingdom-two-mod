using System.Text.Json;
using KingdomThreeIslands.Campaigns;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Blocks = KingdomThreeIslands.Campaigns.BlockInventory;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;

namespace KingdomThreeIslands.Models;

// 只认停用主对象清单格式。模板路径、几何和原生 ID 必须来自独立进度摘要绑定的清单。
// 此处不加载资源，也不由文档推断 UI 映射、任务归属或写入权限。
internal static class FiveIslandWorldInventory
{
    internal static bool Valid(byte[] document, Identity identity, byte[] digest)
    {
        try
        {
            if (!FiveIslandResumeIdentity.Valid(identity) || identity.NativeSlot != 0 ||
                digest is not { Length: 32 } ||
                Native.InspectEmbedded(document, identity, digest) != Native.EmbeddedState.WorldData ||
                !FirstSlotSpliceVerifier.TryReadEntry(document, 0, 10, out var entry) ||
                !document.AsSpan().Overlaps(entry, out int start)) return false;
            using var parsed = JsonDocument.Parse(document.AsMemory(start, entry.Length), new JsonDocumentOptions { MaxDepth = 128 });
            var row = parsed.RootElement;
            int land = row.GetProperty("currentLand").GetInt32();
            var game = Native.Restore(new(1, 0, 0, identity.Difficulty, land, FiveIslandVoyage.Count),
                identity, row.GetProperty("customChallengeSettingsString").GetString(), digest);
            if (game == null) return false;
            var islands = row.GetProperty("_islands");
            for (int n = 1; n <= FiveIslandVoyage.Count; n++)
            {
                var state = game.At(n);
                if (!state.Visited)
                {
                    // InspectEmbedded 已确认对应原生空位只有 null、缺省或 Unity 默认对象。
                    if (state.State != "" || state.BonusReleased || state.DestroyedPortals != null) return false;
                    continue;
                }
                if (!CheckIsland(game, identity.Owner.RunId, n, islands[n - 1])) return false;
            }
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or
            FormatException or KeyNotFoundException or IndexOutOfRangeException or InvalidDataException)
        {
            return false;
        }
    }

    private static bool CheckIsland(FiveIslandVoyage game, Guid run, int island, JsonElement world)
    {
        var state = game.At(island);
        var full = FiveIslandLayout.Generate(game, island);
        var primary = Blocks.Select(full);
        var selected = primary.Points.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var layout = full with { Points = full.Points.Where(p => selected.Contains(p.Id) ||
            FiveIslandLayout.IsSmallPortal(island, p.Id)).ToArray() };
        var removed = layout.Points.Where(p => FiveIslandBackfill.Retired(state, p))
            .Select(p => SiteInventory.Key(run, island, p.Id)).ToHashSet(StringComparer.Ordinal);
        int count = layout.Points.Length - removed.Count;
        var objects = world.GetProperty("objects");
        if (objects.GetArrayLength() != count || string.IsNullOrEmpty(state.State)) return false;
        var links = JsonSerializer.Deserialize<Blocks.Link[]>(state.State);
        if (links == null || links.Length != count || JsonSerializer.Serialize(links) != state.State) return false;

        var refs = new Blocks.ObjectRef[count];
        for (int i = 0; i < count; i++)
        {
            var obj = objects[i];
            if (obj.GetProperty("mode").GetInt32() != 0) return false; // PersistMode.CreateObject
            if (obj.TryGetProperty("parentObject", out var parent) && parent.ValueKind != JsonValueKind.Null &&
                !string.IsNullOrEmpty(parent.GetProperty("linkedObjectID").GetString())) return false;
            refs[i] = new(obj.GetProperty("uniqueID").GetString()!, obj.GetProperty("prefabPath").GetString()!,
                obj.GetProperty("localPosition").GetProperty("x").GetSingle());
        }
        // 每次岛屿捕获有独立的原生 ID 表。不可要求跨岛 ID 唯一，也不可按数组索引认领。
        if (!Blocks.TryBind(links, refs, out var bound)) return false;
        var limits = world.GetProperty("_levelEdges");
        var edges = new B.Span(limits.GetProperty("min").GetSingle(), limits.GetProperty("max").GetSingle());
        var rows = links.Select(l => l.Row).ToArray();
        if (!SiteInventory.TryRestore(layout, run, island, rows.Select(r => r.Site).ToArray(),
                bound.Select(r => r.Site).ToArray(), removed, edges, 0, [], out _) ||
            !Blocks.Matches(primary, run, island, state.BonusReleased,
                rows.Where(r => r.Site.Item != "core.portal").ToArray(),
                bound.Where(r => r.Site.Item != "core.portal").ToArray(), edges, 0, [])) return false;
        for (int i = 0; i < count; i++)
            if (!Components(bound[i], objects[i])) return false;
        return true;
    }

    private static bool Components(Blocks.Primary row, JsonElement obj)
    {
        string item = row.Site.Item;
        var parts = new Dictionary<string, (string Type, string Data)>(StringComparer.Ordinal);
        foreach (var part in obj.GetProperty("componentData2").EnumerateArray())
        {
            string? name = part.GetProperty("name").GetString();
            string? type = part.GetProperty("type").GetString();
            string? data = part.GetProperty("data").GetString();
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(type) || string.IsNullOrEmpty(data) ||
                parts.Count >= 4 || !parts.TryAdd(name, (type, data))) return false;
        }
        bool Part(string name, string type, Func<JsonElement, bool>? valid = null)
        {
            if (!parts.Remove(name, out var found) || found.Type != type) return false;
            using var json = JsonDocument.Parse(found.Data);
            var data = json.RootElement;
            return data.ValueKind == JsonValueKind.Object && UniqueKeys(data) && (valid == null || valid(data));
        }

        if (!Part("CRPCStamp", "CRPCSaveData")) return false;
        if (item == "core.portal")
            return row is { HasSpawned: null, Gems: null, Payment: null, Cooldown: null, Puzzle: null } &&
                Part("Portal", "PortalData", data => data.GetProperty("state").GetInt32() == 1 &&
                    data.GetProperty("spawnQueue").GetArrayLength() == 0 &&
                    !data.GetProperty("holdOpen").GetBoolean() && data.GetProperty("rebuildTimeRemaining").GetDouble() == 0) &&
                Part("Damageable", "DamageableData", data => data.GetProperty("hitPoints").GetInt32() > 0) &&
                parts.Count == 0;

        if (row.Gems is int gems && !Part("Chest", "ChestData", data => data.GetProperty("coins").GetInt32() == gems))
            return false;
        if (row.HasSpawned is bool spawned && !Part("MerchantSpawner", "MerchantSpawnerData",
            data => data.GetProperty("hasSpawned").GetBoolean() == spawned)) return false;
        if (row.Cooldown is float time && !Part("PayableUpgrade", "PayableUpgradeData",
            data => data.GetProperty("cooldown").GetSingle() == time)) return false;
        if (row.Payment is { } offer)
        {
            bool cabin = Blocks.IsCabin(item);
            string name = cabin ? "Cabin" : "SteedSpawn";
            if (!Part(name, name + "Data", data => data.GetProperty("price").GetInt32() == offer.Price &&
                data.GetProperty("needsGems").GetBoolean() == offer.NeedsGems &&
                data.GetProperty(cabin ? "currencyType" : "currency").GetInt32() == offer.Currency)) return false;
        }
        if (row.Puzzle is { } puzzle && !Part("CerberusPuzzleController", "CerberusPuzzleControllerSaveData",
            data => MatchesPuzzle(data, puzzle))) return false;
        if (item == "core.griffin" && !Part("GriffinAnimHelper", "GriffinAnimHelperData")) return false;
        if (item is "extras.fire" or "extras.cerberus" &&
            !Part("PersistentMultiRouter", "PersistentMultiRouterSaveData")) return false;
        return parts.Count == 0;
    }

    // 组件载荷是字符串中的另一个 JSON 文档，外层文档的唯一键检查不会进入该字符串。
    private static bool UniqueKeys(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().All(UniqueKeys);
        if (value.ValueKind != JsonValueKind.Object) return true;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        return value.EnumerateObject().All(field => keys.Add(field.Name) && UniqueKeys(field.Value));
    }

    private static bool MatchesPuzzle(JsonElement data, Blocks.Cerberus puzzle)
    {
        var pillars = data.GetProperty("PillarData");
        if (data.GetProperty("State").GetInt32() != 1 || pillars.GetArrayLength() != 3) return false;
        for (int i = 0; i < 3; i++)
            if (pillars[i].GetProperty("State").GetInt32() != ((puzzle.AcquiredMask >> i) & 1)) return false;
        return data.GetProperty("LootTrollSpawnAttempts").GetInt32() == puzzle.Attempts &&
            data.GetProperty("SpawnedLootTrolls").GetInt32() == puzzle.Spawned &&
            data.GetProperty("LastDayLootWasSpawned").GetInt32() == puzzle.LastDay;
    }
}
