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
    // Supply a fresh sample (or null on failure) to LevelWindow.Tick on the main thread.
    internal static bool TrySampleActive(Level? level, out LevelWindow.Sample sample) =>
        TryCaptureActive(level, out sample, out _);

    // The caller owns the stable-window and campaign checks. Recheck the entire observation,
    // not just the clipped span: a replaced collider or changed raw edge can give the same span.
    internal static bool TryReadActive(Level? level, LevelWindow.Sample expected, out B.Span local)
    {
        local = default;
        if (!TryCaptureActive(level, out var current, out var span) || current != expected) return false;
        local = span;
        return true;
    }

    private static bool TryCaptureActive(Level? level, out LevelWindow.Sample sample, out B.Span local)
    {
        sample = default;
        local = default;
        try
        {
            if (level == null || !level.isActiveAndEnabled || Level.isGenerating || IslandSaveData.poppingObjectsToScene ||
                IslandSaveData.isSavingGame || IslandSaveData._currentlySavingIsland != null) return false;
            var managers = Managers._Inst;
            var scene = level.gameObject.scene;
            if (managers == null || managers._level != level || !scene.IsValid() || !scene.isLoaded || scene.handle == 0 ||
                SceneManager.GetActiveScene().handle != scene.handle) return false;

            // Read the existing backing field, never ask the game to initialize a missing collider.
            var ground = level._groundCollider;
            if (ground == null || !ground.enabled || ground.isTrigger || !ground.gameObject.activeInHierarchy ||
                ground.gameObject.scene.handle != scene.handle || ground.gameObject != level.ground) return false;
            if (!TryFrame(level.transform, out var frame) || !TryFrame(ground.transform, out _)) return false;

            int registered = IslandSaveData.registeredPersistents?.Count ?? -1;
            int ids = IslandSaveData.idsByObject?.Count ?? -1;
            int objects = IslandSaveData.objectsByID?.Count ?? -1;
            int levelId = level.GetInstanceID(), groundId = ground.GetInstanceID();
            if (registered <= 0 || ids < 0 || ids != objects || levelId == 0 || groundId == 0) return false;

            var bounds = ground.bounds;
            var edges = level._levelEdges;
            var observed = new LevelWindow.Sample(scene.handle, levelId, groundId, registered, ids, objects,
                frame.Origin, frame.Scale, level.levelWidth, bounds.min.x, bounds.max.x, edges.min, edges.max);
            if (!frame.TryEdges(new(observed.Min, observed.Max), observed.Width, new(observed.Left, observed.Right),
                B.EdgeSpace.Unknown, out local)) return false;
            sample = observed;
            return true;
        }
        catch (Exception) { return false; } // Unavailable or destroyed native objects invalidate this tick.
    }
#endif
}
