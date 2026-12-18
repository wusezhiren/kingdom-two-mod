#if BLOCK_RESTORE_DRILL_ONLY
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Entry = KingdomThreeIslands.Campaigns.SiteInventory.Entry;
using Link = KingdomThreeIslands.Campaigns.BlockInventory.Link;
using ObjectData = IslandSaveData.ObjectData;
using Primary = KingdomThreeIslands.Campaigns.BlockInventory.Primary;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Progress = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    private sealed record Binding(Primary Row, Persistent Child);

    // The only destinations are fresh, inactive copies. Never run Awake or pop a world.
    private void ApplyAndCheck(Binding binding)
    {
        var (row, child) = binding;
        if (child == null || child.gameObject.activeInHierarchy || child.path != row.Prefab)
            throw new InvalidOperationException();
        if (row.HasSpawned is bool spawned)
        {
            var merchant = child.GetComponent<MerchantSpawner>();
            merchant._hasSpawned = !spawned;
            merchant.Persistent_IBehaviour_ApplyData(new MerchantSpawnerData { hasSpawned = spawned });
            var data = merchant.Persistent_IBehaviour_RetrieveData().Cast<MerchantSpawnerData>();
            if (data.hasSpawned != spawned || merchant._hasSpawned != spawned) throw new InvalidDataException();
            return;
        }
        if (row.Gems is int gems)
        {
            var chest = child.GetComponent<Chest>();
            // Awake normally binds these references. Calling it would also initialize gameplay.
            chest._animator = chest.GetComponent<Animator>();
            chest._collider = chest.GetComponent<Collider2D>();
            chest._spriteFX = chest.GetComponent<SpriteRendererFX>();
            if (chest._animator == null || chest._collider == null || chest._spriteFX == null ||
                chest.currencyType != CurrencyType.Gems) throw new InvalidDataException();
            chest.currencyAmount = gems + 1;
            chest.Persistent_IBehaviour_ApplyData(new ChestData { coins = gems });
            var data = chest.Persistent_IBehaviour_RetrieveData().Cast<ChestData>();
            if (data.coins != gems || chest.currencyAmount != gems) throw new InvalidDataException();
            return;
        }
        if (row.Payment is { } offer)
        {
            if (BlockInventory.IsCabin(row.Site.Item))
            {
                var cabin = child.GetComponent<Cabin>();
                cabin.price = offer.Price + 1;
                cabin.Persistent_IBehaviour_ApplyData(new CabinData { price = offer.Price, needsGems = offer.NeedsGems,
                    currencyType = (CurrencyType)offer.Currency });
                var data = cabin.Persistent_IBehaviour_RetrieveData().Cast<CabinData>();
                if (new BlockInventory.Offer(data.price, data.needsGems, (int)data.currencyType) != offer || cabin.price != offer.Price)
                    throw new InvalidDataException();
            }
            else
            {
                var steed = child.GetComponent<SteedSpawn>();
                steed.price = offer.Price + 1;
                steed.Persistent_IBehaviour_ApplyData(new SteedSpawnData { price = offer.Price, needsGems = offer.NeedsGems,
                    currency = (CurrencyType)offer.Currency });
                var data = steed.Persistent_IBehaviour_RetrieveData().Cast<SteedSpawnData>();
                if (new BlockInventory.Offer(data.price, data.needsGems, (int)data.currency) != offer || steed.price != offer.Price)
                    throw new InvalidDataException();
            }
            return;
        }
        if (row.Cooldown is float time)
        {
            var upgrade = child.GetComponent<PayableUpgrade>();
            var configured = upgrade.cooldown;
            var available = upgrade.timeAvailableFrom;
            upgrade.Persistent_IBehaviour_ApplyData(new PayableUpgradeData { cooldown = time });
            var remaining = upgrade.Persistent_IBehaviour_RetrieveData().Cast<PayableUpgradeData>().cooldown;
            log.LogInfo($"Upgrade check {row.Site.Item} configured={configured}:{upgrade.cooldown} available={available}:{upgrade.timeAvailableFrom} remaining={remaining}");
            if (remaining != time) throw new InvalidDataException();
            return;
        }
        if (child.GetComponent<BeggarCamp>() == null && child.GetComponent<Statue>() == null) throw new InvalidDataException();
    }

    private static Primary[] Initial(Guid run, int island, B.Placement[] plan,
        IReadOnlyDictionary<string, GameObject> prefabs) => plan.Select(p => {
            var point = p.Point;
            var block = prefabs[point.Item.Key];
            var child = PrimaryBlockReader.Resolve(block, point.Item.Id);
            var source = Resources.Load<GameObject>(child.path);
            if (source == null || source.scene.IsValid() || source.GetComponent<Persistent>()?.path != child.path ||
                child.serializeComponents != (point.Item.Kind is "statue" or "portal") ||
                point.Item.Id == "core.portal" && source.GetComponents<Portal>().Single().type != Portal.Type.Regular)
                throw new InvalidDataException();
            var site = new Entry(SiteInventory.Key(run, island, point.Id), point.Item.Id, p.Anchor, p.Bounds);
            BlockInventory.Cerberus? puzzle = null;
            if (point.Item.Id == "extras.cerberus")
            {
                var controller = child.GetComponents<CerberusPuzzleController>().Single();
                if (source.GetComponents<SteedSpawn>().Single().steeds.Single().steedType != SteedType.Cerberus ||
                    source.GetComponentsInChildren<CerberusPuzzlePillar>(true).Length != 3) throw new InvalidDataException();
                puzzle = new(1, 2, controller._spawnedLootTrolls, controller._lastDayLootWasSpawned);
            }
            return new Primary(site, child.path, PrimaryBlockReader.Offset(block, child),
                point.Item.Id == "core.merchant" ? true : null, point.Diamonds > 0 ? point.Diamonds : null,
                BlockInventory.HasOffer(point.Item.Id) ? new(island + 1, false, island % 2) : null,
                point.Item.Kind == "tech" ? 2.5f : null, puzzle);
        }).ToArray();

    private Dictionary<string, ObjectData> CloneBlocks(V game, V.Context owner, CampaignLayout layout,
        IReadOnlyDictionary<string, GameObject> prefabs, Primary[] source, B.Span edges, B.Span[] obstacles,
        IslandSaveData? prior = null)
    {
        int island = game.Current;
        game.RequireActiveIsland(owner, island);
        // 仅在首访时准备测试状态。重建必须读取已解码的该岛原生对象，再按稳定键重排。
        if ((prior == null) != string.IsNullOrEmpty(game.At(island).State)) throw new InvalidDataException();
        var previous = new Dictionary<string, ObjectData>(StringComparer.Ordinal);
        if (prior != null)
        {
            var verified = ReadPrimaries(game, island, prior);
            if (prior.land != island - 1 || verified.Length != source.Length) throw new InvalidDataException();
            for (int i = 0; i < verified.Length; i++) previous.Add(verified[i].Site.Key, prior.objects[i]);
            if (!source.ToHashSet().SetEquals(verified)) throw new InvalidDataException();
        }
        var root = new GameObject("KTI5-InactiveBlockFixture");
        try
        {
            root.SetActive(false);
            root.hideFlags = HideFlags.HideAndDontSave;
            root.transform.position = new Vector3(80, 0, 0);
            root.transform.localScale = new Vector3(2, 1, 1);
            var points = layout.Points.ToDictionary(p => SiteInventory.Key(owner.RunId, island, p.Id));
            var rows = source.ToDictionary(p => p.Site.Key);
            var observed = new List<Binding>();
            foreach (var row in source)
            {
                var point = points[row.Site.Key];
                var prefab = prefabs[point.Item.Key];
                if (row.Site.Item != point.Item.Id || prefab == null || prefab.scene.IsValid() || root.activeSelf)
                    throw new InvalidDataException();
                var clone = UnityEngine.Object.Instantiate(prefab, root.transform, false);
                if (clone == null || clone.activeInHierarchy || clone.transform.parent != root.transform ||
                    clone.transform.localScale.x != 1) throw new InvalidOperationException();
                clone.name = row.Site.Key;
                clone.transform.localPosition = new Vector3(row.Site.Anchor, 0, 0);
            }
            stage = "block-bind";
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                var block = root.transform.GetChild(i);
                var row = rows[block.name];
                var item = points[block.name].Item.Id;
                var child = PrimaryBlockReader.Resolve(block.gameObject, item);
                var shape = LevelBlockReader.ReadGeometry(block.gameObject, root.transform) ?? throw new InvalidDataException();
                var site = new Entry(block.name, item, block.localPosition.x, new(shape.LeftOffset, shape.LeftOffset + shape.Width));
                var offset = PrimaryBlockReader.Offset(block.gameObject, child);
                if (Math.Abs(root.transform.InverseTransformPoint(child.transform.position).x - (site.Anchor + offset)) > .001f)
                    throw new InvalidDataException();
                observed.Add(new(row with { Site = site, Prefab = child.path, Offset = offset }, child));
            }
            stage = "block-preflight";
            CheckRouteInventory(game, owner, layout, source, observed.Select(p => p.Row).ToArray(), edges, obstacles);
            var gates = layout.Points.Where(p => p.Item.Id == "core.portal").ToArray();
            return CaptureNative(observed, root.transform, binding => {
                var row = binding.Row;
                if (Gate(row))
                {
                    int index = Array.IndexOf(gates, points[row.Site.Key]);
                    var check = PrepareGate(binding.Child, index, prior == null ? null : previous[row.Site.Key]);
                    return obj => { check(obj); CheckClosedGate(row, obj); };
                }
                if (row.Puzzle != null)
                {
                    var point = points[row.Site.Key];
                    var template = PrimaryBlockReader.Resolve(prefabs[point.Item.Key], point.Item.Id);
                    var check = PreparePuzzle(binding.Child, template, prior == null ? null : previous[row.Site.Key], row.Payment);
                    return obj => { check(obj); CheckComponents(row, obj); };
                }
                ApplyAndCheck(binding);
                return obj => CheckComponents(binding.Row, obj);
            });
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            if (root != null) throw new InvalidOperationException();
        }
    }

    // Synchronous and menu-only. Never yield, touch a campaign, or register into the live tables.
    private Dictionary<string, ObjectData> CaptureNative(List<Binding> bindings, Transform origin,
        Func<Binding, Action<ObjectData>> prepare)
    {
        stage = "object-isolate";
        if (Level.isGenerating || IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame ||
            IslandSaveData._currentlySavingIsland != null) throw new InvalidOperationException();
        var registered = IslandSaveData.registeredPersistents;
        var ids = IslandSaveData.idsByObject;
        var objects = IslandSaveData.objectsByID;
        var result = new Dictionary<string, ObjectData>();
        try
        {
            IslandSaveData.registeredPersistents = new();
            IslandSaveData.idsByObject = new();
            IslandSaveData.objectsByID = new();
            foreach (var binding in bindings)
            {
                var (row, child) = binding;
                stage = "block-apply-" + row.Site.Item;
                var check = prepare(binding);
                stage = "object-cache-" + row.Site.Item;
                // ObjectData stores immediate-parent coordinates. A LevelBlock is not a Persistent parent.
                var before = child.transform.position;
                child.transform.SetParent(origin, true);
                child.RecalcCache();
                if (child.cachedPersistentParent != null || child.transform.parent != origin || child.gameObject.activeInHierarchy ||
                    child.transform.position != before || child.transform.localPosition.x != row.Site.Anchor + row.Offset)
                    throw new InvalidDataException();
                stage = "object-register-" + row.Site.Item;
                IslandSaveData.RegisterPersistent(child);
                stage = "object-id-" + row.Site.Item;
                var id = IslandSaveData.GetID(child);
                if (string.IsNullOrWhiteSpace(id) || !IslandSaveData.registeredPersistents.Contains(child) ||
                    IslandSaveData.objectsByID[id] != child || IslandSaveData.idsByObject[child] != id ||
                    IslandSaveData.GetGameObject(id) != child.gameObject) throw new InvalidDataException();
                stage = "object-ctor-" + row.Site.Item;
                var obj = new ObjectData(child, false);
                if (obj.uniqueID != id || obj.prefabPath != row.Prefab || obj.localPosition.x != row.Site.Anchor + row.Offset ||
                    obj.mode != PersistMode.CreateObject || !string.IsNullOrEmpty(obj.parentObject?.linkedObjectID))
                    throw new InvalidDataException();
                stage = "object-data-" + row.Site.Item;
                check(obj);
                result.Add(row.Site.Key, obj);
            }
            if (IslandSaveData.registeredPersistents.Count != result.Count || IslandSaveData.idsByObject.Count != result.Count ||
                IslandSaveData.objectsByID.Count != result.Count) throw new InvalidDataException();
            return result;
        }
        finally
        {
            IslandSaveData.objectsByID = objects;
            IslandSaveData.idsByObject = ids;
            IslandSaveData.registeredPersistents = registered;
            if (IslandSaveData.registeredPersistents?.Pointer != registered?.Pointer ||
                IslandSaveData.idsByObject?.Pointer != ids?.Pointer || IslandSaveData.objectsByID?.Pointer != objects?.Pointer)
                throw new InvalidOperationException();
        }
    }

    private static Primary CheckComponents(Primary row, ObjectData obj)
    {
        if (Gate(row))
        {
            CheckClosedGate(row, obj);
            return row;
        }
        bool stamp = false, helper = false, router = false;
        BlockInventory.Offer? payment = null;
        BlockInventory.Cerberus? puzzle = null;
        float? cooldown = null;
        bool? spawned = null;
        int? gems = null;
        for (int i = 0; i < obj.componentData2.Count; i++)
        {
            var c = obj.componentData2[i];
            if (string.IsNullOrEmpty(c.data)) throw new InvalidDataException();
            if (!stamp && c.name == nameof(CRPCStamp) && c.type == nameof(CRPCSaveData)) stamp = true;
            else if (gems == null && c.name == nameof(Chest) && c.type == nameof(ChestData))
                gems = JsonUtility.FromJson(c.data, Il2CppType.Of<ChestData>()).Cast<ChestData>().coins;
            else if (spawned == null && c.name == nameof(MerchantSpawner) && c.type == nameof(MerchantSpawnerData))
                spawned = JsonUtility.FromJson(c.data, Il2CppType.Of<MerchantSpawnerData>()).Cast<MerchantSpawnerData>().hasSpawned;
            else if (payment == null && BlockInventory.IsCabin(row.Site.Item) && c.name == nameof(Cabin) && c.type == nameof(CabinData))
            {
                var data = JsonUtility.FromJson(c.data, Il2CppType.Of<CabinData>()).Cast<CabinData>();
                payment = new(data.price, data.needsGems, (int)data.currencyType);
            }
            else if (payment == null && !BlockInventory.IsCabin(row.Site.Item) && c.name == nameof(SteedSpawn) && c.type == nameof(SteedSpawnData))
            {
                var data = JsonUtility.FromJson(c.data, Il2CppType.Of<SteedSpawnData>()).Cast<SteedSpawnData>();
                payment = new(data.price, data.needsGems, (int)data.currency);
            }
            else if (cooldown == null && c.name == nameof(PayableUpgrade) && c.type == nameof(PayableUpgradeData))
                cooldown = JsonUtility.FromJson(c.data, Il2CppType.Of<PayableUpgradeData>()).Cast<PayableUpgradeData>().cooldown;
            else if (puzzle == null && row.Site.Item == "extras.cerberus" && c.name == nameof(CerberusPuzzleController) &&
                c.type == nameof(CerberusPuzzleControllerSaveData))
                puzzle = ReadPuzzle(Part<CerberusPuzzleControllerSaveData>(obj, c.name));
            else if (!helper && c.name == nameof(GriffinAnimHelper) && c.type == nameof(GriffinAnimHelperData)) helper = true;
            else if (!router && c.name == nameof(PersistentMultiRouter) && c.type == nameof(PersistentMultiRouterSaveData)) router = true;
            else throw new InvalidDataException();
        }
        var observed = row with { HasSpawned = spawned, Gems = gems, Payment = payment, Cooldown = cooldown, Puzzle = puzzle };
        if (!stamp || helper != (row.Site.Item == "core.griffin") || router != (row.Site.Item is "extras.fire" or "extras.cerberus") ||
            observed != row) throw new InvalidDataException();
        return observed;
    }

    private static GlobalSaveData NewRoster()
    {
        var text = JsonSerializer.Serialize(new {
            _currentCampaign = 0, _currentChallenge = 0,
            campaigns = Enumerable.Range(1, 10).Select(day => new { playTimeDays = day, challengeId = 0 }),
            challenges = new[] { new { playTimeDays = 81, challengeId = 1 } }
        });
        var roster = JsonUtility.FromJson(text, Il2CppType.Of<GlobalSaveData>()).Cast<GlobalSaveData>();
        if (roster.Pointer == GlobalSaveData._loaded?.Pointer || roster.campaigns.Count != 10 ||
            roster.campaigns.Pointer == GlobalSaveData._loaded?.campaigns?.Pointer) throw new InvalidDataException();
        roster.campaigns[0]._islands = new();
        return roster;
    }

    private static byte[] FirstDigest(byte[] bytes) => FirstSlotSpliceVerifier.TryReadEntry(bytes, 0, 10, out var first)
        ? SHA256.HashData(first) : throw new InvalidDataException();

    private void ReloadRoster(ref GlobalSaveData roster, ref V voyage, Identity identity, byte[] before)
    {
        stage = "world-encode";
        var campaign = roster.campaigns[0];
        CampaignProgressAdapter.ApplyProgress(campaign, identity, voyage);
        var digest = SHA256.HashData(FiveIslandProgressDocument.Encode(identity, voyage));
        var text = JsonUtility.ToJson(roster, false);
        byte[] compressed = Util.CompressData(text);
        using var gzip = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, new UTF8Encoding(false, true));
        var inflated = reader.ReadToEnd();
        var bytes = Encoding.UTF8.GetBytes(inflated);
        stage = "world-splice";
        if (inflated != text || !FirstSlotSpliceVerifier.Verify(before, bytes, 0, 10, FirstDigest(before), FirstDigest(bytes)))
            throw new InvalidDataException();
        stage = "world-inspect";
        if (Progress.InspectEmbedded(bytes, identity, digest) != Progress.EmbeddedState.WorldData) throw new InvalidDataException();
        stage = "world-decode";
        var next = JsonUtility.FromJson(inflated, Il2CppType.Of<GlobalSaveData>()).Cast<GlobalSaveData>();
        if (next.Pointer == roster.Pointer || next.Pointer == GlobalSaveData._loaded?.Pointer || next.campaigns.Count != 10 ||
            !next.TryGetCampaign(0, 0, out var row) || row.Pointer != next.campaigns[0].Pointer || row.Pointer == campaign.Pointer)
            throw new InvalidDataException();
        voyage = Progress.Restore(new(1, 0, row.challengeId, (int)row.difficultyLevel, row.currentLand, row.maxIslands),
            identity, row.customChallengeSettingsString, digest) ?? throw new InvalidDataException();
        CampaignProgressAdapter.CheckMenu(row, voyage);
        for (int n = 1; n <= V.Count; n++)
        {
            if (!voyage.At(n).Visited) continue;
            var copy = row.GetIsland(n - 1);
            if (copy == null || copy.land != n - 1 || !copy.ValidateSavedWithRevisions() ||
                JsonUtility.ToJson(copy, false) != JsonUtility.ToJson(campaign.GetIsland(n - 1), false))
                throw new InvalidDataException();
            ReadPrimaries(voyage, n, copy);
        }
        roster = next;
    }

    private static Primary[] ReadPrimaries(V voyage, int island, IslandSaveData data)
    {
        var metadata = JsonSerializer.Deserialize<Link[]>(voyage.At(island).State)!;
        var refs = Enumerable.Range(0, data.objects.Count).Select(i => {
            var obj = data.objects[i];
            if (obj.mode != PersistMode.CreateObject || !string.IsNullOrEmpty(obj.parentObject?.linkedObjectID))
                throw new InvalidDataException();
            return new BlockInventory.ObjectRef(obj.uniqueID, obj.prefabPath, obj.localPosition.x);
        }).ToArray();
        if (!BlockInventory.TryBind(metadata, refs, out var result)) throw new InvalidDataException();
        CheckGateRoster(voyage, island, result);
        for (int i = 0; i < result.Length; i++) result[i] = CheckComponents(result[i], data.objects[i]);
        return result;
    }

    private Primary[] RoundTripBlocks(Primary[] rows, Dictionary<string, ObjectData> objects,
        ref V voyage, ref GlobalSaveData roster, Identity identity)
    {
        int island = voyage.Current, land = island - 1;
        voyage.RequireActiveIsland(fixtureOwner, island);
        stage = "block-capture";
        var json = JsonSerializer.Serialize(new {
            land, playTimeDays = 1, _levelEdges = new { min = -200, max = 200 }, savedWithRevisions = Array.Empty<int>(),
            objects = Array.Empty<object>()
        });
        var data = JsonUtility.FromJson(json, Il2CppType.Of<IslandSaveData>()).Cast<IslandSaveData>();
        var links = rows.Select(row => new Link(row, objects[row.Site.Key].uniqueID)).ToArray();
        foreach (var row in rows.Reverse()) data.objects.Add(objects[row.Site.Key]);
        data.UpdateSavedWithRevisions();
        if (data.objects.Count != rows.Length || data.savedWithRevisions.Count == 0) throw new InvalidDataException();
        stage = "block-embed";
        var before = Encoding.UTF8.GetBytes(JsonUtility.ToJson(roster, false));
        var campaign = roster.campaigns[0];
        voyage = voyage.ObserveIsland(fixtureOwner, island, JsonSerializer.Serialize(links), false);
        campaign.SetIsland(data, land);
        if (campaign.GetIsland(land)?.Pointer != data.Pointer) throw new InvalidDataException();
        ReloadRoster(ref roster, ref voyage, identity, before);
        stage = "block-decode";
        var decoded = roster.campaigns[0].GetIsland(land);
        if (decoded == null || decoded.Pointer == data.Pointer || decoded.land != land || decoded.objects.Count != rows.Length ||
            decoded.savedWithRevisions.Count == 0 || !decoded.ValidateSavedWithRevisions() ||
            decoded._levelEdges.min != -200 || decoded._levelEdges.max != 200) throw new InvalidDataException();
        stage = "block-components";
        var result = ReadPrimaries(voyage, island, decoded);
        int total = 0;
        for (int i = 0; i < result.Length; i++)
        {
            var obj = decoded.objects[i];
            var original = objects[result[i].Site.Key];
            if (obj.Pointer == original.Pointer || JsonUtility.ToJson(obj, false) != JsonUtility.ToJson(original, false))
                throw new InvalidDataException();
            total += obj.componentData2.Count;
        }
        Array.Reverse(result);
        if (!result.SequenceEqual(rows)) throw new InvalidDataException();
        log.LogInfo($"Block stream PASS island={island} objects={rows.Length} nativeComponents={total} revisions={decoded.savedWithRevisions.Count} detached=true nativeIds=true");
        return result;
    }

    private Dictionary<string, GameObject> MeasurePrimaries(CampaignLayout layout, out IReadOnlyDictionary<string, B.Site> measured)
    {
        stage = "block-measure";
        var registry = new TemplateRegistry();
        var sources = new Dictionary<string, GameObject>();
        LevelBlockReader.BindClassic(registry, onMeasured: sources.Add);
        LevelBlockReader.BindNorse(registry, sources.Add);
        LevelBlockReader.BindGreek(registry, sources.Add);
        var pending = layout.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.AwaitingTemplate());
        if (!registry.TryMeasure(layout, pending, out measured, out var missing))
        {
            stage += "-" + missing;
            throw new InvalidDataException();
        }
        return sources;
    }

    private void CheckBlockRestore(V game, B.Span edges, B.Span[] obstacles)
    {
        stage = "block-guard";
        game.RequireActiveIsland(fixtureOwner, 1);
        if (Level.isGenerating || IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame)
            throw new InvalidOperationException();
        var transfer = WorldTransfer.Open();
#if PRIVATE_BLOCK_DRILL
        if (transfer is { Reading: false }) ResumeCreation(transfer, edges, obstacles);
#endif
        if (transfer is { Reading: true })
        {
            ResumeWorld(transfer, edges, obstacles);
            return;
        }
        foreach (int second in new[] { 2, 3 })
            CheckBlockRoute(game, edges, obstacles, second, transfer);
    }

    private void CheckBlockRoute(V game, B.Span edges, B.Span[] obstacles, int second, WorldTransfer? transfer)
    {
        var registered = IslandSaveData.registeredPersistents;
        var count = registered?.Count;
        var roster = NewRoster();
        var identity = new Identity(fixtureOwner, 2, 0, "detached-world", 0, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var expected = new Dictionary<int, Primary[]>();
        int capturedGates = 0, retiredGates = 0, rebuiltGates = 0;
        foreach (int island in new[] { 1, second, 5 - second, 4, 5 })
        {
            if (island != 1)
                game = game.Sail(fixtureOwner, game.Current, island, true, V.Outcome.Arrived);
            var layout = RouteLayout(game, island);
            var prefabs = MeasurePrimaries(layout, out var states);
            if (!B.TryPlan(layout, edges, 0, obstacles, states, out var plan)) throw new InvalidDataException();
            stage = "block-source";
            var first = Initial(fixtureOwner.RunId, island, plan, prefabs);
            capturedGates += first.Count(Gate);
            var captured = CloneBlocks(game, fixtureOwner, layout, prefabs, first, edges, obstacles);
            var saved = RoundTripBlocks(first, captured, ref game, ref roster, identity);
#if PRIVATE_BLOCK_DRILL
            if (transfer != null && second == 3 && island == 1)
            {
                var start = transfer with { FileName = Path.Combine(Path.GetDirectoryName(transfer.FileName)!, "start-fixture.json") };
                start.Save(roster, identity, game);
            }
#endif
            var reloaded = CloneBlocks(game, fixtureOwner, layout, prefabs, saved, edges, obstacles, roster.campaigns[0].CurrentIsland);
            if (captured.Any(pair => pair.Value.Pointer == reloaded[pair.Key].Pointer)) throw new InvalidDataException();
            stage = "block-depart";
            if (V.OpenBonus(ref game, fixtureOwner, island) != saved.Single(p => p.Gems.HasValue).Gems)
                throw new InvalidDataException();
            if (!V.CollectBonus(ref game, fixtureOwner, island, 1)) throw new InvalidDataException();
            var remaining = Depart(ref game, fixtureOwner, second, saved, reloaded);
            expected.Add(island, RoundTripBlocks(remaining, reloaded, ref game, ref roster, identity));
        }
        foreach (int island in new[] { 1, 5 - second, second, 4, 5 })
        {
            var before = Encoding.UTF8.GetBytes(JsonUtility.ToJson(roster, false));
            game = game.Sail(fixtureOwner, game.Current, island, true, V.Outcome.Arrived);
            ReloadRoster(ref roster, ref game, identity, before);
            stage = "block-return";
            var layout = RouteLayout(game, island);
            var prefabs = MeasurePrimaries(layout, out _);
            var restored = ReadPrimaries(game, island, roster.campaigns[0].CurrentIsland);
            int countBefore = layout.Points.Length;
            int removed = RetiredGates(game, island, second);
            if (!restored.Reverse().SequenceEqual(expected[island]) || V.OpenBonus(ref game, fixtureOwner, island) != 0 ||
                V.CollectBonus(ref game, fixtureOwner, island, 1) || game.PendingDrops(island).Count() != FiveIslandLayout.DiamondBonus(island) - 1 ||
                CloneBlocks(game, fixtureOwner, layout, prefabs, restored, edges, obstacles, roster.campaigns[0].CurrentIsland).Count != countBefore - 1 - removed ||
                IslandSaveData.registeredPersistents?.Pointer != registered?.Pointer || IslandSaveData.registeredPersistents?.Count != count)
                throw new InvalidDataException();
            retiredGates += removed;
            rebuiltGates += restored.Count(Gate);
            log.LogInfo($"Primary restore PASS island={island} placed={countBefore} reloaded={countBefore} returned={restored.Length} repeat=0 inactive=true syntheticTerrain=true");
        }
        if (capturedGates != 18 || retiredGates != (second == 3 ? 8 : 0) || rebuiltGates != capturedGates - retiredGates)
            throw new InvalidDataException();
        log.LogInfo($"Gate roster PASS second={second} captured={capturedGates} retired={retiredGates} rebuilt={rebuiltGates}");
        var pending = Enumerable.Range(1, V.Count).Sum(n => game.PendingDrops(n).Count());
        if (second == 3 && transfer != null)
        {
            stage = "world-export";
            transfer.Save(roster, identity, game);
        }
        log.LogInfo($"World roster PASS second={second} visits=5 returns=5 payload=WorldData pending={pending} isolated=true");
    }
}
#endif
