#if BLOCK_RESTORE_DRILL_ONLY
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using ObjectData = IslandSaveData.ObjectData;
using Primary = KingdomThreeIslands.Campaigns.BlockInventory.Primary;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    // 只扩展停用副本清单。保留原布局顺序，拆门不改变相邻门的位置和测试生命值。
    private static CampaignLayout RouteLayout(V game, int island)
    {
        var full = FiveIslandLayout.Generate(game, island);
        var primary = BlockInventory.Select(full).Points.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var layout = full with { Points = full.Points.Where(p => primary.Contains(p.Id) ||
            FiveIslandLayout.IsSmallPortal(island, p.Id)).ToArray() };
        if (layout.Points.Count(p => p.Item.Id == "core.portal") !=
            (island switch { 1 => 0, 2 => 2, 3 => 4, 4 or 5 => 6, _ => throw new InvalidDataException() }))
            throw new InvalidDataException();
        return layout;
    }

    private static bool Gate(Primary row) => row.Site.Item == "core.portal";

    private static void CheckClosedGate(Primary row, ObjectData obj)
    {
        if (!Gate(row) || row.HasSpawned != null || row.Gems != null || row.Payment != null ||
            row.Cooldown != null || row.Puzzle != null || obj.componentData2.Count != 3) throw new InvalidDataException();
        Part<CRPCSaveData>(obj, nameof(CRPCStamp));
        var portal = Part<PortalData>(obj, nameof(Portal));
        var damage = Part<DamageableData>(obj, nameof(Damageable));
        if (portal.state != Portal.State.Closed || portal.spawnQueue is not { Length: 0 } ||
            portal.holdOpen || portal.rebuildTimeRemaining != 0 || damage.hitPoints <= 0)
            throw new InvalidDataException();
    }

    private static void CheckGateRoster(V game, int island, Primary[] rows)
    {
        var state = game.At(island);
        var run = game.Capture().Owner.RunId;
        var expected = RouteLayout(game, island).Points.Where(p => p.Item.Id == "core.portal" &&
            !state.PortalDestroyed(p.Id)).Select(p => SiteInventory.Key(run, island, p.Id)).ToHashSet(StringComparer.Ordinal);
        foreach (var gate in rows.Where(Gate))
            if (!expected.Remove(gate.Site.Key)) throw new InvalidDataException();
        if (expected.Count != 0) throw new InvalidDataException();
    }

    // 小门按实际类型单独检验，再核对全批次占地。已拆门和已开箱都需要独立的进度证据。
    private static void CheckRouteInventory(V game, V.Context owner, CampaignLayout layout, Primary[] source,
        Primary[] observed, B.Span edges, B.Span[] obstacles)
    {
        int island = game.Current;
        var state = game.At(island);
        var retired = layout.Points.Where(p => FiveIslandBackfill.Retired(state, p))
            .Select(p => SiteInventory.Key(owner.RunId, island, p.Id)).ToHashSet(StringComparer.Ordinal);
        if (!SiteInventory.TryRestore(layout, owner.RunId, island, source.Select(p => p.Site).ToArray(),
                observed.Select(p => p.Site).ToArray(), retired, edges, 0, obstacles, out _) ||
            !BlockInventory.Matches(BlockInventory.Select(layout), owner.RunId, island, state.BonusReleased,
                source.Where(p => !Gate(p)).ToArray(), observed.Where(p => !Gate(p)).ToArray(), edges, 0, obstacles))
            throw new InvalidDataException();
        var actual = observed.Where(Gate).ToDictionary(p => p.Site.Key, StringComparer.Ordinal);
        foreach (var row in source.Where(Gate))
            if (!actual.TryGetValue(row.Site.Key, out var same) || same != row ||
                string.IsNullOrWhiteSpace(row.Prefab) || !float.IsFinite(row.Offset)) throw new InvalidDataException();
    }

    private static readonly string[] FirstPair = { "core.portal:left:1", "core.portal:right:1" };

    private static Primary[] Depart(ref V game, V.Context owner, int second, Primary[] saved,
        Dictionary<string, ObjectData> reloaded)
    {
        int island = game.Current;
        var remaining = saved.Where(p => !p.Gems.HasValue).ToList();
        if (second == 3 && island > 1)
            foreach (var id in FirstPair)
            {
                var key = SiteInventory.Key(owner.RunId, island, id);
                var gate = remaining.Single(p => Gate(p) && p.Site.Key == key);
                CheckClosedGate(gate, reloaded[key]);
                game = game.RecordPortalDestroyed(owner, island, id);
                if (!remaining.Remove(gate) || !ReferenceEquals(game, game.RecordPortalDestroyed(owner, island, id)) ||
                    game.At(island).ObjectiveMet) throw new InvalidDataException();
            }
        var rows = remaining.ToArray();
        CheckGateRoster(game, island, rows);
        return rows;
    }

    private static int RetiredGates(V game, int island, int second)
    {
        bool retired = second == 3 && island > 1;
        if (game.At(island).DestroyedPortals != (retired ? string.Join("/", FirstPair) : null))
            throw new InvalidDataException();
        return retired ? FirstPair.Length : 0;
    }
}
#endif
