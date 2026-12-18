using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// Reserve scatter space only. Placement still requires a fresh, complete scene survey.
internal static class FiveIslandArtifactsReservation
{
    internal readonly record struct Ground(IntPtr Tile, B.Span Range, bool Available);

    // Checked again at every positive filter result. The host independently verifies
    // the private route, live row, campaign identity, native biome and fresh world.
    internal static bool Eligible(V? voyage, V.Context? owner, int nativeSlot, int? challenge,
        bool restoring, bool travelling, int writes, bool accepted, bool local, IntPtr level, IntPtr actual) =>
        voyage is { Current: 1, VisitedCount: 1, Completed: false } && owner is { UiSlot: 1, Mode: V.ModeId } &&
        nativeSlot == 0 && challenge == 0 && !restoring && !travelling && writes == 0 && accepted && local &&
        level != IntPtr.Zero && level == actual && voyage.Capture().Owner == owner &&
        voyage.At(1) == new V.Island(1, false, "");

    internal static bool Vegetation(string? field) => field is
        "scatterTree" or "scatterShrub" or "scatterShrubBirds" or "scatterFireflies" or
        "scatterShrubBig" or "scatterShrubBigBG" or "scatterGlowingTree" or "scatterTreeBG" or
        "scatterTreeCurtain" or "scatterTreeCurtainMid" or "scatterTreeCurtainFar" or
        "scatterMoss" or "scatterRoots" or "scatterHumanoidTrees";

