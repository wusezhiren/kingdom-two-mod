#if BLOCK_RESTORE_DRILL_ONLY
using System.Text.Json;
using Il2CppInterop.Runtime;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Entry = KingdomThreeIslands.Campaigns.SiteInventory.Entry;
using ObjectData = IslandSaveData.ObjectData;
using Primary = KingdomThreeIslands.Campaigns.BlockInventory.Primary;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
#if GATE_PUZZLE_DRILL
    // -c Gate-Puzzle-Drill -p:IslandSceneDrill=true -p:BlockRestoreDrillOnly=true
    // Separate from the supported inventory and WorldTransfer. Only a detached, in-memory island.
    private void CheckGateAndPuzzle(V game, B.Span edges, B.Span[] obstacles)
    {
        foreach (int next in new[] { 2, 3, 4, 5 })
            game = game.Sail(fixtureOwner, game.Current, next, true, V.Outcome.Arrived);
        game.RequireActiveIsland(fixtureOwner, 5);
        var full = FiveIslandLayout.Generate(game, game.Current);
        int blocked = 0;
        foreach (var item in new[] { "core.portal", "extras.cerberus" })
        {
            // Try both even if one native component throws, but never proceed after failed cleanup.
            var registered = IslandSaveData.registeredPersistents;
            var ids = IslandSaveData.idsByObject;
            var objects = IslandSaveData.objectsByID;
            var counts = (registered?.Count, ids?.Count, objects?.Count);
            var layout = full with { Points = full.Points.Where(p => p.Item.Id == item).ToArray() };
            try
            {
                ProbeItem(game.Current, layout, edges, obstacles);
            }
            catch (Exception e) when (stage != "probe-cleanup")
            {
                // Native exception text may include arbitrary data. Only emit recognized exception kinds.
                var cause = new[] { "NullReferenceException", "ArgumentNullException", "InvalidCastException",
                    "IndexOutOfRangeException", "MissingMethodException", "MissingReferenceException" }
                    .FirstOrDefault(name => e.Message.Contains(name, StringComparison.Ordinal)) ?? "unknown";
                var path = new[] { "Portal.UpdateGraphics", "Portal.SetAnimation", "Portal.Close", "Portal.MakeImpassable",
                    "Portal.ClearSpawnQueue", "Portal.set_state", "DebrisGroup", "AnimationSync", "CRPCHeader",
                    "CerberusPuzzlePillar.ApplyData", "PuzzleController.set_State", "PayableComponent", "Managers.get_Inst" }
                    .Where(name => e.Message.Contains(name, StringComparison.Ordinal));
                log.LogWarning($"Inactive probe blocked item={item} stage={stage} type={e.GetType().Name} cause={cause} path={string.Join(",", path)}");
                blocked++;
                continue;
            }
            finally
            {
                if (registered?.Pointer != IslandSaveData.registeredPersistents?.Pointer ||
                    ids?.Pointer != IslandSaveData.idsByObject?.Pointer || objects?.Pointer != IslandSaveData.objectsByID?.Pointer ||
                    counts != (registered?.Count, ids?.Count, objects?.Count)) throw new InvalidOperationException();
            }
            log.LogInfo($"Inactive probe rebuilt item={item} count={layout.Points.Length} nativeIds=true detached=true");
        }
        stage = "probe-summary";
        if (blocked != 0) throw new InvalidDataException();
        log.LogInfo("Inactive probe complete regularClosed=true cerberusUnsolved=true");
    }

    private void ProbeItem(int island, CampaignLayout layout, B.Span edges, B.Span[] obstacles)
    {
        stage = "probe-plan";
        if (layout.Points.Length == 0 || Level.isGenerating || IslandSaveData.poppingObjectsToScene ||
            IslandSaveData.isSavingGame || IslandSaveData._currentlySavingIsland != null) throw new InvalidOperationException();
        var prefabs = MeasurePrimaries(layout, out var states);
        stage = "probe-place";
        if (!B.TryPlan(layout, edges, 0, obstacles, states, out var plan) || plan.Length != layout.Points.Length)
            throw new InvalidDataException();
        var point = plan[0].Point;
        var prefab = prefabs[point.Item.Key];
        stage = "probe-template";
        var template = PrimaryBlockReader.Resolve(prefab, point.Item.Id);
        var resource = Resources.Load<GameObject>(template.path);
        bool gate = point.Item.Id == "core.portal";
        if (resource == null || resource.scene.IsValid() || resource.GetComponents<Persistent>().Single() is not
                { mode: PersistMode.CreateObject, persistObject: true } asset || asset.path != template.path ||
            template.serializeComponents != gate || (gate ? resource.GetComponents<Portal>().Single().type != Portal.Type.Regular :
                resource.GetComponents<SteedSpawn>().Single().steeds.Single().steedType != SteedType.Cerberus))
            throw new InvalidDataException();
        var behaviours = template.GetComponents<MonoBehaviour>().Where(c => c != null && c.TryCast<Persistent.IBehaviour>() != null);
        log.LogInfo($"Inactive probe item={point.Item.Id} behaviours=" + string.Join(",", behaviours.Select(c => c.GetIl2CppType().Name)));
        var offset = PrimaryBlockReader.Offset(prefab, template);
        string KeyOf(B.Placement p) => SiteInventory.Key(fixtureOwner.RunId, island, p.Point.Id);
        var rows = plan.Select(p => new Primary(new Entry(KeyOf(p), p.Point.Item.Id, p.Anchor, p.Bounds),
            template.path, offset, null, null)).ToArray();

        Dictionary<string, ObjectData> Capture(Dictionary<string, ObjectData>? saved)
        {
            stage = "probe-clone";
            var root = new GameObject("KTI5-InactiveCandidate");
            try
            {
                root.SetActive(false);
                root.hideFlags = HideFlags.HideAndDontSave;
                root.transform.position = new Vector3(80, 0, 0);
                root.transform.localScale = new Vector3(2, 1, 1);
                var clones = IslandBlockStage.Create(root.transform, root.scene.handle, plan, prefabs);
                var bindings = new List<Binding>();
                stage = "probe-identity";
                foreach (var p in plan.Reverse())
                {
                    var block = clones[p.Point.Id];
                    var child = PrimaryBlockReader.Resolve(block, p.Point.Item.Id);
                    var bounds = LevelBlockReader.ReadGeometry(block, root.transform) ?? throw new InvalidDataException();
                    var site = new Entry(KeyOf(p), p.Point.Item.Id, block.transform.localPosition.x,
                        new(bounds.LeftOffset, bounds.LeftOffset + bounds.Width));
                    if (child == template || child.path != template.path || child.serializeComponents != gate ||
                        PrimaryBlockReader.Offset(block, child) != offset || child.gameObject.activeInHierarchy ||
                        !child.transform.IsChildOf(root.transform)) throw new InvalidDataException();
                    bindings.Add(new(new(site, child.path, offset, null, null), child));
                }
                if (!SiteInventory.TryRestore(layout, fixtureOwner.RunId, island, rows.Select(r => r.Site).ToArray(),
                    bindings.Select(b => b.Row.Site).ToArray(), new HashSet<string>(), edges, 0, obstacles, out _))
                    throw new InvalidDataException();
                return CaptureNative(bindings, root.transform, binding => {
                    var prior = saved?[binding.Row.Site.Key];
                    var index = Array.FindIndex(rows, r => r.Site.Key == binding.Row.Site.Key);
                    var check = gate ? PrepareGate(binding.Child, index, prior) : PreparePuzzle(binding.Child, template, prior);
                    return obj => {
                        stage = "probe-tags";
                        if (prior == null && binding.Row.Site.Key == rows[^1].Site.Key)
                            log.LogInfo($"Inactive probe item={point.Item.Id} parts=" + string.Join(",", Enumerable.Range(0,
                                obj.componentData2.Count).Select(i => obj.componentData2[i].name + ":" + obj.componentData2[i].type)));
                        if (obj.componentData2.Count != (gate ? 3 : 4) || binding.Child.gameObject.activeInHierarchy ||
                            binding.Child.transform.parent != root.transform || binding.Child.path != template.path)
                            throw new InvalidDataException();
                        // Never apply networking identity to a clone. Its stamp must still be present exactly once.
                        Part<CRPCSaveData>(obj, nameof(CRPCStamp));
                        check(obj);
                    };
                });
            }
            finally
            {
                var step = stage;
                stage = "probe-cleanup";
                UnityEngine.Object.DestroyImmediate(root);
                if (root != null) throw new InvalidOperationException();
                stage = step;
            }
        }

        var captured = Capture(null);
        stage = "probe-embed";
        var json = JsonSerializer.Serialize(new { land = island - 1, playTimeDays = 1, _levelEdges = new { min = -200, max = 200 },
            savedWithRevisions = Array.Empty<int>(), objects = Array.Empty<object>() });
        var data = JsonUtility.FromJson(json, Il2CppType.Of<IslandSaveData>()).Cast<IslandSaveData>();
        var links = rows.Select(r => new BlockInventory.Link(r, captured[r.Site.Key].uniqueID)).ToArray();
        foreach (var row in rows.Reverse()) data.objects.Add(captured[row.Site.Key]);
        data.UpdateSavedWithRevisions();
        stage = "probe-decode";
        var decoded = DecodeIsland(Encode(data), island, rows.Length);
        var refs = Enumerable.Range(0, decoded.objects.Count).Select(i => {
            var obj = decoded.objects[i];
            return new BlockInventory.ObjectRef(obj.uniqueID, obj.prefabPath, obj.localPosition.x);
        }).ToArray();
        if (decoded.Pointer == data.Pointer || !BlockInventory.TryBind(links, refs, out var ordered)) throw new InvalidDataException();
        var bySite = new Dictionary<string, ObjectData>();
        for (int i = 0; i < ordered.Length; i++)
        {
            var key = ordered[i].Site.Key;
            var obj = decoded.objects[i];
            if (obj.Pointer == captured[key].Pointer || JsonUtility.ToJson(obj, false) != JsonUtility.ToJson(captured[key], false))
                throw new InvalidDataException();
            bySite.Add(key, obj);
        }
        log.LogInfo($"Inactive probe decoded item={point.Item.Id} count={bySite.Count} nativeIds=true");
        var rebuilt = Capture(bySite);
        if (rebuilt.Count != rows.Length || bySite.Any(p => p.Value.Pointer == rebuilt[p.Key].Pointer)) throw new InvalidDataException();
    }

#endif
    private static T Part<T>(ObjectData obj, string component) where T : Il2CppSystem.Object
    {
        var part = Enumerable.Range(0, obj.componentData2.Count).Select(i => obj.componentData2[i]).Single(c => c.name == component);
        if (part.type != typeof(T).Name || string.IsNullOrWhiteSpace(part.data)) throw new InvalidDataException();
        return JsonUtility.FromJson(part.data, Il2CppType.Of<T>()).Cast<T>();
    }

    private static void SameData(Il2CppSystem.Object expected, Il2CppSystem.Object actual)
    {
        if (expected == null || actual == null || JsonUtility.ToJson(expected, false) != JsonUtility.ToJson(actual, false))
            throw new InvalidDataException();
    }
}
#endif
