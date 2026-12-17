using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Entry = KingdomThreeIslands.Campaigns.SiteInventory.Entry;

namespace KingdomThreeIslands.Campaigns;

// Only the primary gameplay child belongs to a site. Scenery and spawned actors have separate lifetimes.
internal static class BlockInventory
{
    internal sealed record Primary(Entry Site, string Prefab, float Offset, bool? HasSpawned, int? Gems);
    internal sealed record Link(Primary Row, string NativeId);
    internal sealed record ObjectRef(string NativeId, string Prefab, float X);

    // Native IDs belong to one capture, not to the logical site. Rejoin by ID, never by list order.
    internal static bool TryBind(IReadOnlyList<Link> links, IReadOnlyList<ObjectRef> objects, out Primary[] ordered)
    {
        ordered = Array.Empty<Primary>();
        if (links.Count == 0 || links.Count != objects.Count) return false;
        var byId = new Dictionary<string, Primary>(StringComparer.Ordinal);
        var sites = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in links)
            if (link?.Row?.Site == null || string.IsNullOrWhiteSpace(link.NativeId) ||
                string.IsNullOrWhiteSpace(link.Row.Site.Key) || !sites.Add(link.Row.Site.Key) ||
                !byId.TryAdd(link.NativeId, link.Row)) return false;
        var result = new Primary[objects.Count];
        for (int i = 0; i < objects.Count; i++)
        {
            var obj = objects[i];
            if (obj == null || string.IsNullOrWhiteSpace(obj.NativeId) || !byId.Remove(obj.NativeId, out var row) ||
                string.IsNullOrWhiteSpace(obj.Prefab) || obj.Prefab != row.Prefab || !float.IsFinite(obj.X) ||
                obj.X != row.Site.Anchor + row.Offset) return false;
            result[i] = row;
        }
        ordered = result;
        return true;
    }

    internal static CampaignLayout Select(CampaignLayout full) => full with {
        Points = full.Points.Where(p => p.Item.Id is "core.camp" or "core.merchant" or "core.chest").ToArray()
    };

    // Check the entire batch against trusted templates before applying any component data.
    internal static bool Matches(CampaignLayout layout, Guid run, int island, bool bonusReleased,
        IReadOnlyList<Primary> saved, IReadOnlyList<Primary> observed, B.Span edges, float center,
        IReadOnlyList<B.Span> obstacles)
    {
        if (saved.Count != observed.Count || saved.Any(r => r?.Site == null) || observed.Any(r => r?.Site == null))
            return false;
        var removed = new HashSet<string>(StringComparer.Ordinal);
        var rewards = layout.Points.Where(p => p.Diamonds > 0).ToArray();
        if (rewards.Length != 1 || rewards[0].Item.Id != "core.chest") return false;
        if (bonusReleased) removed.Add(SiteInventory.Key(run, island, rewards[0].Id));
        if (!SiteInventory.TryRestore(layout, run, island, saved.Select(r => r.Site).ToArray(),
            observed.Select(r => r.Site).ToArray(), removed, edges, center, obstacles, out _)) return false;

        var byKey = observed.ToDictionary(r => r.Site.Key, StringComparer.Ordinal);
        foreach (var row in saved)
        {
            var x = row.Site.Anchor + row.Offset;
            if (string.IsNullOrWhiteSpace(row.Prefab) || !float.IsFinite(x) || x < row.Site.Bounds.Left ||
                x > row.Site.Bounds.Right || byKey[row.Site.Key] != row) return false;
            bool valid = row.Site.Item switch {
                "core.camp" => row.HasSpawned == null && row.Gems == null,
                "core.merchant" => row.HasSpawned.HasValue && row.Gems == null,
                "core.chest" => row.HasSpawned == null && row.Gems == rewards[0].Diamonds,
                _ => false
            };
            if (!valid) return false;
        }
        return true;
    }
}
