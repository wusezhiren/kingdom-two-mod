using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Reader = KingdomThreeIslands.Adapters.LevelTerrainReader;

internal static class TerrainTests
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception($"Terrain: {label}");
    }

    internal static void Run(FiveIslandVoyage start)
    {
        const B.EdgeSpace unknown = B.EdgeSpace.Unknown;
        var identity = new B.Frame(0, 1);
        var ground = new B.Span(-250, 220);
        Check(identity.TryEdges(ground, 400, new(-178, 191), unknown, out var edges) &&
            edges == new B.Span(-178, 191), "identity, both native edges constrain the result");
        Check(new B.Frame(-35, .5f).TryEdges(new(-128, 65), 400, new(-250, 215), unknown, out edges) &&
            edges == new B.Span(-186, 200), "scale below one and negative origin");
        Check(!new B.Frame(700, 1).TryEdges(new(500, 900), 400, ground, unknown, out _) &&
            !new B.Frame(700, 1).TryEdges(new(500, 900), 400, new(500, 900), unknown, out _),
            "a single valid interpretation is insufficient");
        Check(!new B.Frame(0, MathF.BitIncrement(1)).TryEdges(ground, 400, new(-200, 200), unknown, out _),
            "even a one-ULP scale change can make the clipped edges ambiguous");
        Check(!new B.Frame(0, .5f).TryEdges(ground, 400, new(float.MinValue, float.MaxValue), unknown, out _),
            "overflowing conversion cannot be hidden by clipping");
        Check(!identity.TryEdges(ground, 400, ground, (B.EdgeSpace)99, out _), "invalid space is not unknown");

        var level = new Level();
        Managers._Inst = new() { _level = level };
        var window = new LevelWindow();
        window.Event("loaded-new");
        Check(Reader.TrySampleActive(level, out var sample) &&
            sample == new LevelWindow.Sample(11, 23, 47, 2, 1, 1, 80, 2, 400, -280, 530, -310, 500) &&
            window.Tick(10, sample) == LevelWindow.Phase.Sampling, "raw level window inputs");
        Check(Reader.TrySampleActive(level, out var next) && window.Tick(11, next) == LevelWindow.Phase.StableNew,
            "consecutive observations");
        Check(Reader.TryReadActive(level, next, out var local) && local == new B.Span(-180, 200),
            "different edge projections agree after ground and width clipping");

        // Put a world obstacle on each side of the translated camp, then check the actual planned footprints.
        var frame = new B.Frame(sample.Origin, sample.Scale);
        var obstacles = new[] { frame.ToLocal(new(-8, 30)), frame.ToLocal(new(124, 160)) };
        var layout = FiveIslandLayout.Generate(start, 1);
        var sites = layout.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.Pending(-6, 12));
        Check(B.TryPlan(layout, local, 0, obstacles, sites, out var plan) && plan.Length == 10 &&
            plan.Where(p => p.Point.X < 0).Max(p => p.Bounds.Right) == -44.5f &&
            plan.Where(p => p.Point.X > 0).Min(p => p.Bounds.Left) == 40.5f &&
            plan.All(p => p.Bounds.Left >= -164 && p.Bounds.Right <= 184), "usable local footprints");

        foreach (var stale in new[] { sample with { Scene = 12 }, sample with { Level = 24 }, sample with { Ground = 48 },
            sample with { Registered = 3 }, sample with { Ids = 2, Objects = 2 }, sample with { Origin = 81 },
            sample with { Scale = 1 }, sample with { Width = 399 }, sample with { Min = -281 }, sample with { Max = 529 },
            sample with { Left = -311 }, sample with { Right = 501 } })
            Check(!Reader.TryReadActive(level, stale, out var staleSpan) && staleSpan == default, "stale snapshot");

        void Reject(string reason)
        {
            Check(!Reader.TrySampleActive(level, out var value) && value == default &&
                !Reader.TryReadActive(level, sample, out var span) && span == default, reason);
        }
        level._levelEdges = (-310, 479); // right edge: 200 vs 199.5
        Reject("one ambiguous shore");
        Check(!Reader.TryRead(level, 11, B.EdgeSpace.Level, out _), "fixture cannot bypass active ambiguity");
        LevelWindow.Phase Tick(int n) => window.Tick(n, Reader.TrySampleActive(level, out var data) ? data : null);
        Check(Tick(12) == LevelWindow.Phase.Waiting, "ambiguity interrupts stability");
        level._levelEdges = (-310, 500);
        Check(Tick(13) == LevelWindow.Phase.Sampling && Tick(14) == LevelWindow.Phase.StableNew,
            "recovery requires two fresh frames");
        level._levelEdges = (0, 0);
        Reject("unset native edges cannot authorize active placement");
        Check(Reader.TrySampleSurvey(level, out var survey, out var issue) && issue == Reader.Issue.None &&
            survey.SurveyOnly && survey.Left == 0 && survey.Right == 0 &&
            !Reader.TryReadActive(level, survey, out _) &&
            Reader.TryReadSurvey(level, survey, out var physical) && physical == new B.Span(-180, 200),
            "survey distinguishes the physical ground from native boundaries");
        var legacy = new LevelWindow();
        legacy.Event("pop-ok");
        legacy.Event("loaded-save");
        Check(legacy.Tick(1, survey) == LevelWindow.Phase.Sampling &&
            legacy.Tick(2, survey) == LevelWindow.Phase.StableRestore &&
            legacy.Tick(3, survey with { SurveyOnly = false }) == LevelWindow.Phase.Waiting &&
            legacy.Tick(4, survey with { Right = 1 }) == LevelWindow.Phase.Waiting, "isolated physical sample");
        foreach (var bad in new[] { (3, 3), (1, -1), (-310, 479) })
        {
            level._levelEdges = bad;
            Check(!Reader.TrySampleSurvey(level, out _, out _) && !Reader.TryReadSurvey(level, survey, out _),
                "survey cannot bypass invalid or ambiguous native edges");
        }
        level._levelEdges = (-315, 505);
        Check(!Reader.TryReadSurvey(level, survey, out _), "native edges appeared during physical survey");
        Check(Tick(15) == LevelWindow.Phase.Sampling && !Reader.TryReadActive(level, sample, out _),
            "changed raw edges invalidate the window despite identical final geometry");
        level._levelEdges = (-310, 500);
        level.levelWidth = 99;
        Reject("insufficient width");
        level.levelWidth = 400;
        var floor = level._groundCollider;
        level._groundCollider = null!;
        Reject("empty collider cache and no existing ground collider");
        level.ground.colliders = [floor, new(49)];
        Reject("ambiguous uncached colliders");
        level.ground.colliders = [floor];
        Check(Reader.TrySampleActive(level, out var uncached) && uncached == sample && level._groundCollider == null,
            "unique existing ground collider without initializing the cache");
        level._groundCollider = floor;
        floor.bounds = ((81, -1), (530, 0));
        Reject("ground misses the level origin");
        floor.bounds = ((-280, -1), (530, 0));
        foreach (var bad in new[] { new Matrix4x4(80, 2, m01: .1f), new(80, 2, m02: .1f), new(80, 2, m10: .1f),
            new(80, 2, m20: .1f), new(80, -1), new(80, 0), new(float.NaN, 1), new(0, float.PositiveInfinity) })
        {
            level.transform.localToWorldMatrix = bad;
            Reject("invalid level projection");
            level.transform.localToWorldMatrix = new(80, 2);
            floor.transform.localToWorldMatrix = bad;
            Reject("invalid ground projection");
            floor.transform.localToWorldMatrix = new(0, 1);
        }
        Level.isGenerating = true;
        Reject("generating");
        Level.isGenerating = false;
        IslandSaveData.poppingObjectsToScene = true;
        Reject("popping");
        IslandSaveData.poppingObjectsToScene = false;
        IslandSaveData.isSavingGame = true;
        Reject("saving");
        IslandSaveData.isSavingGame = false;
        IslandSaveData._currentlySavingIsland = new();
        Reject("island save still in progress");
        IslandSaveData._currentlySavingIsland = null;
        IslandSaveData.idsByObject.Add(2);
        Reject("registry mismatch");
        IslandSaveData.idsByObject.Remove(2);
        Managers._Inst._level = new Level();
        Reject("another managed level");
        Managers._Inst._level = level;
        floor.isTrigger = true;
        Reject("trigger cannot supply active terrain");
        floor.isTrigger = false;
        floor.enabled = false;
        Reject("disabled ground");
        floor.enabled = true;
        floor.gameObject.activeInHierarchy = false;
        Reject("inactive ground");
        floor.gameObject.activeInHierarchy = true;
        floor.gameObject.scene = new(12);
        Reject("foreign ground");
        floor.gameObject.scene = level.gameObject.scene;
        level.ground = new();
        Reject("stale ground binding");
        level.ground = floor.gameObject;
        level._groundCollider = new(48);
        level.ground = level._groundCollider.gameObject;
        Check(Reader.TrySampleActive(level, out var replaced) && replaced.Ground == 48 &&
            !Reader.TryReadActive(level, sample, out _), "identical bounds, different native ground");
        level._groundCollider = floor;
        level.ground = floor.gameObject;
        Check(Reader.TryReadActive(level, sample, out _), "valid after resetting all inputs");
        level.gameObject.activeInHierarchy = false;
        Reject("inactive level");
        level.gameObject.activeInHierarchy = true;
        SceneManager.Active = new(12);
        Reject("inactive scene");
        level.gameObject.activeInHierarchy = false;
        floor.isTrigger = true;
        Check(Reader.TryRead(level, 11, B.EdgeSpace.Level, out var fixture) && fixture == local &&
            !Reader.TryRead(level, 11, unknown, out _), "inactive trigger fixture with explicit coordinates");
        SceneManager.Active = level.gameObject.scene;
        Managers._Inst = null;
        Console.WriteLine("PASS: terrain projection, edge-space agreement, active window revalidation and inactive fixture");
    }
}
