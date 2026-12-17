using B = KingdomThreeIslands.Campaigns.PlacementPlanner;

namespace KingdomThreeIslands.Adapters;

// Build 27444405: isolate Level/Unity field access from layout and placement policy.
internal static class LevelTerrainReader
{
    internal static bool TryRead(Level level, int expectedScene, B.EdgeSpace space, out B.Span local)
    {
        local = default;
        if (level == null || Level.isGenerating) return false;
        var scene = level.gameObject.scene;
        if (!scene.IsValid() || !scene.isLoaded || scene.handle != expectedScene) return false;
        var ground = level.GroundCollider;
        var edges = level._levelEdges;
        if (ground == null || ground.gameObject.scene.handle != expectedScene || edges.min >= edges.max) return false;
        var matrix = level.transform.localToWorldMatrix;
        if (matrix.m01 != 0 || matrix.m02 != 0) return false;
        var frame = new B.Frame(matrix.m03, matrix.m00);
        var bounds = ground.bounds;
        return frame.TryEdges(new(bounds.min.x, bounds.max.x), level.levelWidth, new(edges.min, edges.max), space, out local);
    }
}
