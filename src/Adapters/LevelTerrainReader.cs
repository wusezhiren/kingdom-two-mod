using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using UnityEngine;
#if LEVEL_OBSERVATION
using KingdomThreeIslands.Core;
using UnityEngine.SceneManagement;
#endif

namespace KingdomThreeIslands.Adapters;

// Build 27444405: isolate Level/Unity field access from layout and placement policy.
internal static class LevelTerrainReader
{
    private static bool TryFrame(Transform transform, out B.Frame frame)
    {
        var m = transform.localToWorldMatrix;
        frame = new(m.m03, m.m00);
        // No Y/Z contribution to world X, and local X must not tilt into world Y/Z.
        return frame.Valid && m.m01 == 0 && m.m02 == 0 && m.m10 == 0 && m.m20 == 0;
    }

    // Inactive, isolated fixture: the caller constructed the edges in a known space.
    internal static bool TryRead(Level level, int expectedScene, B.EdgeSpace space, out B.Span local)
    {
        local = default;
        if (level == null || level.gameObject.activeInHierarchy || Level.isGenerating ||
            space is not (B.EdgeSpace.Level or B.EdgeSpace.World)) return false;
        var scene = level.gameObject.scene;
        if (!scene.IsValid() || !scene.isLoaded || scene.handle != expectedScene) return false;
        var ground = level.GroundCollider;
        var edges = level._levelEdges;
        if (ground == null || ground.gameObject.scene.handle != expectedScene || edges.min >= edges.max) return false;
        if (!TryFrame(level.transform, out var frame)) return false;
        var bounds = ground.bounds;
        return frame.TryEdges(new(bounds.min.x, bounds.max.x), level.levelWidth, new(edges.min, edges.max), space, out local);
    }

#if LEVEL_OBSERVATION
    internal enum Issue
    {
        None, Busy, Scene, MissingGround, DisabledGround, Trigger, GroundBinding, Projection,
        Registry, Width, Bounds, Edges, Ambiguous, Unavailable
    }

    // Supply a fresh sample (or null on failure) to LevelWindow.Tick on the main thread.
    internal static bool TrySampleActive(Level? level, out LevelWindow.Sample sample) =>
        TrySampleActive(level, out sample, out _);

    internal static bool TrySampleActive(Level? level, out LevelWindow.Sample sample, out Issue issue) =>
        TryCaptureActive(level, false, out sample, out _, out issue);

    // 旧档可能不提供原生边界。仅试排可观测物理地面，不能作为投放许可。
    internal static bool TrySampleSurvey(Level? level, out LevelWindow.Sample sample, out Issue issue) =>
        TryCaptureActive(level, true, out sample, out _, out issue);

    internal static bool TryReadSurvey(Level? level, LevelWindow.Sample expected, out B.Span local)
    {
        local = default;
        if (!expected.SurveyOnly) return TryReadActive(level, expected, out local);
        if (!TryCaptureActive(level, true, out var current, out var span, out _) || current != expected) return false;
        local = span;
        return true;
    }

    // The caller owns the stable-window and campaign checks. Recheck the entire observation,
    // not just the clipped span: a replaced collider or changed raw edge can give the same span.
    internal static bool TryReadActive(Level? level, LevelWindow.Sample expected, out B.Span local)
    {
        local = default;
        if (expected.SurveyOnly || !TryCaptureActive(level, false, out var current, out var span, out _) ||
            current != expected) return false;
        local = span;
        return true;
    }

    private static bool TryCaptureActive(Level? level, bool survey, out LevelWindow.Sample sample, out B.Span local, out Issue issue)
    {
        sample = default;
        local = default;
        try
        {
            issue = Issue.Busy;
            if (level == null || !level.isActiveAndEnabled || Level.isGenerating || IslandSaveData.poppingObjectsToScene ||
                IslandSaveData.isSavingGame || IslandSaveData._currentlySavingIsland != null) return false;
            issue = Issue.Scene;
            var managers = Managers._Inst;
            var scene = level.gameObject.scene;
            if (managers == null || managers._level != level || !scene.IsValid() || !scene.isLoaded || scene.handle == 0 ||
                SceneManager.GetActiveScene().handle != scene.handle) return false;

            // 只读已存在的碰撞体，不调用可能初始化缓存的 GroundCollider。
            issue = Issue.MissingGround;
            var ground = level._groundCollider;
            if (ground == null && level.ground != null)
            {
                var existing = level.ground.GetComponents<BoxCollider2D>();
                if (existing.Length != 1) return false;
                ground = existing[0];
            }
            if (ground == null) return false;
            issue = Issue.DisabledGround;
            if (!ground.enabled || !ground.gameObject.activeInHierarchy) return false;
            issue = Issue.Trigger;
            if (ground.isTrigger) return false;
            issue = Issue.GroundBinding;
            if (ground.gameObject.scene.handle != scene.handle || ground.gameObject != level.ground) return false;
            issue = Issue.Projection;
            if (!TryFrame(level.transform, out var frame) || !TryFrame(ground.transform, out _)) return false;

            issue = Issue.Registry;
            int registered = IslandSaveData.registeredPersistents?.Count ?? -1;
            int ids = IslandSaveData.idsByObject?.Count ?? -1;
            int objects = IslandSaveData.objectsByID?.Count ?? -1;
            int levelId = level.GetInstanceID(), groundId = ground.GetInstanceID();
            if (registered <= 0 || ids < 0 || ids != objects || levelId == 0 || groundId == 0) return false;

            var bounds = ground.bounds;
            var edges = level._levelEdges;
            var observed = new LevelWindow.Sample(scene.handle, levelId, groundId, registered, ids, objects,
                frame.Origin, frame.Scale, level.levelWidth, bounds.min.x, bounds.max.x, edges.min, edges.max);
            issue = Issue.Width;
            if (!float.IsFinite(observed.Width) || observed.Width < 100) return false;
            issue = Issue.Bounds;
            var span = new B.Span(observed.Min, observed.Max);
            if (!span.Valid) return false;
            issue = Issue.Edges;
            var limits = new B.Span(observed.Left, observed.Right);
            var space = B.EdgeSpace.Unknown;
            if (survey && limits == default)
            {
                observed = observed with { SurveyOnly = true };
                limits = new B.Span(-observed.Width / 2, observed.Width / 2);
                space = B.EdgeSpace.Level;
            }
            if (!limits.Valid) return false;
            issue = Issue.Ambiguous;
            if (!frame.TryEdges(span, observed.Width, limits, space, out local)) return false;
            issue = Issue.None;
            sample = observed;
            return true;
        }
        catch (Exception) { issue = Issue.Unavailable; return false; }
    }
#endif
}
