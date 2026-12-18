using System.Text.Json;
using System.Text;
using System.IO.Compression;
using BepInEx.Logging;
using Il2CppInterop.Runtime;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

// Independent physics scene. Only test triggers are active; native prefabs remain inactive.
internal sealed partial class IslandSceneDrill : IDisposable
{
    private readonly ManualLogSource log;
    private readonly Dictionary<int, byte[]> streams = new();
    private readonly Dictionary<string, BoxCollider2D> boxes = new();
    private Dictionary<string, GameObject> blocks = new();
    private Transform? rollbackRoot;
    private V.Context? session;
    private V? current;
    private Scene scene, menu;
    private Level? level;
    private AsyncOperation? unloading;
    private string stage = "start";
    private bool failed;
    private int frame;
    private const string Component = "KTI5.SceneDrill.Box.v2";

    internal IslandSceneDrill(ManualLogSource log) => this.log = log;

    internal void Tick(V voyage, V.Context owner)
    {
        if (failed) return;
        try
        {
            if (!Released()) return;
            if (current != null && (session != owner || current.Current != voyage.Current ||
                voyage.VisitedCount < current.VisitedCount))
            {
                Unload();
                return;
            }
            if (current == null)
            {
                if (session != owner || voyage.VisitedCount == 1) streams.Clear();
                session = owner;
                voyage.RequireActiveIsland(owner, voyage.Current);
                current = voyage;
                Create();
                return;
            }
            if (stage == "ready" || frame == Time.frameCount) return;
            CheckScene();
            if (stage == "ground") Populate(voyage, owner);
            else Verify(voyage, owner);
        }
        catch (Exception e) { Fail(e); }
    }

    private void CheckScene()
    {
        if (!scene.IsValid() || !scene.isLoaded || SceneManager.GetActiveScene().handle != menu.handle ||
            scene.handle == menu.handle || Level.isGenerating || IslandSaveData.poppingObjectsToScene ||
            IslandSaveData.isSavingGame) throw new InvalidOperationException();
    }

    private GameObject Root(string name)
    {
        var go = new GameObject(name);
        try
        {
            go.SetActive(false);
            SceneManager.MoveGameObjectToScene(go, scene);
            if (go.scene.handle != scene.handle) throw new InvalidOperationException();
            return go;
        }
        catch { UnityEngine.Object.Destroy(go); throw; }
    }

    private BoxCollider2D Box(string id, float x, float width, float offset)
    {
        var go = Root(id);
        go.transform.position = new Vector3(x, 0, 0);
        var box = go.AddComponent<BoxCollider2D>();
        box.isTrigger = true;
        box.size = new Vector2(width, 1);
        box.offset = new Vector2(offset, 0);
        go.SetActive(true);
        return box;
    }

    private unsafe void Create(int left = -200, int right = 200)
    {
        stage = "scene";
        if (left is < -4096 or >= 0 || right is <= 0 or > 4096 || right - left < 100)
            throw new ArgumentOutOfRangeException();
        menu = SceneManager.GetActiveScene();
        if (!menu.IsValid() || !menu.isLoaded || Level.isGenerating) throw new InvalidOperationException();
        stage = "create-scene";
        // The generated string overload calls a stripped ReadOnlySpan<char> marshaller.
        // Pin the UTF-16 scene name only for the synchronous Unity binding.
        var name = "KTI5-" + Guid.NewGuid().ToString("N");
        fixed (char* characters = name)
        {
            var span = new UnityEngine.Bindings.ManagedSpanWrapper(characters, name.Length);
            var options = new CreateSceneParameters { m_LocalPhysicsMode = LocalPhysicsMode.Physics2D };
            SceneManager.CreateScene_Injected(ref span, ref options, out scene);
        }
        stage = "check-scene";
        CheckScene();
        if (scene.name != name) throw new InvalidOperationException();
        stage = "level";
        // Keep the Level host inactive: no gameplay lifecycle or singleton initialization.
        level = Root("KTI5-Level").AddComponent<Level>();
        level.levelWidth = 2 * Math.Max(-left, right);
        level._levelEdges = new IntRange(left, right);
        var ground = Box("KTI5-Ground", (left + right) * .5f, right - left, 0);
        level.ground = ground.gameObject;
        level._groundCollider = ground;
        stage = "ground";
        frame = Time.frameCount;
    }

