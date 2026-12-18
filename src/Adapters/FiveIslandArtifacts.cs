using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Object = UnityEngine.Object;
using Plan = KingdomThreeIslands.Adapters.FiveIslandArtifactsPlan;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// Active new-island trial only. The caller owns the verified session, scene lifetime
// and isolated save routing. No grants or changes to global prefabs or native progress.
internal sealed class FiveIslandArtifacts(V voyage, Func<bool> verified) : IDisposable
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly List<Access> required = new();
    private readonly Dictionary<string, GameObject> instances = new(StringComparer.Ordinal);
    private FiveIslandArtifactsPlan? plan;
    private Level? level;
    private GameObject? root;
    private int frame, scene, start;
    private LevelWindow.Sample previous;
    private ActiveIslandSurvey.Survey? observed;
    private B.Placement[] placements = [];
    private bool busy, disposed;
    internal string Stage { get; private set; } = "idle";
    internal string Summary { get; private set; } = "";
    internal bool Failed { get; private set; }
    internal bool Ready { get; private set; }
#if RA_SITE_DRILL
    // Only expose the exact, verified new-island roots. Restoration must authenticate
    // its own objects, including already delivered or carried cargo.
    internal bool TryRaPlacement(out GameObject site, out GameObject[] cargo)
    {
        site = null!;
        cargo = [];
        if (thread != Environment.CurrentManagedThreadId || !Ready || disposed || plan?.FreeRa != true)
            return false;
        try
        {
            if (!Current() || required.Any(a => a.Status != 1) || !CheckInstances(true)) return false;
            var altar = instances[plan.Key(plan.Layout.Points.Single(p => p.Item.Id == Plan.Altar))];
            var items = plan.Layout.Points.Where(p => p.Item.Id is Plan.Mirror or Plan.Statue)
                .OrderBy(p => p.Id, StringComparer.Ordinal).Select(p => instances[plan.Key(p)]).ToArray();
            if (items.Length != 3 || !Current()) return false;
            site = altar;
            cargo = items;
            return true;
        }
        catch (Exception) { return false; }
    }

    private static void RegisterRa(TemplateRegistry registry, Dictionary<string, GameObject> sources)
    {
        var ra = FiveIslandRaSite.Load();
        void Bind(string key, GameObject target)
        {
            var block = target.transform.parent.parent.gameObject;
            if (!ValidChild(block, target)) throw new InvalidDataException();
            sources.Add(key, block);
            registry.Register("artifact", key, () => LevelBlockReader.ReadGeometry(target, target.transform));
        }
        Bind(Plan.Altar, ra.Site);
        Bind(Plan.Mirror, ra.Mirror);
        Bind(Plan.Statue, ra.Statue);
    }
