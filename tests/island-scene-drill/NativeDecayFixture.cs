#if DECAY_DRILL_ONLY
using System.Text.Json;
using HarmonyLib;
using Il2CppInterop.Runtime;
using KingdomThreeIslands.Presenters;
using UnityEngine;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Tier = KingdomThreeIslands.Models.FiveIslandVoyage.LighthouseTier;
using DecayGroup = IslandSaveData.DecayHint;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    // GetSecuredIsland may initialize a campaign field. Resolve only the synchronous test call
    // against a detached campaign, never replace GlobalSaveData._loaded or its campaigns.
    [ThreadStatic] private static CampaignSaveData? decayCampaign;
    [ThreadStatic] private static int lookups;

    private static bool ResolveDecayCampaign(ref CampaignSaveData __result)
    {
        if (decayCampaign == null) return true;
        __result = decayCampaign;
        lookups++;
        return false;
    }

    private sealed record Template(string Path, DecayGroup Group, int Resistance, string Replacement)
    {
        internal static Template Load(string name, DecayGroup group, Tier tier = Tier.None)
        {
            var path = "Prefabs/Buildings and Interactive/" + name;
            var root = Resources.Load<GameObject>(path);
            if (root == null || root.scene.IsValid()) throw new InvalidDataException();
            var obj = root.GetComponent<Persistent>();
            if (obj == null || obj.decayHint != group || obj.decayResistanceDays <= 0 ||
                tier != Tier.None && root.GetComponent<Lighthouse>()?.techAge != (TechnologyAge)tier)
                throw new InvalidDataException();
            var replacement = obj.decayedVersion;
            if (replacement != null && string.IsNullOrEmpty(replacement.path)) throw new InvalidDataException();
            return new(path, group, obj.decayResistanceDays, replacement == null ? "" : replacement.path);
        }

        internal object Record(float x) => new {
            name = Group.ToString(), uniqueID = $"fixture-{Group}", prefabPath = Path,
            decayHint = (int)Group, decayResistanceDays = Resistance,
            decayedVersionPrefabPath = Replacement, localPosition = new { x, y = 0, z = 0 }
        };
    }

    private void CheckNativeDecay()
    {
        stage = "decay-wall";
        var wall = Template.Load("Wall5", DecayGroup.Wall);
        var tiers = new[] { Tier.Wood, Tier.Stone, Tier.Iron };
        var towers = new Dictionary<Tier, Template>();
        foreach (var tier in tiers)
        {
            stage = "decay-template-" + tier;
            var tower = Template.Load("Lighthouse_" + tier, DecayGroup.Lighthouse, tier);
            towers.Add(tier, tower);
            log.LogInfo($"Decay template tier={tier} resistance={tower.Resistance} wall={wall.Resistance} replacement={tower.Replacement.Length > 0}");
        }
        stage = "decay-scope";
        if (decayCampaign != null || Level.isGenerating || IslandSaveData.poppingObjectsToScene) throw new InvalidOperationException();
        var hooks = new Harmony("com.kingdom.threeislands.test.decay");
        int checks = 0;
        try
        {
            hooks.Patch(AccessTools.DeclaredPropertyGetter(typeof(CampaignSaveData), nameof(CampaignSaveData.current)),
                prefix: new HarmonyMethod(typeof(IslandSceneDrill), nameof(ResolveDecayCampaign)));
            foreach (var tier in tiers)
            {
                var tower = towers[tier];
                var game = V.Start(fixtureOwner, 1, new(V.Technology.Wood, fixtureOwner.CursedBaseline))
                    .ObserveLighthouse(fixtureOwner, 1, tier)
                    .SailAt(fixtureOwner, 1, 2, true, V.Outcome.Arrived, 10, 10, out _);
                var reduction = DecayConfiguration.GetLandReduction(0);
                double boundary = reduction + tower.Resistance;
                foreach (var (days, walls, cleared) in new[] {
                    (0d, false, false), (20d, false, false), (boundary - .5, false, false),
                    (boundary, false, false), (boundary, true, false),
                    (boundary + wall.Resistance + 1, true, false), (boundary + 100, false, true) })
                {
                    stage = $"decay-{tier}-{days}-{walls}-{cleared}";
                    var returned = game.SailAt(fixtureOwner, 2, 1, true, V.Outcome.Arrived, 10 + days, 10 + days, out var interval);
                    if (interval is not { } span || span.DaysAway != days) throw new InvalidDataException();
                    bool lost = RunDecay(span, tower, walls ? wall : null, cleared);
                    var restored = returned.ObserveLighthouse(fixtureOwner, 1, lost ? Tier.None : tier);
                    var row = FiveIslandRoutePreview.Project(V.Restore(fixtureOwner, restored.Capture()))[0];
                    if (!row.Torch || row.Lighthouse == lost || row.LighthouseLabel == "待确认") throw new InvalidDataException();
                    log.LogInfo(FormattableString.Invariant($"Decay result tier={tier} days={days} walls={walls} secured={cleared} lit={row.Lighthouse}"));
                    checks++;
                }
            }
        }
        finally { decayCampaign = null; hooks.UnpatchSelf(); }
        log.LogInfo($"Decay drill complete checks={checks} detached=true");
    }

    private bool RunDecay(V.ReturnInterval span, Template tower, Template? wall, bool secured)
    {
        int land = span.Island - 1;
        var island = JsonUtility.FromJson(JsonSerializer.Serialize(new {
            land, lastPlayedTimeDays = span.LastPlayedDay,
            objects = wall == null ? new[] { tower.Record(140) } : new[] { tower.Record(140), wall.Record(30) }
        }), Il2CppType.Of<IslandSaveData>()).Cast<IslandSaveData>();
        var campaign = JsonUtility.FromJson("{}", Il2CppType.Of<CampaignSaveData>()).Cast<CampaignSaveData>();
        campaign.currentLand = land;
        campaign.playTimeDays = span.ArrivalDay;
        campaign.securedIslands = Enumerable.Range(0, V.Count).Select(i => i == land && secured).ToArray();
        if (campaign.overrideDecayProps || campaign.GetSecuredIsland(land) != secured || island.land != land ||
            island.objects.Count != (wall == null ? 1 : 2)) throw new InvalidDataException();
        var obj = island.objects[0];
        if (obj.decayHint != tower.Group || obj.decayResistanceDays != tower.Resistance || obj.daysOfDecay != 0 ||
            obj.prefabPath != tower.Path || obj.decayedVersionPrefabPath != tower.Replacement) throw new InvalidDataException();
        var data = obj.Cast<IslandSaveData.IDecayableData>();
        bool active;
        lookups = 0;
        try
        {
            decayCampaign = campaign;
            if (CampaignSaveData.current?.Pointer != campaign.Pointer || lookups != 1) throw new InvalidOperationException();
            active = IslandSaveData.DistributeDecay<IslandSaveData.ObjectData>(island.lastPlayedTimeDays,
                campaign.playTimeDays, land, island.objects, null, forceEnable: false, incrementStats: false);
        }
        finally { decayCampaign = null; }
        if (lookups < 2 || !double.IsFinite(obj.daysOfDecay)) throw new InvalidDataException();
        bool removed = IslandSaveData.ApplyDecay(data);
        bool changed = obj.prefabPath != tower.Path;
        if (changed && (tower.Replacement.Length == 0 || obj.prefabPath != tower.Replacement)) throw new InvalidDataException();
        log.LogInfo(FormattableString.Invariant($"Decay native active={active} applied={obj.daysOfDecay} removed={removed} replaced={changed}"));
        return removed || changed;
    }
}
#endif