    private void Populate(V voyage, V.Context owner)
    {
        int island = voyage.Current;
        var layout = FiveIslandLayout.Generate(voyage, island);
        var points = layout.Points;
        var templates = new TemplateRegistry();
        var sources = new Dictionary<string, GameObject>();
        LevelBlockReader.BindClassic(templates, onMeasured: sources.Add);
        // Only this isolated geometry test inspects the optional pack assets without a live campaign.
        LevelBlockReader.BindNorse(templates, sources.Add);
        LevelBlockReader.BindGreek(templates, sources.Add);
        LevelBlockReader.BindEgyptian(templates, sources.Add);
        LevelBlockReader.BindRulers(templates, sources.Add);
        var pending = points.ToDictionary(p => p.Id, p => FiveIslandBackfill.Retired(voyage.At(island), p)
            ? (B.Site)new B.Removed() : new B.AwaitingTemplate());
        stage = "scene-measure";
        if (!templates.TryMeasure(layout, pending, out var measured, out var missing))
        {
            stage += "-" + missing;
            throw new InvalidDataException();
        }
        B.Placement[] plan;
        if (streams.TryGetValue(island, out var stream))
        {
            stage = "restore";
            var data = Read(stream, island, measured.Values.Count(site => site is B.Pending));
#if AUTO_SCENE_DRILL
            CheckArrival(data);
#endif
            stage = "manifest";
            var rows = new List<SiteInventory.Entry>();
            for (int i = data.objects.Count - 1; i >= 0; i--)
            {
                var obj = data.objects[i];
                var shape = Shape(obj);
                var left = obj.localPosition.x + shape.Offset - shape.Width / 2;
                rows.Add(new(obj.uniqueID, shape.Item, obj.localPosition.x, new(left, left + shape.Width)));
            }
            if (!LevelTerrainReader.TryRead(level!, scene.handle, B.EdgeSpace.Level, out var edges) ||
                !FiveIslandBackfill.TryRebuild(voyage, owner, island, edges, 0, Array.Empty<B.Span>(), measured, rows, out plan))
                throw new InvalidDataException();
        }
        else
        {
            stage = "plan";
            if (!NativeBackfill.TryPlan(level!, scene.handle, B.EdgeSpace.Level, voyage, owner, island,
                Array.Empty<B.Span>(), measured, out plan) || plan.Length != points.Length) throw new InvalidDataException();
        }
        stage = "stage-blocks";
        if (island == 1 && streams.Count == 0)
        {
            // The last entry requests a chest but gets a camp. All earlier clones must be discarded.
            var ordered = plan.OrderBy(p => p.Point.Diamonds).ToArray();
            var wrong = new Dictionary<string, GameObject>(sources) {
                [ordered.Last().Point.Item.Key] = sources["core.camp"]
            };
            rollbackRoot = Root("KTI5-Rollback").transform;
            bool rejected = false;
            try { IslandBlockStage.Create(rollbackRoot, scene.handle, ordered, wrong); }
            catch (InvalidOperationException) when (rollbackRoot.childCount == ordered.Length) { rejected = true; }
            if (!rejected) throw new InvalidDataException();
        }
        blocks = IslandBlockStage.Create(level!.transform, scene.handle, plan, sources);
        foreach (var item in plan)
        {
            var shape = (B.Pending)measured[item.Point.Id];
            boxes.Add(item.Point.Id, Box(item.Point.Id, item.Anchor, shape.Width, shape.LeftOffset + shape.Width / 2));
        }
        frame = Time.frameCount;
        stage = "bounds";
    }

