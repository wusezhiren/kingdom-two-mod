using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using KingdomThreeIslands.Adapters;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

// 仅供隔离场景夹具调用。场景提供已核实的占地和点位，均使用 Level 局部坐标。
internal static class NativeBackfill
{
    internal static bool TryPlan(Level level, int isolatedScene, B.EdgeSpace space, V voyage,
        V.Context owner, int island, IReadOnlyList<B.Span> obstacles, IReadOnlyDictionary<string, B.Site> sites,
        out B.Placement[] plan, Campaigns.TemplateRegistry? templates = null)
    {
        plan = Array.Empty<B.Placement>();
        voyage.RequireActiveIsland(owner, island);
        return LevelTerrainReader.TryRead(level, isolatedScene, space, out var local) &&
            Models.FiveIslandBackfill.TryPlan(voyage, owner, island, local, 0, obstacles, sites, out plan, templates);
    }
}
