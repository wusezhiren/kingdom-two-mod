using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using KingdomThreeIslands.Campaigns;

namespace KingdomThreeIslands.Models;

internal static class FiveIslandBackfill
{
    internal static bool Retired(FiveIslandVoyage.Island progress, CampaignLayout.Point point) =>
        point.Diamonds > 0 ? progress.BonusReleased :
        point.Item.Id == "core.portal" && progress.PortalDestroyed(point.Id);

    // Validate the entire saved manifest against current measurements before spawning the first block.
    internal static bool TryRebuild(FiveIslandVoyage voyage, FiveIslandVoyage.Context owner, int island,
        B.Span edges, float center, IReadOnlyList<B.Span> obstacles, IReadOnlyDictionary<string, B.Site> measured,
        IReadOnlyList<SiteInventory.Entry> saved, out B.Placement[] placements)
    {
        placements = Array.Empty<B.Placement>();
        voyage.RequireActiveIsland(owner, island);
        var layout = FiveIslandLayout.Generate(voyage, island);
        if (measured.Count != layout.Points.Length || saved.Count > measured.Count) return false;
        var rows = new Dictionary<string, SiteInventory.Entry>(StringComparer.Ordinal);
        foreach (var row in saved)
            if (row == null || string.IsNullOrEmpty(row.Key) || !rows.TryAdd(row.Key, row)) return false;
        var removed = new HashSet<string>(StringComparer.Ordinal);
        var expected = new List<SiteInventory.Entry>();
        var result = new List<B.Placement>();
        foreach (var point in layout.Points)
        {
            var key = SiteInventory.Key(owner.RunId, island, point.Id);
            if (!measured.TryGetValue(point.Id, out var site)) return false;
            if (Retired(voyage.At(island), point))
            {
                if (site is not B.Removed) return false;
                removed.Add(key);
                continue;
            }
            if (site is not B.Pending shape || !rows.TryGetValue(key, out var row)) return false;
            var left = row.Anchor + shape.LeftOffset;
            var bounds = new B.Span(left, left + shape.Width);
            expected.Add(new(key, point.Item.Id, row.Anchor, bounds));
            result.Add(new(point, row.Anchor, bounds));
        }
        if (!SiteInventory.TryRestore(layout, owner.RunId, island, saved, expected, removed,
            edges, center, obstacles, out _)) return false;
        placements = result.ToArray();
        return true;
    }

    internal static bool TryPlan(FiveIslandVoyage voyage, FiveIslandVoyage.Context owner, int island,
        B.Span edges, float center, IReadOnlyList<B.Span> obstacles, IReadOnlyDictionary<string, B.Site> sites,
        out B.Placement[] placements, TemplateRegistry? templates = null)
    {
        voyage.RequireActiveIsland(owner, island);
        var layout = FiveIslandLayout.Generate(voyage, island);
        placements = Array.Empty<B.Placement>();
        var progress = voyage.At(island);
        Dictionary<string, B.Site>? resolved = null;
        foreach (var point in layout.Points)
        {
            if (point.Diamonds <= 0 && point.Item.Id != "core.portal") continue;
            if (!sites.TryGetValue(point.Id, out var site)) return false;
            bool gone = Retired(progress, point);
            if (site is B.Removed && !gone || site is B.Present && gone) return false;
            if (gone && site is B.Pending or B.AwaitingTemplate)
                (resolved ??= new(sites))[point.Id] = new B.Removed();
        }
        if (resolved != null) sites = resolved;
        if (templates != null)
        {
            if (!templates.TryMeasure(layout, sites, out var measured, out _)) return false;
            sites = measured;
        }
        return B.TryPlan(layout, edges, center, obstacles, sites, out placements);
    }
}
