using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Blocks = KingdomThreeIslands.Campaigns.BlockInventory;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

internal static class InventoryTests
{
    private static Blocks.Link[] MakeLinks(V game, Identity id)
    {
        int n = game.Current;
        var full = FiveIslandLayout.Generate(game, n);
        var subset = Blocks.Select(full);
        var layout = full with { Points = full.Points.Where(p => subset.Points.Contains(p) ||
            p.Item.Id == "core.portal" && FiveIslandLayout.IsSmallPortal(n, p.Id)).ToArray() };
        var sites = layout.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.Pending(-3, 6));
        if (!B.TryPlan(layout, new(-200, 200), 0, [new(-45, -35), new(32, 45)], sites, out var plan))
            throw new InvalidDataException("synthetic placement");
        return plan.Where(p => !FiveIslandBackfill.Retired(game.At(n), p.Point)).Select((p, i) =>
        {
            string item = p.Point.Item.Id;
            var site = new SiteInventory.Entry(SiteInventory.Key(id.Owner.RunId, n, p.Point.Id), item, p.Anchor, p.Bounds);
            var row = new Blocks.Primary(site, "fixture/" + item, .5f, item == "core.merchant" ? true : null,
                p.Point.Diamonds > 0 ? p.Point.Diamonds : null,
                Blocks.HasOffer(item) ? new(n + 1, false, n % 2) : null,
                item is "core.stone" or "core.iron" ? 2.5f : null,
                item == "extras.cerberus" ? new(1, 2, 0, -1) : null);
            return new Blocks.Link(row, $"native-{i}");
        }).ToArray();
    }

    private static object Capture(Blocks.Link link)
    {
        var row = link.Row;
        var item = row.Site.Item;
        var components = new List<object>();
        void Add(string name, string type, object data) =>
            components.Add(new { name, type, data = JsonSerializer.Serialize(data) });
        Add("CRPCStamp", "CRPCSaveData", new { NetID = 1, SemiStatic = false });
        if (row.Gems is int coins) Add("Chest", "ChestData", new { coins });
        if (row.HasSpawned is bool hasSpawned) Add("MerchantSpawner", "MerchantSpawnerData", new { hasSpawned });
        if (row.Cooldown is float cooldown) Add("PayableUpgrade", "PayableUpgradeData", new { cooldown });
        if (row.Payment is { } offer)
        {
            var (price, needsGems, currency) = offer;
            if (Blocks.IsCabin(item)) Add("Cabin", "CabinData", new { price, needsGems, currencyType = currency });
            else Add("SteedSpawn", "SteedSpawnData", new { price, needsGems, currency });
        }
        if (row.Puzzle != null)
            Add("CerberusPuzzleController", "CerberusPuzzleControllerSaveData", new
            {
                State = 1, PillarData = new[] { new { State = 1 }, new { State = 0 }, new { State = 0 } },
                SpawnedLootTrolls = 0, LootTrollSpawnAttempts = 2, LastDayLootWasSpawned = -1
            });
        if (item is "extras.fire" or "extras.cerberus")
            Add("PersistentMultiRouter", "PersistentMultiRouterSaveData", new { });
        if (item == "core.griffin") Add("GriffinAnimHelper", "GriffinAnimHelperData", new { });
        if (item == "core.portal")
        {
            Add("Portal", "PortalData", new { state = 1, spawnQueue = Array.Empty<object>(), holdOpen = false, rebuildTimeRemaining = 0 });
            Add("Damageable", "DamageableData", new { hitPoints = 4, invulnerable = false });
        }
        return new
        {
            name = item, uniqueID = link.NativeId, prefabPath = row.Prefab, mode = 0,
            localPosition = new { x = row.Site.Anchor + row.Offset, y = 0, z = 0 },
            parentObject = new { linkedObjectID = "" }, componentData2 = components
        };
    }

    private static V Voyage(Identity id, int second, int stops, bool open)
    {
        var owner = id.Owner;
        var game = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
        foreach (int n in new[] { 1, second, 5 - second, 4, 5 }.Take(stops))
        {
            if (n > 1) game = game.Sail(owner, game.Current, n, true, V.Outcome.Arrived);
            if (open)
            {
                V.OpenBonus(ref game, owner, n);
                if (!V.CollectBonus(ref game, owner, n, 1)) throw new InvalidDataException();
                if (second == 3 && n > 1)
                    foreach (string side in new[] { "left", "right" })
                        game = game.RecordPortalDestroyed(owner, n, $"core.portal:{side}:1");
            }
            game = game.ObserveIsland(owner, n, JsonSerializer.Serialize(MakeLinks(game, id)), false);
        }
        return game;
    }

    private static Blocks.Link[] Links(V game, int n) =>
        JsonSerializer.Deserialize<Blocks.Link[]>(game.At(n).State)!;

    private static byte[] Document(V game, Identity id, Action<JsonArray>? modify = null)
    {
        var row = JsonNode.Parse(Fixture.Entry(game, id, "unused"))!;
        var islands = row["_islands"]!.AsArray();
        for (int n = 1; n <= V.Count; n++)
        {
            if (!game.At(n).Visited) continue;
            var world = islands[n - 1]!;
            world["_levelEdges"] = new JsonObject { ["min"] = -200, ["max"] = 200 };
            world["objects"] = JsonSerializer.SerializeToNode(Links(game, n).Reverse().Select(Capture));
        }
        modify?.Invoke(islands);
        return Fixture.Bytes(Fixture.Global(row.ToJsonString(), "test"));
    }

    private static bool Valid(V game, Identity id, Action<JsonArray>? modify = null) =>
        FiveIslandWorldInventory.Valid(Document(game, id, modify), id, SHA256.HashData(FiveIslandProgressDocument.Encode(id, game)));

    internal static void Run()
    {
        int checks = 0;
        void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("inventory " + label);
            checks++;
        }

        var id = new Fixture().Id;
        foreach (int second in new[] { 2, 3 })
        foreach (bool opened in new[] { false, true })
        for (int visits = 1; visits <= 5; visits++)
        {
            var sample = Voyage(id, second, visits, opened);
            Check(Valid(sample, id), "both routes, all stops, reverse binding");
            if (visits == 5)
                Check(Enumerable.Range(1, 5).Sum(n => Links(sample, n).Length) ==
                    (!opened ? 58 : second == 2 ? 53 : 45), "all sites reconciled");
        }

        var fresh = Voyage(id, 2, 1, false);
        CreationTests.CheckChest(Document(fresh, id), id, SHA256.HashData(FiveIslandProgressDocument.Encode(id, fresh)));
        var full = Voyage(id, 3, 5, true);
        static JsonArray Objects(JsonArray worlds, int n) => worlds[n - 1]!["objects"]!.AsArray();
        static JsonNode Find(JsonArray worlds, int n, string name) =>
            Objects(worlds, n).First(o => o!["name"]!.GetValue<string>() == name)!;
        static JsonNode Part(JsonNode obj, string name) =>
            obj["componentData2"]!.AsArray().Single(c => c!["name"]!.GetValue<string>() == name)!;
        void Reject(string message, Action<JsonArray> mutate, V? game = null) =>
            Check(!Valid(game ?? full, id, mutate), message);
        Check(Links(fresh, 1).Count(l => l.Row.Gems.HasValue) == 1, "single unopened chest");
        for (int n = 1; n <= 5; n++)
        {
            Reject("missing", a => Objects(a, n).RemoveAt(0));
            Reject("duplicate", a => Objects(a, n)[1]!["uniqueID"] = Objects(a, n)[0]!["uniqueID"]!.GetValue<string>());
            Reject("unknown template", a => Objects(a, n)[0]!["prefabPath"] = "foreign");
            Reject("misplaced", a => Objects(a, n)[0]!["localPosition"]!["x"] = 0);
            Reject("missing component", a => Objects(a, n)[0]!["componentData2"]!.AsArray().RemoveAt(0));
            Reject("outside bounds", a => a[n - 1]!["_levelEdges"]!["max"] = 1);
        }
        Reject("invalid parent", a => Objects(a, 1)[0]!["parentObject"]!["linkedObjectID"] = "unbound");
        Reject("wrong persistence mode", a => Objects(a, 1)[0]!["mode"] = 1);
        Reject("duplicate component", a => Objects(a, 1)[0]!["componentData2"]!.AsArray()
            .Add(JsonNode.Parse(Objects(a, 1)[0]!["componentData2"]![0]!.ToJsonString())));
        Reject("wrong gem count", a => Part(Find(a, 1, "core.chest"), "Chest")["data"] = "{\"coins\":999}", fresh);
        Reject("bad nested JSON", a => Part(Find(a, 1, "core.chest"), "Chest")["data"] = "{\"coins\":0,\"coins\":3}", fresh);
        Reject("gate destroyed", a => Part(Find(a, 5, "core.portal"), "Damageable")["data"] = "{\"hitPoints\":0}");
        Reject("gate opened", a => Part(Find(a, 5, "core.portal"), "Portal")["data"] =
            "{\"state\":0,\"spawnQueue\":[],\"holdOpen\":false,\"rebuildTimeRemaining\":0}");
        Reject("swapped puzzle pillars", a =>
        {
            var part = Part(Find(a, 5, "extras.cerberus"), "CerberusPuzzleController");
            var data = JsonNode.Parse(part["data"]!.GetValue<string>())!;
            data["PillarData"]![0]!["State"] = 0;
            data["PillarData"]![1]!["State"] = 1;
            part["data"] = data.ToJsonString();
        });

        // 同时篡改主对象与清单并重新编码，独立地块规则仍须拒绝。
        void RejectState(V original, int island, Func<V.Island, V.Island> change, string label)
        {
            var snapshot = original.Capture();
            snapshot.Islands[island - 1] = change(snapshot.Islands[island - 1]);
            Check(!Valid(V.Restore(id.Owner, snapshot), id), label);
        }
        RejectState(fresh, 1, s => s with { BonusReleased = true }, "opened chest reappears");
        RejectState(full, 1, s => s with { BonusReleased = false, CollectedMask = 0 }, "unopened chest lost");
        RejectState(full, 5, s => s with { DestroyedPortals = null }, "missing gates without history");
        RejectState(full, 5, s => s with { DestroyedPortals = "core.portal:left:2/core.portal:right:2" }, "wrong two gates removed");
        RejectState(fresh, 2, s => s with { State = "[]" }, "unvisited island inventory");
        void RejectLink(Func<Blocks.Primary, Blocks.Primary> change, string label)
        {
            var rows = Links(full, 5);
            rows[0] = rows[0] with { Row = change(rows[0].Row) };
            RejectState(full, 5, s => s with { State = JsonSerializer.Serialize(rows) }, label);
        }
        RejectLink(r => r with { Site = r.Site with { Key = "foreign" } }, "foreign run key");
        RejectLink(r => r with { Site = r.Site with { Item = "core.merchant" } }, "wrong catalog item");
        RejectLink(r => r with { Offset = 1000 }, "outside site");
        RejectLink(r => r with { Site = r.Site with { Bounds = new(-199, 199) } }, "overlap");
        Console.WriteLine($"PASS: {checks} world inventory checks across routes, native IDs, sites, components, gates and chests");
    }
}
