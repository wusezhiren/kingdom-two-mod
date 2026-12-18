using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// The Greek hammer uses a PlayerCargo quest transition, not a standalone reward.
internal sealed class FiveIslandArtifactsPlan
{
    internal readonly CampaignLayout Layout;
    internal readonly bool Norse, Egyptian, Greek, Deadlands;
    internal readonly int Pairs;
    private readonly Guid run;
    internal readonly int Island;
#if RA_SITE_DRILL
    internal const string Altar = "extras.ra-site", Mirror = "extras.ra-mirror", Statue = "extras.ra-statue";
    internal bool FreeRa => Island == 1;

    // Include both native interaction ranges even when the visible cargo sprite
    // is much smaller. The real cargo exclusion radius is 1.1 on build 27444405.
    internal static B.Pending CargoFootprint(B.Pending sprite, float payOffset, float payRadius,
        float exclusionOffset, float exclusionRadius)
    {
        if (!float.IsFinite(sprite.LeftOffset) || !float.IsFinite(sprite.Width) || sprite.Width <= 0 ||
            !float.IsFinite(payOffset) || !float.IsFinite(payRadius) || payRadius <= 0 ||
            !float.IsFinite(exclusionOffset) || !float.IsFinite(exclusionRadius) || exclusionRadius <= 0)
            throw new InvalidDataException();
        float left = Math.Min(sprite.LeftOffset, Math.Min(payOffset - payRadius, exclusionOffset - exclusionRadius));
        float right = Math.Max(sprite.LeftOffset + sprite.Width,
            Math.Max(payOffset + payRadius, exclusionOffset + exclusionRadius));
        if (!float.IsFinite(right - left) || right <= left) throw new InvalidDataException();
        return new(left, right - left);
    }

    // Report usable gap widths after edge, camp and obstacle padding. A deficit
    // for only the first seeded permutation is misleading after trying all 360.
    internal static string FreeSpace(B.Span bounds, float center, B.Span[] obstacles)
    {
        string Gaps(float from, float to)
        {
            var free = new List<float>();
            foreach (var b in obstacles.OrderBy(b => b.Left))
            {
                if (b.Right + .5f <= from) continue;
                if (b.Left - .5f >= to) break;
                if (b.Left - .5f > from) free.Add(b.Left - .5f - from);
                from = Math.Max(from, b.Right + .5f);
                if (from >= to) break;
            }
            if (to > from) free.Add(to - from);
            return string.Join(",", free.OrderByDescending(x => x).Take(5)
                .Select(x => x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)));
        }
        return $" freeLeft=[{Gaps(bounds.Left + 16, center - 22)}] freeRight=[{Gaps(center + 22, bounds.Right - 16)}]";
    }

    // Local placement keys only. Keep the campaign catalog, digest and RNG sequence
    // untouched. The two mirror instances share a template, never a placement key.
    private static CampaignLayout.Point[] ExpandRa(CampaignLayout layout, CampaignLayout.Point[] items)
    {
        if (items.Length != 2 || items.Any(p => p.Item.Id is not ("extras.ra" or "extras.thor") ||
            p.Item.Kind != "artifact" || p.Marker != 0) ||
            FiveIslandLayout.Content.Island(1).Any(s => s.Side >= 0 && items.Any(p => p.Id == s.Id)))
            throw new InvalidDataException();
        var ra = items.Single(p => p.Item.Id == "extras.ra");
        var thor = items.Single(p => p.Item.Id == "extras.thor");
        int side = Math.Sign(ra.X);
        CampaignLayout.Point Part(string id, int index, string label, int x) =>
            new($"{id}:{index}", ra.Item with { Id = id, Key = id, Label = label }, label, x, 0, 0);
        int edge = layout.Radius;
        return new[] { thor, Part(Altar, 1, "拉神祭坛", ra.X),
            Part(Mirror, 1, "拉神镜一", -side * (edge + 1)),
            Part(Mirror, 2, "拉神镜二", side * (edge + 1)),
            Part(Statue, 1, "拉神雕像", -side * (edge + 5)) }.OrderBy(p => p.X).ToArray();
    }
