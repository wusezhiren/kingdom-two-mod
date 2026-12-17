#if AUTO_SCENE_DRILL
using Il2CppInterop.Runtime;
using UnityEngine;
using System.Text.Json;
using System.Text.Json.Nodes;
using KingdomThreeIslands.Presenters;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Tier = KingdomThreeIslands.Models.FiveIslandVoyage.LighthouseTier;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    // Explicit observations, not a lifespan formula. The host components stay inactive.
    private static readonly (int Island, double Day, double? Away, TechnologyAge Observed)[] Stops =
    {
        (1, 1, null, TechnologyAge.Wood), (2, 10, null, TechnologyAge.Stone),
        (1, 30, 20, TechnologyAge.None), (2, 31, 1, TechnologyAge.Stone),
        (1, 31, 0, TechnologyAge.None), (3, 32, null, TechnologyAge.Iron),
        (4, 33, null, TechnologyAge.None), (5, 34, null, TechnologyAge.None),
        (3, 52, 19, TechnologyAge.Iron)
    };
    private V.Context fixtureOwner = new(V.ModeId, Guid.NewGuid(), 1, 31, "scene-clock");
    private int second = 2;
    private (int Island, double Day, double? Away, TechnologyAge Observed) StopAt(int index)
    {
        var visit = Stops[index];
        if (second == 3 && visit.Island is 2 or 3) visit.Island = 5 - visit.Island;
        return visit;
    }
    private readonly Dictionary<int, (double lastPlayedTimeDays, TechnologyAge lighthouseTech)> departed = new();
    private V? fixture;
    private V.ReturnInterval? interval;
    private int stop;
    private bool done;

    internal void AbortFixture()
    {
        if (done) return;
        if (!failed) Fail(new InvalidOperationException());
        done = Close();
    }

    internal void RunFixture()
    {
        if (done) return;
        if (failed) { AbortFixture(); return; }
        try
        {
            if (stop == Stops.Length)
            {
                if (!Close()) return;
                if (streams.Count != V.Count) throw new InvalidDataException();
                log.LogInfo($"Timed route PASS second={second} stops={stop} streams={streams.Count} synthetic=true");
                streams.Clear();
                if (second == 2)
                {
                    second = 3;
                    fixtureOwner = fixtureOwner with { RunId = Guid.NewGuid() };
                    departed.Clear();
                    fixture = null;
                    interval = null;
                    stop = 0;
                    return;
                }
                done = true;
                log.LogInfo("Timed scene complete routes=2 stops=18 synthetic=true");
                return;
            }
            if (fixture == null)
            {
#if LEVEL_OBSERVATION
                if (second == 2) CheckIslandDestinations();
#endif
                CheckDetachedRoute();
#if TEMPLATE_DRILL_ONLY
                CheckClassicTemplates();
#endif
#if DECAY_DRILL_ONLY
                CheckNativeDecay();
#endif
#if MAP_DRILL_ONLY
                done = true;
                return;
#else
                fixture = V.Start(fixtureOwner, 1, new(V.Technology.Wood, fixtureOwner.CursedBaseline));
#endif
            }
            Tick(fixture, fixtureOwner);
            if (failed || stage != "ready" || current?.Current != fixture.Current) return;
            CheckScene();
            var (island, day, away, observation) = StopAt(stop);
            stage = "lighthouse";
            if (fixture.Current != island || fixture.At(island).AwaitingLighthouse != away.HasValue ||
                interval?.DaysAway != away || streams.Count != fixture.VisitedCount) throw new InvalidDataException();

            // A complete fixture inventory is known here; a missing live reference alone is not evidence of loss.
            Lighthouse? tower = null;
            if (observation != TechnologyAge.None)
            {
                tower = Root("KTI5-Lighthouse").AddComponent<Lighthouse>();
                tower.techAge = observation;
                if (tower.gameObject.scene.handle != scene.handle) throw new InvalidDataException();
            }
            var actual = tower == null ? TechnologyAge.None : tower.techAge;
            if (actual != observation) throw new InvalidDataException();
            fixture = fixture.ObserveLighthouse(fixtureOwner, island, (Tier)actual);
            var icon = FiveIslandRoutePreview.Project(fixture)[island - 1];
            if (!icon.Torch || icon.Lighthouse != (actual != TechnologyAge.None)) throw new InvalidDataException();
            log.LogInfo(FormattableString.Invariant($"Timed scene stop={stop} island={island} day={day} away={away} observed={actual} lit={icon.Lighthouse}"));
            if (++stop == Stops.Length) return;

            stage = "departure";
            var next = StopAt(stop);
            var data = Read(streams[island], island, boxes.Count);
            if (second == 3 && !away.HasValue)
                fixture = RetireSites(fixture, data);
            data.lastPlayedTimeDays = next.Day;
            var bytes = Encode(data);
            if (Read(bytes, island, data.objects.Count).lastPlayedTimeDays != next.Day) throw new InvalidDataException();
            streams[island] = bytes;
            departed[island] = (next.Day, actual);
            fixture = fixture.SailAt(fixtureOwner, island, next.Island, true, V.Outcome.Arrived,
                next.Day, next.Day, out interval);
            fixture = V.Restore(fixtureOwner, fixture.Capture());
            Unload();
        }
        catch (Exception ex) { Fail(ex); }
    }

    // Simulate confirmed events only for the alternate route. Never infer a removal from a missing object.
    private V RetireSites(V game, IslandSaveData data)
    {
        stage = "retire";
        int island = game.Current;
        var retired = new HashSet<string> { "core.chest:1" };
        if (V.OpenBonus(ref game, fixtureOwner, island) != (island switch { 1 or 2 => 3, 3 or 4 => 4, _ => 5 }) ||
            V.OpenBonus(ref game, fixtureOwner, island) != 0) throw new InvalidDataException();
        if (island > 1)
            foreach (var id in new[] { "core.portal:left:1", "core.portal:right:1" })
            {
                if (blocks[id].GetComponentsInChildren<Portal>(true).Single().type != Portal.Type.Regular)
                    throw new InvalidDataException();
                game = game.RecordPortalDestroyed(fixtureOwner, island, id);
                retired.Add(id);
            }
        for (int i = data.objects.Count - 1; i >= 0; i--)
            if (retired.Remove(data.objects[i].name)) data.objects.RemoveAt(i);
        if (retired.Count != 0 || game.At(island).ObjectiveMet) throw new InvalidDataException();
        log.LogInfo($"Timed retire island={island} removed={boxes.Count - data.objects.Count} synthetic=true");
        return game;
    }

    // Exercise Unity's actual serialized fields with detached records, even on builds without CreateScene.
    private void CheckDetachedRoute()
    {
        var game = V.Start(fixtureOwner, 1, new(V.Technology.Wood, fixtureOwner.CursedBaseline));
        // LandMapData is a non-blittable IL2CPP value type. Do not access the native list indexer.
        var map = new JsonArray();
        for (int n = 0; n < V.Count; n++)
            map.Add(new JsonObject { ["lastPlayedTimeDays"] = 0d, ["lighthouseTech"] = 0 });
        var records = new Dictionary<int, string>();
        V.ReturnInterval? arrival = null;
        int returns = 0;
        for (int i = 0; i < Stops.Length; i++)
        {
            stage = $"map-read-{i}";
            var (island, day, away, observed) = StopAt(i);
            int land = island - 1;
            if (game.Current != island || arrival?.DaysAway != away || map.Count != V.Count ||
                game.At(island).AwaitingLighthouse != away.HasValue) throw new InvalidDataException();
            if (arrival is { } span)
            {
                var prior = map[land]!;
                var data = JsonUtility.FromJson(records[land], Il2CppType.Of<IslandSaveData>()).Cast<IslandSaveData>();
                if (data.land != land || data.lastPlayedTimeDays != span.LastPlayedDay ||
                    prior["lastPlayedTimeDays"]!.GetValue<double>() != span.LastPlayedDay ||
                    game.At(island).LighthouseTech != (Tier)prior["lighthouseTech"]!.GetValue<int>() ||
                    FiveIslandRoutePreview.Project(game)[land].Lighthouse) throw new InvalidDataException();
                returns++;
            }
            // This is an explicit post-decay observation, not the result of running DistributeDecay.
            game = game.ObserveLighthouse(fixtureOwner, island, (Tier)observed);
            var icon = FiveIslandRoutePreview.Project(game)[land];
            if (!icon.Torch || icon.Lighthouse != (observed != TechnologyAge.None)) throw new InvalidDataException();
            log.LogInfo(FormattableString.Invariant($"Map drill stop={i} island={island} day={day} away={away} input={observed} lit={icon.Lighthouse}"));
            if (i + 1 == Stops.Length) break;
            stage = $"map-save-{i}";
            var next = StopAt(i + 1);
            map[land]!["lastPlayedTimeDays"] = next.Day;
            map[land]!["lighthouseTech"] = (int)observed;
            var detached = JsonUtility.FromJson(new JsonObject { ["landData"] = map }.ToJsonString(),
                Il2CppType.Of<CampaignSaveData.ReignInfo>()).Cast<CampaignSaveData.ReignInfo>();
            var read = JsonNode.Parse(JsonUtility.ToJson(detached, false))!.AsObject();
            var rows = read["landData"]!.AsArray();
            if (rows.Count != V.Count) throw new InvalidDataException();
            for (int n = 0; n < rows.Count; n++)
                if (rows[n]!["lighthouseTech"]!.GetValue<int>() != map[n]!["lighthouseTech"]!.GetValue<int>() ||
                    rows[n]!["lastPlayedTimeDays"]!.GetValue<double>() != map[n]!["lastPlayedTimeDays"]!.GetValue<double>())
                    throw new InvalidDataException();
            read.Remove("landData");
            map = rows;
            var islandData = JsonUtility.FromJson("{}", Il2CppType.Of<IslandSaveData>()).Cast<IslandSaveData>();
            islandData.land = land;
            islandData.lastPlayedTimeDays = next.Day;
            records[land] = JsonUtility.ToJson(islandData, false);
            game = game.SailAt(fixtureOwner, island, next.Island, true, V.Outcome.Arrived, next.Day, next.Day, out arrival);
            game = V.Restore(fixtureOwner, game.Capture());
        }
        if (returns != 4 || records.Count != V.Count) throw new InvalidDataException();
        log.LogInfo($"Map drill PASS stops={Stops.Length} returns={returns} synthetic=true");
    }

    private void CheckArrival(IslandSaveData data)
    {
        stage = "return-clock";
        var target = StopAt(stop);
        if (interval is not { } span || span.Island != target.Island || span.ArrivalDay != target.Day ||
            span.LastPlayedDay != data.lastPlayedTimeDays || span.DaysAway != target.Away ||
            !departed.TryGetValue(target.Island, out var map) || map.lastPlayedTimeDays != span.LastPlayedDay ||
            fixture!.At(target.Island).LighthouseTech != (Tier)map.lighthouseTech ||
            FiveIslandRoutePreview.Project(fixture)[target.Island - 1].Lighthouse) throw new InvalidDataException();
    }
}
#endif