    private sealed record Footprint(string Item, float Width, float Offset);
    private static Footprint Shape(IslandSaveData.ObjectData obj)
    {
        if (obj.componentData2.Count != 1 || obj.componentData2[0].type != Component ||
            obj.componentData2[0].name != nameof(BoxCollider2D)) throw new InvalidDataException();
        return JsonSerializer.Deserialize<Footprint>(obj.componentData2[0].data) ?? throw new InvalidDataException();
    }

    private static byte[] Encode(IslandSaveData data)
    {
        var campaign = JsonUtility.FromJson("{}", Il2CppType.Of<CampaignSaveData>()).Cast<CampaignSaveData>();
        campaign.maxIslands = V.Count;
        campaign.currentLand = data.land;
        campaign._islands = new Il2CppSystem.Collections.Generic.List<IslandSaveData>();
        campaign.SetIsland(data, data.land);
        if (campaign.GetIsland(data.land)?.Pointer != data.Pointer) throw new InvalidDataException();
        return Util.CompressData(JsonUtility.ToJson(campaign, false));
    }

    private static IslandSaveData DecodeIsland(byte[] bytes, int island, int count)
    {
        using var stream = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        var campaign = JsonUtility.FromJson(reader.ReadToEnd(), Il2CppType.Of<CampaignSaveData>()).Cast<CampaignSaveData>();
        if (campaign.currentLand != island - 1 || campaign.maxIslands != V.Count) throw new InvalidDataException();
        var data = campaign.GetIsland(island - 1);
        if (data == null || data.land != island - 1 || data.savedWithRevisions.Count == 0 || !data.ValidateSavedWithRevisions() ||
            data.objects.Count != count || data._levelEdges.min != -200 || data._levelEdges.max != 200)
            throw new InvalidDataException();
        return data;
    }

    private IslandSaveData Read(byte[] bytes, int island, int count)
    {
        var data = DecodeIsland(bytes, island, count);
        var ids = new HashSet<string>();
        for (int i = 0; i < count; i++)
        {
            var obj = data.objects[i];
            if (!ids.Add(obj.name) || obj.uniqueID != Key(island, obj.name) || obj.mode != PersistMode.RestoreExisting ||
                obj.localScale.x != 1 || obj.localScale.y != 1 || obj.localScale.z != 1 || !float.IsFinite(obj.localPosition.x) ||
                Math.Abs(obj.localPosition.x) > 184 || obj.localPosition.y != 0 || obj.localPosition.z != 0)
                throw new InvalidDataException();
        }
        return data;
    }

    private string Key(int island, string name) => SiteInventory.Key(session!.RunId, island, name);