#endif

    internal FiveIslandArtifactsPlan(V voyage)
    {
        Island = voyage.Current;
        var owner = voyage.Capture().Owner;
        voyage.RequireActiveIsland(owner, Island);
        if (voyage.At(Island) != new V.Island(voyage.VisitedCount, false, ""))
            throw new InvalidDataException();
        run = owner.RunId;
        var layout = FiveIslandLayout.Generate(voyage, Island);
        var portals = layout.Points.Where(p => p.Item.Id == "core.portal").ToArray();
        Pairs = portals.Length / 2;
        if (portals.Count(p => p.X > 0) != Pairs || portals.Count(p => p.X < 0) != Pairs)
            throw new InvalidDataException();
        // Do not instantiate cargo or the berserker shop without their native quest/building hosts.
        var items = layout.Points.Where(p => p.Item.Id.StartsWith("extras.", StringComparison.Ordinal) &&
            p.Item.Id is not ("extras.hephaestus" or "extras.potion-house")).ToArray();
        if (items.Length == 0 || items.Select(p => p.Item.Id).Distinct().Count() != items.Length)
            throw new InvalidDataException();
        foreach (var point in items)
        {
            if (point.Item.Kind != "mount" && point.Item.Id != point.Item.Key || point.Diamonds != 0) throw new InvalidDataException();
            switch (point.Item.Id)
            {
                case "extras.thor": case "extras.heimdall": case "extras.hel": Norse = true; break;
                case "extras.ra": case "extras.anubis": Egyptian = true; break;
                case "extras.gebel": case "extras.alfred": case "extras.zangetsu": Deadlands = true; break;
                case "extras.cat-cart" when point.Item.Key == "CatCart":
                case "extras.day-night" when point.Item.Key == "DayNight":
                case "extras.sleipnir" when point.Item.Key == "Sleipnir": Norse = true; break;
                case "extras.cerberus" when point.Item.Key == "Cerberus":
                case "extras.fire": Greek = true; break;
                default: throw new NotSupportedException();
            }
        }
#if RA_SITE_DRILL
        if (FreeRa)
        {
            Layout = layout with { Points = ExpandRa(layout, items), Radius = layout.Radius + 9 };
            return;
        }
#endif
        Layout = layout with { Points = items };
    }

    internal string Key(CampaignLayout.Point point) => SiteInventory.Key(run, Island, point.Id);

    // A first-island pair has exactly six physical arrangements. Keep the original
    // seed/order when it fits, then try splitting across the fire and both orders on
    // each side. Never change a site's ID, reward, pack, campaign seed or fixed side.
    internal IEnumerable<CampaignLayout> Arrangements()
    {
        yield return Layout;
        var points = Layout.Points;
#if RA_SITE_DRILL
        if (FreeRa)
        {
            // Enumerate physical left-to-right orders and the camp split. Swapping
            // identical mirrors creates no new fit, so preserve their seeded order.
            var order = points.ToArray();
            IEnumerable<CampaignLayout> Permute(int start)
            {
                if (start < order.Length)
                {
                    var used = new HashSet<string>(StringComparer.Ordinal);
                    for (int i = start; i < order.Length; i++)
                    {
                        if (!used.Add(order[i].Item.Id)) continue;
                        var next = order[i];
                        Array.Copy(order, start, order, start + 1, i - start);
                        order[start] = next;
                        foreach (var candidate in Permute(start + 1)) yield return candidate;
                        Array.Copy(order, start + 1, order, start, i - start);
                        order[i] = next;
                    }
                    yield break;
                }
                foreach (int split in new[] { 2, 3, 1, 4, 0, 5 })
                {
                    if (split == points.Count(p => p.X < 0) && order.SequenceEqual(points)) continue;
                    var arranged = order.Select((p, i) => p with { X = i < split ? i - split : i - split + 1 }).ToArray();
                    yield return Layout with { Points = arranged };
                }
            }
            foreach (var candidate in Permute(0)) yield return candidate;
            yield break;
        }
#endif
        if (Island != 1 || Pairs != 0 || points.Length != 2 ||
            points.Any(p => p.Item.Id is not ("extras.thor" or "extras.ra")) ||
            FiveIslandLayout.Content.Island(Island).Any(s => s.Side >= 0 && points.Any(p => p.Id == s.Id))) yield break;
        var a = points.OrderBy(p => Math.Abs(p.X)).First();
        var b = points.Single(p => p != a);
        var sign = Math.Sign(a.X);
        int inner = Math.Abs(a.X), outer = Math.Max(inner + 1, Math.Abs(b.X));
        foreach (var (x, y) in new[] {
            (sign * inner, -sign * outer), (-sign * inner, sign * outer),
            (sign * outer, sign * inner), (-sign * inner, -sign * outer),
            (-sign * outer, -sign * inner), (sign * inner, sign * outer)
        })
        {
            if (Math.Sign(x) == Math.Sign(a.X) && Math.Sign(y) == Math.Sign(b.X) &&
                (Math.Sign(x) != Math.Sign(y) || Math.Abs(x) < Math.Abs(y))) continue;
            var next = new[] { a with { X = x }, b with { X = y } };
            yield return Layout with { Points = next.OrderBy(p => p.X).ToArray() };
        }
    }

    // Small reserve on each edge for world/local transform round-off when Unity
    // reads the detached instance back. The measured footprint must fit inside it.
    internal static B.Pending Reserve(B.Pending size) => new(size.LeftOffset - 0.002f, size.Width + 0.004f);

    internal static bool Contains(B.Span reserved, B.Pending measured) =>
        reserved.Valid && float.IsFinite(measured.Width) && measured.Width > 0 &&
        measured.LeftOffset >= reserved.Left && measured.LeftOffset + measured.Width <= reserved.Right;

    internal bool TryPlan(B.Span bounds, float center, B.Span[] obstacles, float[] portals,
        IReadOnlyDictionary<string, B.Site> sites, out B.Placement[] placements)
    {
        placements = [];
        if (!bounds.Valid || sites.Values.Any(s => s is not B.Pending) || portals.Length != Pairs * 2 ||
            portals.Distinct().Count() != portals.Length ||
            portals.Any(x => !float.IsFinite(x) || x <= bounds.Left || x >= bounds.Right) ||
            portals.Count(x => x < center) != Pairs || portals.Count(x => x > center) != Pairs) return false;
        if (Pairs > 0)
            bounds = new(portals.Where(x => x < center).Max(), portals.Where(x => x > center).Min());
#if RA_SITE_DRILL
        if (FreeRa)
        {
            var mirrors = Layout.Points.Where(p => p.Item.Id == Mirror).ToArray();
            if (!sites.TryGetValue(mirrors[0].Id, out var one) ||
                !sites.TryGetValue(mirrors[1].Id, out var two) || one != two) return false;
        }
#endif
        foreach (var candidate in Arrangements())
            if (B.TryPlan(candidate, bounds, center, obstacles, sites, out placements) &&
                placements.Length == Layout.Points.Length) return true;
        placements = [];
        return false;
    }
}
