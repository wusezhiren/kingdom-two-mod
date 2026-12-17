using Item = KingdomThreeIslands.Campaigns.CampaignContent.Item;
using Site = KingdomThreeIslands.Campaigns.CampaignContent.Site;

namespace KingdomThreeIslands.Campaigns;

internal sealed record CampaignLayout(int Radius, CampaignLayout.Point[] Points)
{
    internal sealed record Point(string Id, Item Item, string Label, int X, int Diamonds, int Marker)
    {
        public int Width => Item.Width;
    }

    // Keep the v2 SplitMix64 draw order even when an optional site is still empty.
    internal static CampaignLayout Generate(CampaignContent content, long seed, int island, Func<Site, string?> select)
    {
        var sites = content.Island(island);
        ulong state = unchecked((ulong)seed + (ulong)island * 0xD1342543DE82EF95UL);
        int Next(int count)
        {
            unchecked
            {
                ulong z = state += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return (int)((z ^ (z >> 31)) % (uint)count);
            }
        }

        var pending = sites.Where(s => s.Side < 0).ToList();
        for (int n = pending.Count - 1; n > 0; n--)
        {
            int j = Next(n + 1);
            (pending[n], pending[j]) = (pending[j], pending[n]);
        }
        var points = new List<Point>();
        int[] edge = { 4, 4 };
        void Place(Site site, int side)
        {
            int x = edge[side] + 1 + Next(3);
            edge[side] = x + site.Default.Width;
            var item = site.Default;
            if (site.Dynamic)
            {
                var id = select(site);
                if (id == null) return;
                item = site.Options.SingleOrDefault(o => o.Id == id) ?? throw new InvalidDataException($"Invalid choice {id} for {site.Id}");
            }
            string label = (site.Side == 0 ? "左" : site.Side == 1 ? "右" : "") + item.Label + site.Suffix;
            points.Add(new(site.Id, item, label, side == 0 ? -edge[side] : x, site.Diamonds, site.Marker));
        }
        foreach (var point in pending)
            Place(point, edge[0] == edge[1] ? Next(2) : edge[0] < edge[1] ? 0 : 1);
        foreach (var site in sites.Where(s => s.Side >= 0)) Place(site, site.Side);
        return new(edge.Max() + 3, points.OrderBy(p => p.X).ToArray());
    }
}
