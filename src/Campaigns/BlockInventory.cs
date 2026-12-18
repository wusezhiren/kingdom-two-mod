using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Entry = KingdomThreeIslands.Campaigns.SiteInventory.Entry;

namespace KingdomThreeIslands.Campaigns;

// Only the primary gameplay child belongs to a site. Scenery and spawned actors have separate lifetimes.
internal static class BlockInventory
{
    internal sealed record Offer(int Price, bool NeedsGems, int Currency);
    // 三根柱子按原生顺序编码。只接收尚未解开的三头犬谜题。
    internal sealed record Cerberus(int AcquiredMask, int Attempts, int Spawned, int LastDay);
    internal sealed record Primary(Entry Site, string Prefab, float Offset, bool? HasSpawned, int? Gems,
        Offer? Payment = null, float? Cooldown = null, Cerberus? Puzzle = null);
    internal sealed record Link(Primary Row, string NativeId);
    internal sealed record ObjectRef(string NativeId, string Prefab, float X);

    // 原生 ID 只能把对象关联到已知点位。先核对同一局部坐标下的占地与子对象位置，
    // 防止错误记录在原生对象和清单两边同时出现时仅凭 ID 通过。
    private static bool HasValidGeometry(Primary? row)
    {
        if (row?.Site is not { } site || string.IsNullOrWhiteSpace(site.Key) ||
            string.IsNullOrWhiteSpace(site.Item) || string.IsNullOrWhiteSpace(row.Prefab) || !site.Bounds.Valid)
            return false;
        float x = site.Anchor + row.Offset;
        return float.IsFinite(x) && x >= site.Bounds.Left && x <= site.Bounds.Right;
    }

    // Native IDs belong to one capture, not to the logical site. Rejoin by ID, never by list order.
    internal static bool TryBind(IReadOnlyList<Link> links, IReadOnlyList<ObjectRef> objects, out Primary[] ordered)
    {
        ordered = Array.Empty<Primary>();
        if (links.Count == 0 || links.Count != objects.Count) return false;
        var byId = new Dictionary<string, Primary>(StringComparer.Ordinal);
        var sites = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in links)
            if (link == null || !HasValidGeometry(link.Row) || string.IsNullOrWhiteSpace(link.NativeId) ||
                !sites.Add(link.Row.Site.Key) ||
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

    internal static bool IsCabin(string item) => item is "core.stable" or "core.ballista" or "core.baker" or
        "core.knight-hermit" or "core.horn" or "extras.fire";

    // Cerberus requires the puzzle controller as well as a SteedSpawn.
    internal static bool HasOffer(string item) => IsCabin(item) || item is "core.griffin" or "core.lizard" or
        "extras.cat-cart" or "extras.day-night" or "extras.sleipnir" or "extras.cerberus";

    private static bool IsStatue(string item) => item is "core.archer" or "core.builder" or "core.farmer" or "core.knight";

    internal static CampaignLayout Select(CampaignLayout full) => full with {
        Points = full.Points.Where(p => HasOffer(p.Item.Id) || IsStatue(p.Item.Id) ||
            p.Item.Id is "core.camp" or "core.merchant" or "core.chest" or "core.stone" or "core.iron").ToArray()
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
            if (!HasValidGeometry(row) || byKey[row.Site.Key] != row) return false;
            var empty = row with { HasSpawned = null, Gems = null, Payment = null, Cooldown = null, Puzzle = null };
            bool valid = row.Site.Item switch {
                "core.camp" => row == empty,
                "core.merchant" => row.HasSpawned.HasValue && row == (empty with { HasSpawned = row.HasSpawned }),
                "core.chest" => row == (empty with { Gems = rewards[0].Diamonds }),
                "core.stone" or "core.iron" => row.Cooldown is float time && float.IsFinite(time) && time >= 0 &&
                    row == (empty with { Cooldown = time }),
                var item when IsStatue(item) => row == empty,
                "extras.cerberus" => row.Puzzle is { AcquiredMask: >= 0 and < 7, Attempts: >= 0, Spawned: >= 0 } &&
                    row.Payment is { Price: >= 0, Currency: 0 or 1 } &&
                    row == (empty with { Payment = row.Payment, Puzzle = row.Puzzle }),
                var item when HasOffer(item) => row.Payment is { Price: >= 0, Currency: 0 or 1 } &&
                    row == (empty with { Payment = row.Payment }),
                _ => false
            };
            if (!valid) return false;
        }
        return true;
    }
}
