using B = KingdomThreeIslands.Campaigns.PlacementPlanner;

namespace KingdomThreeIslands.Campaigns;

// Only for a complete inventory after restore. Missing objects never become pending placements.
internal static class SiteInventory
{
    internal sealed record Entry(string Key, string Item, float Anchor, B.Span Bounds);

    internal static string Key(Guid run, int island, string id) =>
        FormattableString.Invariant($"{run:N}/{island}/{id}");

    internal static bool TryRestore(CampaignLayout layout, Guid run, int island,
        IReadOnlyList<Entry> saved, IReadOnlyList<Entry> observed, IReadOnlySet<string> removed,
        B.Span edges, float center, IReadOnlyList<B.Span> obstacles, out IReadOnlyDictionary<string, B.Site> sites)
    {
        sites = new Dictionary<string, B.Site>();
        if (run == Guid.Empty || island < 1 || saved.Count != observed.Count ||
            saved.Count + removed.Count != layout.Points.Length) return false;

        var absent = new HashSet<string>(removed, StringComparer.Ordinal);
        if (absent.Count != removed.Count) return false;
        var expected = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var row in saved)
            if (row == null || string.IsNullOrEmpty(row.Key) || !float.IsFinite(row.Anchor) || !row.Bounds.Valid ||
                !expected.TryAdd(row.Key, row)) return false;
        var actual = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var row in observed)
            if (row == null || string.IsNullOrEmpty(row.Key) || !actual.TryAdd(row.Key, row)) return false;

        var result = new Dictionary<string, B.Site>(StringComparer.Ordinal);
        foreach (var point in layout.Points)
        {
            var key = Key(run, island, point.Id);
            if (absent.Remove(key))
            {
                if (expected.ContainsKey(key) || actual.ContainsKey(key) || !result.TryAdd(point.Id, new B.Removed())) return false;
                continue;
            }
            if (!expected.Remove(key, out var record) || record.Item != point.Item.Id ||
                !actual.Remove(key, out var instance) || instance != record) return false;
            if (!result.TryAdd(point.Id, new B.Present(instance.Bounds))) return false;
        }
        if (absent.Count != 0 || expected.Count != 0 || actual.Count != 0 ||
            !B.TryPlan(layout, edges, center, obstacles, result, out var plan) || plan.Length != 0) return false;
        sites = result;
        return true;
    }
}