    internal static bool TryReserve(Ground[] source, float center, B.Span[] obstacles, out HashSet<IntPtr> tiles)
    {
        tiles = [];
        if (source.Length is < 2 or > 4096 || !float.IsFinite(center) || obstacles.Any(s => !s.Valid) ||
            source.Any(g => g.Tile == IntPtr.Zero || !g.Range.Valid) ||
            source.Select(g => g.Tile).Distinct().Count() != source.Length) return false;
        var sorted = source.OrderBy(g => g.Range.Left).ToArray();
        var left = sorted[0].Range.Left + 16;
        var right = sorted.Max(t => t.Range.Right) - 16;
        if (left >= center || right <= center) return false;
        var allowed = new bool[sorted.Length];
        // Native end caps and decorative layers can overlap ordinary ground.
        // Exclude every participant, including nested tiles under a long span.
        float furthest = float.NegativeInfinity;
        for (int i = 0; i < sorted.Length; i++)
        {
            var range = sorted[i].Range;
            bool ambiguous = range.Left < furthest - .001f ||
                i + 1 < sorted.Length && sorted[i + 1].Range.Left < range.Right - .001f;
            furthest = MathF.Max(furthest, range.Right);
            allowed[i] = !ambiguous && sorted[i].Available && range.Left >= left && range.Right <= right &&
                (range.Right <= center - 22 || range.Left >= center + 22) &&
                !obstacles.Any(o => range.Left < o.Right + .5f && range.Right > o.Left - .5f);
        }

        // The real pair measured 10.10 and 4.47. Reserve at least four extra units
        // per side for adjacent trees. Never take more than the new terrain budget.
        IEnumerable<(int Start, int End, float Width)> Windows(float minimum)
        {
            for (int i = 0; i < sorted.Length; i++)
            {
                for (int j = i; j < sorted.Length && allowed[j]; j++)
                {
                    if (j > i && sorted[j].Range.Left > sorted[j - 1].Range.Right + .001f) break;
                    var width = sorted[j].Range.Right - sorted[i].Range.Left;
                    if (width < minimum) continue;
                    if (width <= 48) yield return (i, j, width);
                    break;
                }
            }
        }
        float Distance(int start, int end) => MathF.Abs((sorted[start].Range.Left + sorted[end].Range.Right) / 2 - center);
#if RA_SITE_DRILL
        // The 548-unit trial cleared 18 tiles, but thin, separate strips were lost
        // to neighbouring trees and late obstacles. Prefer wide continuous openings.
        // Any combination can share an opening, including all three pieces beside
        // the altar. Bits 0 and 1 represent altar and Thor, bits 2..3 count cargo.
        // Retry down to the original minimum buffer only on fragmented terrain.
        // The final placement independently remeasures all obstacles and payables.
        foreach (float buffer in new[] { 12f, 8.5f, 6f, 4f })
        {
            var options = new Dictionary<int, (int Start, int End, float Width)>[16];
            for (int group = 1; group <= 15; group++)
            {
                int altar = group & 1, hammer = (group >> 1) & 1, cargo = group >> 2;
                float space = 12.51f * altar + 10.11f * hammer + 2.21f * cargo +
                    .5f * (altar + hammer + cargo - 1);
                options[group] = Windows(space + buffer).ToDictionary(w => w.Start);
            }
            var best = new (float Cost, float Distance, int End, int Next)[sorted.Length + 1, 16];
            for (int mask = 0; mask < 15; mask++) best[sorted.Length, mask].Cost = float.PositiveInfinity;
            for (int i = sorted.Length - 1; i >= 0; i--)
            for (int mask = 0; mask < 15; mask++)
            {
                var skip = best[i + 1, mask];
                best[i, mask] = (skip.Cost, skip.Distance, i, mask);
                for (int group = 1; group <= 15 - mask; group++)
                {
                    if ((mask & group & 3) != 0 || !options[group].TryGetValue(i, out var window)) continue;
                    int next = mask + group;
                    var suffix = best[window.End + 1, next];
                    float cost = suffix.Cost + window.Width;
                    float distance = suffix.Distance + Distance(i, window.End);
                    var current = best[i, mask];
                    if (cost <= 96 && (cost < current.Cost || cost == current.Cost && distance < current.Distance))
                        best[i, mask] = (cost, distance, window.End, next);
                }
            }
            if (!float.IsFinite(best[0, 0].Cost)) continue;
            for (int i = 0, mask = 0; mask != 15;)
            {
                var selected = best[i, mask];
                if (selected.Next != mask)
                    for (int j = i; j <= selected.End; j++) tiles.Add(sorted[j].Tile);
                i = selected.End + 1;
                mask = selected.Next;
            }
            // A 44-unit opening was split into four gaps by late scene objects
            // in the 551-unit trial. Keep the original complete plan and spend
            // the remaining terrain allowance on independent alternatives.
            ReserveAlternates(sorted, center, allowed, tiles);
            return true;
        }
        return false;
#else
        var small = Windows(13).OrderBy(w => w.Width).ThenBy(w => Distance(w.Start, w.End)).ToArray();
        foreach (var a in Windows(19).OrderBy(w => w.Width).ThenBy(w => Distance(w.Start, w.End)))
        foreach (var b in small)
        {
            if (b.Start <= a.End && b.End >= a.Start) continue;
            for (int i = a.Start; i <= a.End; i++) tiles.Add(sorted[i].Tile);
            for (int i = b.Start; i <= b.End; i++) tiles.Add(sorted[i].Tile);
            return true;
        }
        return false;
#endif
    }

#if RA_SITE_DRILL
    private static void ReserveAlternates(Ground[] sorted, float center, bool[] allowed, HashSet<IntPtr> tiles)
    {
        const double budget = 96;
        double Width(int i) => (double)sorted[i].Range.Right - sorted[i].Range.Left;
        double left = 0, right = 0;
        void Count(int i)
        {
            if (sorted[i].Range.Right < center) left += Width(i);
            else right += Width(i);
        }
        for (int i = 0; i < sorted.Length; i++)
            if (tiles.Contains(sorted[i].Tile)) Count(i);

        // Whole eligible tiles only. A wide alternative on the opposite side
        // survives one completely obstructed shore. Smaller runs are useful for
        // a building or cargo. Only extend a selected run with the last few units.
        while (left + right < budget)
        {
            var free = Math.Min(48, budget - left - right);
            int start = -1, end = -1;
            (int Tier, int OtherSide, double Width, double Separation) best = default;
            for (int i = 0; i < sorted.Length; i++)
            {
                if (!allowed[i] || tiles.Contains(sorted[i].Tile)) continue;
                double width = 0;
                int j = i;
                while (j < sorted.Length && allowed[j] && !tiles.Contains(sorted[j].Tile) &&
                    (j == i || sorted[j].Range.Left <= sorted[j - 1].Range.Right + .001f) &&
                    width + Width(j) <= free)
                {
                    width += Width(j);
                    j++;
                }
                if (j == i) continue;
                bool adjacent = i > 0 && tiles.Contains(sorted[i - 1].Tile) &&
                    sorted[i].Range.Left <= sorted[i - 1].Range.Right + .001f ||
                    j < sorted.Length && tiles.Contains(sorted[j].Tile) &&
                    sorted[j].Range.Left <= sorted[j - 1].Range.Right + .001f;
                int tier = width >= 43.25 ? 5 : width >= 35.25 ? 4 : width >= 20.5 ? 3 :
                    width >= 16.5 ? 2 : width >= 7 || adjacent ? 1 : 0;
                if (tier == 0) continue;
                bool other = sorted[i].Range.Right < center ? left < right : right < left;
                double distance = Math.Abs(((double)sorted[i].Range.Left + sorted[j - 1].Range.Right) / 2 - center);
                var score = (tier, other ? 1 : 0, width, distance);
                if (score.CompareTo(best) <= 0) continue;
                best = score;
                start = i;
                end = j;
            }
            if (start < 0) break;
            for (int i = start; i < end; i++)
            {
                tiles.Add(sorted[i].Tile);
                Count(i);
            }
        }
    }
#endif
}