    private void Verify(V voyage, V.Context owner)
    {
        if (rollbackRoot != null)
        {
            stage = "rollback";
            if (rollbackRoot.childCount != 0 || rollbackRoot.gameObject.activeSelf) throw new InvalidDataException();
            log.LogInfo("Scene rollback PASS late mismatch, zero surviving blocks");
            rollbackRoot = null;
        }
        int island = voyage.Current;
        var present = new Dictionary<string, B.Site>();
        var points = FiveIslandLayout.Generate(voyage, island).Points.ToDictionary(p => p.Id);
        foreach (var point in points.Values.Where(p => FiveIslandBackfill.Retired(voyage.At(island), p)))
            present.Add(point.Id, new B.Removed());
        foreach (var (id, box) in boxes)
        {
            var bounds = box.bounds;
            if (box.gameObject.scene.handle != scene.handle || box.gameObject.name != id ||
                bounds.size.x != box.size.x || bounds.center.x != box.transform.position.x + box.offset.x) throw new InvalidDataException();
            var point = points[id];
            if (blocks.TryGetValue(id, out var block))
            {
                stage = "verify-" + point.Item.Id;
                var child = PrimaryBlockReader.Target(block, point.Item.Id);
                var actual = LevelBlockReader.ReadGeometry(block, level!.transform) ?? throw new InvalidDataException();
                if (block.scene.handle != scene.handle || block.activeInHierarchy || child.gameObject.activeInHierarchy ||
                    block.transform.localPosition.x != box.transform.position.x || actual.Width != bounds.size.x ||
                    actual.LeftOffset != bounds.min.x || point.Diamonds > 0 && child.GetComponent<Chest>().currencyAmount != point.Diamonds)
                    throw new InvalidDataException();
            }
            else throw new InvalidDataException();
            present.Add(id, new B.Present(new(bounds.min.x, bounds.max.x)));
        }
        if (!NativeBackfill.TryPlan(level!, scene.handle, B.EdgeSpace.Level, voyage, owner, island,
            Array.Empty<B.Span>(), present, out var missing) || missing.Length != 0) throw new InvalidDataException();
        bool restored = streams.TryGetValue(island, out var bytes);
        if (!restored)
        {
            stage = "capture";
            var json = JsonSerializer.Serialize(new {
                land = island - 1, playTimeDays = 1, _levelEdges = new { min = -200, max = 200 },
                savedWithRevisions = Array.Empty<int>(),
                objects = boxes.Select(pair => new {
                    name = pair.Key, uniqueID = Key(island, pair.Key), mode = (int)PersistMode.RestoreExisting,
                    localPosition = new { x = pair.Value.transform.position.x, y = 0, z = 0 },
                    localScale = new { x = 1, y = 1, z = 1 },
                    componentData2 = new[] { new { name = nameof(BoxCollider2D), type = Component,
                        data = JsonSerializer.Serialize(new Footprint(points[pair.Key].Item.Id, pair.Value.size.x, pair.Value.offset.x)) } }
                })
            });
            var data = JsonUtility.FromJson(json, Il2CppType.Of<IslandSaveData>()).Cast<IslandSaveData>();
            stage = "revision";
            data.UpdateSavedWithRevisions();
            stage = "encode";
            bytes = Encode(data);
        }
        stage = "decode";
        var check = Read(bytes!, island, boxes.Count);
        for (int i = 0; i < check.objects.Count; i++)
        {
            var obj = check.objects[i];
            var box = boxes[obj.name];
            if (obj.localPosition.x != box.transform.position.x || Shape(obj) != new Footprint(points[obj.name].Item.Id, box.size.x, box.offset.x))
                throw new InvalidDataException();
        }
        streams[island] = bytes!;
        stage = "ready";
        log.LogInfo($"Scene drill PASS island={island} restored={restored} boxes={boxes.Count} revisions={check.savedWithRevisions.Count} bytes={bytes!.Length} synthetic=true nativeBlocks={blocks.Count}");
    }

    private void Unload()
    {
        if (unloading != null || !scene.IsValid()) return;
        if (scene.handle == menu.handle || scene.handle == SceneManager.GetActiveScene().handle) throw new InvalidOperationException();
        stage = "unload";
        unloading = SceneManager.UnloadSceneAsync(scene) ?? throw new InvalidOperationException();
    }

    private bool Released()
    {
        if (unloading == null) return true;
        if (!unloading.isDone) return false;
        if (scene.IsValid() && scene.isLoaded || level != null || boxes.Values.Any(box => box != null) || blocks.Values.Any(block => block != null))
            throw new InvalidOperationException();
        blocks.Clear();
        boxes.Clear();
        level = null;
        unloading = null;
        current = null;
        scene = default;
        log.LogInfo("Scene drill unloaded");
        return true;
    }

    private void Fail(Exception error)
    {
        failed = true;
        var method = error is MissingMethodException ? error.Message.Split('\n')[0] : error.TargetSite?.Name;
        log.LogWarning($"Scene drill failed stage={stage} type={error.GetType().Name} method={method}");
        Dispose();
    }

    internal bool Close()
    {
        try { Unload(); return Released(); }
        catch (Exception e) { Fail(e); return false; }
    }

    public void Dispose()
    {
        streams.Clear();
        try { Unload(); } catch (Exception) { log.LogWarning("Scene drill cleanup failed"); }
    }
}