#endif

    // Retain both delegates across asynchronous provider callbacks. Callbacks never touch Unity.
    internal sealed class Access(DlcType expected)
    {
        private int status;
        private Il2CppSystem.Action<DlcType>? success;
        private Il2CppSystem.Action<DlcType, string>? failure;
        internal int Status => Volatile.Read(ref status);
        internal void Request()
        {
            success = new Action<DlcType>(actual => {
                if (expected != actual || Interlocked.CompareExchange(ref status, 1, 0) != 0)
                    Interlocked.Exchange(ref status, -1);
            });
            failure = new Action<DlcType, string>((_, _) => Interlocked.Exchange(ref status, -1));
            DlcService.IsDlcInstalled(expected, success, failure);
        }
    }

    private bool Current() => !disposed && verified() && !disposed && level != null &&
        Managers._Inst?._level == level && Managers._Inst.game.currentLand == voyage.Current - 1 &&
        level.isActiveAndEnabled && level.gameObject.scene.handle == scene && SceneManager.GetActiveScene().handle == scene &&
        BiomeHolder.inst != null && BiomeHolder.inst.BiomeIndex == BiomeHolder.OakAndBirchBiomeIndex;

    internal bool Tick(Level active)
    {
        if (thread != Environment.CurrentManagedThreadId || disposed || busy) return false;
        busy = true;
        try
        {
            if (plan == null)
            {
                Stage = "session";
                level = active;
                scene = active.gameObject.scene.handle;
                start = Time.frameCount;
                if (scene == 0 || !Current()) return Reject();
                Stage = "selection";
                plan = new(voyage);
                Stage = "dlc";
                if (plan.Norse) required.Add(new(DlcType.NorseLands));
                if (plan.Egyptian) required.Add(new(DlcType.Egypt));
                if (plan.Greek) required.Add(new(DlcType.CallOfOlympus));
                if (plan.Deadlands && !BiomeHolder.inst.IsBiomeEnabledForCampaign(BiomeHolder.DeadlandsBiomeIndex))
                    return Reject();
                foreach (var access in required) access.Request();
            }
            if (active != level || !Current()) { Stage = "session"; return Reject(); }
            if (!Ready && Time.frameCount - start > 600) return Reject();
            if (required.Any(a => a.Status < 0)) { Stage = "dlc"; return Reject(); }
            if (required.Any(a => a.Status == 0)) return false;
            if (instances.Count > 0)
            {
                if (Time.frameCount == frame) return Ready;
                Stage = "readback";
                if (!CheckInstances(true) || !Current()) return Reject();
                Stage = "ready";
                return Ready = true;
            }

            Stage = "terrain";
            if (!LevelTerrainReader.TrySampleActive(active, out var sample, out var issue) ||
                !LevelTerrainReader.TryReadActive(active, sample, out var bounds))
            {
                Stage = $"terrain-{issue}";
                observed = null;
                return false;
            }
            Stage = "survey";
            var survey = ActiveIslandSurvey.Read(active, sample, bounds);
            if (previous != sample || frame + 1 != Time.frameCount || observed == null || !observed.SameAs(survey))
            {
                previous = sample;
                frame = Time.frameCount;
                observed = survey;
                return false;
            }
            Stage = "existing";
            if (!Unique(false)) return Reject();
            Stage = "templates";
            var registry = new TemplateRegistry();
            var sources = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            if (plan.Norse) LevelBlockReader.BindNorse(registry, sources.Add);
#if RA_SITE_DRILL
            if (plan.FreeRa) RegisterRa(registry, sources);
            else
#endif
            if (plan.Egyptian) LevelBlockReader.BindEgyptian(registry, sources.Add);
            if (plan.Greek) LevelBlockReader.BindGreek(registry, sources.Add);
            if (plan.Deadlands) LevelBlockReader.BindRulers(registry, sources.Add);
            var pending = plan.Layout.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.AwaitingTemplate());
            if (!registry.TryMeasure(plan.Layout, pending, out _, out _)) return Reject();
            var targets = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (var point in plan.Layout.Points)
            {
                var source = sources[point.Item.Key];
                var child = point.Item.Kind == "ruler"
                    ? source.GetComponentsInChildren<UnlockNewRulerStatue>(true).Single().gameObject
                    : Feature(source, point.Item.Id);
                if (!ValidChild(source, child)) return Reject();
                var measured = LevelBlockReader.ReadGeometry(child, child.transform) ?? throw new InvalidDataException();
#if RA_SITE_DRILL
                if (point.Item.Id is Plan.Mirror or Plan.Statue)
                {
                    var pay = child.GetComponents<PayableComponent>().Single();
                    measured = Plan.CargoFootprint(measured, pay.playerPayPointOffset.x, pay.playerPayDistance,
                        pay.payablePlacementExclusionOffset.x, pay.payablePlacementExclusionDistance);
                }
#endif
                pending[point.Id] = FiveIslandArtifactsPlan.Reserve(measured);
                targets.Add(point.Id, child);
            }
            Stage = "capacity";
            var portals = Object.FindObjectsByType<Portal>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(p => p.gameObject.scene.handle == scene && p.type == Portal.Type.Regular)
                .Select(p => (p.transform.position.x - sample.Origin) / sample.Scale).ToArray();
            var obstacles = survey.Obstacles.Select(o => o.Local).ToArray();
            Summary = $"portals={portals.Length} required={plan.Pairs * 2} obstacles={obstacles.Length}";
            foreach (var point in plan.Layout.Points)
                if (pending[point.Id] is B.Pending measured)
                    Summary += $" {point.Item.Id}={Math.Sign(point.X) * measured.Width:F2}";
            if (!plan.TryPlan(bounds, survey.Center, obstacles, portals, pending, out placements))
            {
#if RA_SITE_DRILL
                if (plan.FreeRa)
                    Summary += Plan.FreeSpace(bounds, survey.Center, obstacles);
                else
#endif
                if (B.TryMeasureExtension(plan.Layout, bounds, survey.Center, obstacles, pending, out var gap))
                    Summary += $" shortLeft={gap.Left} shortRight={gap.Right}";
                return Reject();
            }
            Summary += $" placedLeft={placements.Count(p => p.Point.X < 0)} placedRight={placements.Count(p => p.Point.X > 0)}";
            Stage = "stage";
            root = new GameObject("FiveIslandArtifacts");
            root.SetActive(false);
            root.transform.SetParent(active.transform, false);
            if (root.scene.handle != scene) return Reject();
            foreach (var placement in placements)
            {
                var source = targets[placement.Point.Id];
                var instance = Object.Instantiate(source, root.transform, false);
                instances.Add(plan.Key(placement.Point), instance);
                if (placement.Point.Item.Kind == "ruler")
                    instance.GetComponent<UnlockNewRulerStatue>().rulerToUnlock =
                        PrimaryBlockReader.Monarch(placement.Point.Item.Id);
                var position = source.transform.localPosition;
                position.x = placement.Anchor;
                instance.transform.localPosition = position;
                // Block all payment, including inactive nested rewards, until the host
                // verifies the native quest, its controls and the player's equipment.
                var payments = instance.GetComponentsInChildren<Payable>(true);
                if (payments.Length == 0) return Reject();
                if (placement.Point.Item.Kind == "artifact")
                    foreach (var payable in payments) payable.forceBlockPayment = true;
            }
            Stage = "preflight";
            if (!CheckInstances(false) || !survey.SameAs(ActiveIslandSurvey.Read(active, sample, bounds)) ||
                !Current() || required.Any(a => a.Status != 1)) return Reject();
            Stage = "activation";
            // The staging node has no native save identity. Persistent caches the
            // hierarchy on enable, so attach to the real Level before the first Awake.
            foreach (var instance in instances.Values)
            {
                instance.SetActive(false);
                instance.transform.SetParent(active.transform, false);
            }
            if (root.transform.childCount != 0 || !Current()) return Reject();
            Object.Destroy(root);
            root = null;
            foreach (var instance in instances.Values) instance.SetActive(true);
            if (!CheckInstances(true) || !Current()) return Reject();
            Summary += $" island={voyage.Current} sites={placements.Length} artifactPaymentBlocked=true";
            frame = Time.frameCount;
            return false;
        }
        catch (Exception) { return Reject(); }
        finally { busy = false; }
    }

    private static bool ValidChild(GameObject source, GameObject child) =>
        child != null && !child.scene.IsValid() && child.activeSelf && child.transform.parent != null &&
        child.transform.parent.name == "GameLayer" && child.transform.parent.parent == source.transform &&
        child.transform.parent.localPosition == Vector3.zero && child.transform.parent.localRotation == Quaternion.identity &&
        child.transform.parent.localScale == Vector3.one && child.transform.localScale == Vector3.one &&
        child.transform.localRotation == Quaternion.identity && child.GetComponent<Persistent>() != null;

    internal static Persistent FirstIslandTemplate(bool hammer)
    {
        var block = LevelBlockReader.FirstIslandArtifact(hammer);
        var child = Feature(block, hammer ? "extras.thor" : "extras.ra");
        if (!ValidChild(block, child) || child.GetComponentsInChildren<Payable>(true).Length == 0)
            throw new InvalidDataException();
        var template = child.GetComponents<Persistent>().Single();
        if (template.mode != PersistMode.CreateObject || !template.persistObject ||
            string.IsNullOrWhiteSpace(template.path)) throw new InvalidDataException();
        return template;
    }

    // Never activate the LevelBlock, its tiles, grass or forced tree placement over existing terrain.
    private static GameObject Feature(GameObject source, string id)
    {
#if RA_SITE_DRILL
        if (id == Plan.Altar)
        {
            var project = source.GetComponentsInChildren<PlayerCargoCollectionProject>(true).Single();
            if (project._quesTarget != QuestType.FreeRa || project._collectors.Count != 3 ||
                project.GetComponent<PersistentMultiRouter>() == null || project.GetComponent<RaSiteUpdateLandData>() == null ||
                project.GetComponent<Persistent>() == null || project._completeQuest ||
                project.GetComponentsInChildren<Payable>(true).Length != 4) throw new InvalidDataException();
            var reward = project.GetComponentsInChildren<ItemOfPowerReward>(true).Single();
            var trigger = project.GetComponentsInChildren<QuestStepTrigger>(true).Single();
            if (reward._rewardType != ItemOfPower.ItemType.StaffOfRa || reward._collected ||
                reward.gameObject.activeSelf || trigger._questTarget != QuestType.FreeRa ||
                trigger.gameObject.activeSelf || !trigger._completesQuest ||
                project.GetComponent<TimeWindowPlacementActivator>()?._placementSource != project)
                throw new InvalidDataException();
            for (int i = 0; i < 3; i++)
            {
                var slot = project._collectors[i];
                if (!slot.transform.IsChildOf(project.transform) ||
                    slot.GetComponent<PersistentId>()?._persistentId != i + 1 ||
                    slot._expectedCargo?._cargoType != (i < 2 ? CargoType.MirrorOfRa : CargoType.StatueOfRa) ||
                    slot._payable == null || slot._payable.gameObject != slot.gameObject)
                    throw new InvalidDataException();
            }
            return project.gameObject;
        }
        if (id is Plan.Mirror or Plan.Statue)
        {
            var cargo = source.GetComponentsInChildren<PlayerCargo>(true).Single();
            if (cargo._cargoData?._cargoType != (id == Plan.Mirror ? CargoType.MirrorOfRa : CargoType.StatueOfRa) ||
                cargo.GetComponent<Persistent>() == null || cargo.GetComponent<PayableComponent>() == null ||
                cargo.GetComponentsInChildren<Payable>(true).Length != 1) throw new InvalidDataException();
            return cargo.gameObject;
        }
#endif
        if (id is "extras.cat-cart" or "extras.day-night" or "extras.sleipnir" or "extras.cerberus" or "extras.fire")
        {
            if (source.GetComponent<LevelBlock>() != null) return PrimaryBlockReader.Resolve(source, id).gameObject;
            if (source.GetComponent<Persistent>() == null) throw new InvalidDataException();
            if (id == "extras.fire")
                return source.GetComponent<Cabin>()?.hermitType == Hermit.HermitType.Fire ? source : throw new InvalidDataException();
            return MatchesMount(source.GetComponent<SteedSpawn>(), id) ? source : throw new InvalidDataException();
        }
        var target = PrimaryBlockReader.Target(source, id);
        return id switch {
            "extras.gebel" or "extras.alfred" or "extras.zangetsu" => target.gameObject,
            "extras.thor" => target.GetComponentInParent<ThorPuzzleController>(true).gameObject,
            "extras.heimdall" => target.GetComponentInParent<HeimdallPuzzleController>(true).gameObject,
            "extras.hel" => target.gameObject,
            "extras.ra" or "extras.anubis" when target.GetComponent<PayableComponent>() != null => target.gameObject,
            _ => throw new InvalidDataException()
        };
    }

    private static bool MatchesMount(SteedSpawn spawn, string id) =>
        spawn != null && spawn.steeds is { Length: 1 } && spawn.steeds[0] != null &&
        spawn.steeds[0].steedType == (id switch {
            "extras.cat-cart" => SteedType.CatCart, "extras.day-night" => SteedType.DayNight,
            "extras.sleipnir" => SteedType.Sleipnir, "extras.cerberus" => SteedType.Cerberus,
            _ => throw new InvalidDataException()
        });

    private bool Unique(bool active)
    {
#if RA_SITE_DRILL
        if (plan!.FreeRa)
        {
            T[] Here<T>() where T : Component =>
                Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(c => c.gameObject.scene.handle == scene).ToArray();
            var projects = Here<PlayerCargoCollectionProject>().Where(c => c._quesTarget == QuestType.FreeRa).ToArray();
            var cargo = Here<PlayerCargo>().Where(c => c._cargoData?._cargoType is
                CargoType.MirrorOfRa or CargoType.StatueOfRa).ToArray();
            var rewards = Here<ItemOfPowerReward>().Where(c =>
                c._rewardType == ItemOfPower.ItemType.StaffOfRa).ToArray();
            var triggers = Here<QuestStepTrigger>().Where(t => t._questTarget == QuestType.FreeRa).ToArray();
            var slots = Here<PlayerCargoCollector>().Where(c => c._expectedCargo?._cargoType is
                CargoType.MirrorOfRa or CargoType.StatueOfRa).ToArray();
            if (projects.Length != (active ? 1 : 0) || cargo.Length != (active ? 3 : 0) ||
                rewards.Length != (active ? 1 : 0) || triggers.Length != (active ? 1 : 0) ||
                slots.Length != (active ? 3 : 0)) return false;
            if (active)
            {
                var altar = instances[plan.Key(plan.Layout.Points.Single(p => p.Item.Id == Plan.Altar))];
                if (projects[0].gameObject != altar || !rewards[0].transform.IsChildOf(altar.transform) ||
                    !triggers[0].transform.IsChildOf(altar.transform) || rewards[0].gameObject.activeSelf ||
                    triggers[0].gameObject.activeSelf || cargo.Select(c => c.gameObject.Pointer).Distinct().Count() != 3 ||
                    !slots.Select(s => s.Pointer).ToHashSet().SetEquals(
                        Enumerable.Range(0, 3).Select(i => projects[0]._collectors[i].Pointer)))
                    return false;
                foreach (var point in plan.Layout.Points.Where(p => p.Item.Id is Plan.Mirror or Plan.Statue))
                {
                    var expected = instances[plan.Key(point)];
                    var actual = cargo.Single(c => c.gameObject == expected);
                    int slot = point.Item.Id == Plan.Mirror ? 0 : 2;
                    if (actual._cargoData != projects[0]._collectors[slot]._expectedCargo) return false;
                }
            }
        }
#endif
        bool Check<T>(string id, Func<T, bool>? match = null) where T : Component
        {
            var point = plan!.Layout.Points.SingleOrDefault(p => p.Item.Id == id);
            if (point == null) return true;
            var found = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(c => c.gameObject.scene.handle == scene && (match == null || match(c))).ToArray();
            return active ? found.Length == 1 && found[0].gameObject == instances[plan.Key(point)] : found.Length == 0;
        }
        foreach (var point in plan!.Layout.Points)
        {
            var id = point.Item.Id;
            if (point.Item.Kind == "mount" && !Check<SteedSpawn>(id, s => MatchesMount(s, id))) return false;
            if (point.Item.Kind == "ruler" && !Check<UnlockNewRulerStatue>(id)) return false;
        }
        return Check<Cabin>("extras.fire", h => h.hermitType == Hermit.HermitType.Fire) &&
            Check<ThorPuzzleController>("extras.thor") && Check<HeimdallPuzzleController>("extras.heimdall") &&
            Check<HelPuzzleController>("extras.hel") &&
            Check<ItemOfPowerReward>("extras.ra", r => r._rewardType == ItemOfPower.ItemType.StaffOfRa) &&
            Check<ItemOfPowerReward>("extras.anubis", r => r._rewardType == ItemOfPower.ItemType.FlailOfAnubus);
    }

    private bool CheckInstances(bool active)
    {
        if (level == null || instances.Count != placements.Length) return false;
        if (!active && (root == null || root.transform.localPosition != Vector3.zero ||
            root.transform.localScale != Vector3.one || root.transform.localRotation != Quaternion.identity ||
            root.transform.parent != level.transform || root.transform.childCount != placements.Length)) return false;
        var parent = active ? level.transform : root!.transform;
        foreach (var placement in placements)
        {
            var instance = instances[plan!.Key(placement.Point)];
            if (instance == null || instance.scene.handle != scene || instance.activeInHierarchy != active ||
                instance.transform.parent != parent || instance.transform.localPosition.x != placement.Anchor ||
                Feature(instance, placement.Point.Item.Id) != instance) return false;
            var payments = instance.GetComponentsInChildren<Payable>(true);
            if (payments.Length == 0 || placement.Point.Item.Kind == "artifact" && payments.Any(p => !p.forceBlockPayment)) return false;
            if (active) continue;
            var size = LevelBlockReader.ReadGeometry(instance, parent);
            if (size == null || !FiveIslandArtifactsPlan.Contains(placement.Bounds, size)) return false;
        }
        return !active || Unique(true);
    }

    private bool Reject()
    {
        Failed = true;
        Dispose();
        return false;
    }

    public void Dispose()
    {
        if (disposed) return;
        if (thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException();
        disposed = true;
        Ready = false;
        foreach (var instance in instances.Values)
        {
            if (instance == null || root != null && instance.transform.parent == root.transform) continue;
            try { instance.SetActive(false); }
            finally { Object.Destroy(instance); }
        }
        if (root != null)
        {
            try { root.SetActive(false); }
            finally { Object.Destroy(root); }
        }
        instances.Clear();
        root = null;
    }
}
