using Point = KingdomThreeIslands.Campaigns.CampaignLayout.Point;

namespace KingdomThreeIslands.Campaigns;

// 从 e132dac 的 ClassicBlockInjector 提取占地扫描。所有坐标均为同一关卡的局部坐标。
// 只规划；调用方须在生成结束后确认场景、存档身份和每个点位的来源。
internal static class PlacementPlanner
{
    internal readonly record struct Span(float Left, float Right)
    {
        internal bool Valid => float.IsFinite(Left) && float.IsFinite(Right) && Right > Left;
    }

    internal abstract record Site;
    internal sealed record AwaitingTemplate : Site;
    internal sealed record Pending(float LeftOffset, float Width) : Site;
    internal sealed record Present(Span Bounds) : Site;
    internal sealed record Removed : Site; // 已确认被消耗或摧毁；不能由场景缺失推断。
    internal sealed record Placement(Point Point, float Anchor, Span Bounds);

    private const float CenterClearance = 22f, EdgeClearance = 16f, Padding = 0.5f;

    internal const int StartAttemptLimit = 64;

    // 只在新战役选图前调用。固定左右和顺序时，向内靠齐已为后续点位保留最大空间。
    // 首个能完整容纳的种子随整场战役保存。返航、重建和补放仍只用 TryPlan。
    internal static bool TryChooseStart(CampaignContent content, long initialSeed, Span edges, float center,
        IReadOnlyList<Span> obstacles, IReadOnlyDictionary<string, Site> measured,
        out long chosenSeed, out Placement[] plan, out int attempts) =>
        TryChooseStart(content, initialSeed, edges, center, obstacles, measured,
            out chosenSeed, out plan, out attempts, out _, out _);

    // 仅在全部候选容量不足时提供假设加长建议。不能用建议代替实际地形重新测量。
    internal static bool TryChooseStart(CampaignContent content, long initialSeed, Span edges, float center,
        IReadOnlyList<Span> obstacles, IReadOnlyDictionary<string, Site> measured,
        out long chosenSeed, out Placement[] plan, out int attempts, out Extension required, out long suggestedSeed)
    {
        required = default;
        suggestedSeed = default;
        chosenSeed = initialSeed;
        plan = Array.Empty<Placement>();
        attempts = 0;
        if (!edges.Valid || !float.IsFinite(center) || center <= edges.Left || center >= edges.Right ||
            measured.Count == 0) return false;
        var blocked = obstacles.ToArray();
        if (blocked.Any(span => !span.Valid)) return false;

        // 复制为区分大小写的键表，避免通过宽松的外部比较器认领其他模板。
        var sites = new Dictionary<string, Site>(StringComparer.Ordinal);
        foreach (var (id, value) in measured)
        {
            if (value is not Pending shape || !float.IsFinite(shape.LeftOffset) ||
                !float.IsFinite(shape.Width) || shape.Width <= 0 || !sites.TryAdd(id, shape)) return false;
        }
        var start = content.Rules.Start;
        var facility = content.Rules.At(1).Facility;
        if (facility != null && content.Island(start).Any(p => p.Dynamic && !p.Options.Any(o => o.Id == facility)))
            return false;
        CampaignLayout Generate(long seed) => CampaignLayout.Generate(content, seed, start, _ => facility);
        var initial = Generate(initialSeed);
        if (initial.Points.Length != sites.Count) return false;

        // 同一模板的多个实例必须共用同一实测尺寸。布局重新排序时仍按点位 ID 匹配。
        var originals = initial.Points.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var templates = new Dictionary<(string Kind, string Key), Site>();
        foreach (var point in initial.Points)
        {
            var key = (point.Item.Kind, point.Item.Key);
            if (!sites.TryGetValue(point.Id, out var shape) ||
                !templates.TryAdd(key, shape) && templates[key] != shape) return false;
        }

        long bestCost = long.MaxValue, bestSeed = default;
        bool comparable = true;
        while (attempts < StartAttemptLimit)
        {
            // Generate 内部使用 SplitMix64。按整数步进可跨越 long.MaxValue，且候选互不重复。
            long seed = unchecked(initialSeed + attempts);
            var candidate = attempts++ == 0 ? initial : Generate(seed);
            if (candidate.Points.Length != originals.Count || candidate.Points.Any(p =>
                !originals.TryGetValue(p.Id, out var source) || source.Item != p.Item ||
                source.Diamonds != p.Diamonds || source.Marker != p.Marker)) return false;
            if (!TryPlan(candidate, edges, center, blocked, sites, out var placements))
            {
                // 只允许容量不足触发重试。无边界时仍失败说明有几何或点位错误。
                if (!TryPlan(candidate, new(float.MinValue, float.MaxValue), center, blocked, sites, out var footprint))
                    return false;
                var gap = MinimumExtension(edges, footprint);
                if (gap.Left < 0 || gap.Right < 0 || gap == default) comparable = false;
                long cost = (long)gap.Left + gap.Right;
                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestSeed = seed;
                }
                continue;
            }
            if (placements.Length != originals.Count) return false;
            chosenSeed = seed;
            plan = placements;
            return true;
        }
        // 按原边界与完整障碍复核最优项，两侧分别缩短一单位均应失败。
        if (comparable && TryMeasureExtension(Generate(bestSeed), edges, center, blocked, sites, out var verified) &&
            (long)verified.Left + verified.Right == bestCost)
        {
            required = verified;
            suggestedSeed = bestSeed;
        }
        return false;
    }

    internal readonly record struct Extension(int Left, int Right)
    {
        internal Span Hypothetical(Span edges) => new(edges.Left - Left, edges.Right + Right);
    }

    // 新图容量估算。沿用同一套避障与排序，假定延伸区域无新障碍，只返回缺口，不能据此投放。
    internal static bool TryMeasureExtension(CampaignLayout layout, Span edges, float center,
        IReadOnlyList<Span> obstacles, IReadOnlyDictionary<string, Site> sites, out Extension extension)
    {
        extension = default;
        if (!edges.Valid || center <= edges.Left || center >= edges.Right || layout.Points.Length == 0 ||
            sites.Values.Any(s => s is not Pending) ||
            !TryPlan(layout, new(float.MinValue, float.MaxValue), center, obstacles, sites, out var footprint) ||
            footprint.Length != layout.Points.Length) return false;
        var gap = MinimumExtension(edges, footprint);
        bool Fits(Extension amount) => TryPlan(layout, amount.Hypothetical(edges), center, obstacles, sites, out _);
        if (gap.Left < 0 || gap.Right < 0 || !Fits(gap) ||
            gap.Left > 0 && Fits(gap with { Left = gap.Left - 1 }) ||
            gap.Right > 0 && Fits(gap with { Right = gap.Right - 1 })) return false;
        extension = gap;
        return true;
    }

    private static Extension MinimumExtension(Span edges, Placement[] footprint)
    {
        // 排列只依赖营地与障碍。两侧分别按 TryPlan 的浮点运算顺序求最小整数延伸量。
        // 直接对双精度差值向上取整，可能把单精度下已能容纳的边界再加长一个单位。
        static int Minimum(float edge, float end)
        {
            bool Fits(int n) => end <= edge + n - EdgeClearance;
            if (Fits(0)) return 0;
            if (!Fits(int.MaxValue)) return -1;
            int low = 0, high = int.MaxValue;
            while (high - low > 1)
            {
                int mid = low + (high - low) / 2;
                if (Fits(mid)) high = mid;
                else low = mid;
            }
            return high;
        }
        float leftEnd = float.NegativeInfinity, rightEnd = float.NegativeInfinity;
        foreach (var p in footprint)
        {
            if (p.Point.X > 0) rightEnd = MathF.Max(rightEnd, p.Bounds.Right);
            else leftEnd = MathF.Max(leftEnd, -p.Bounds.Left);
        }
        return new Extension(Minimum(-edges.Left, leftEnd), Minimum(edges.Right, rightEnd));
    }

    internal enum EdgeSpace { Unknown, Level, World }

    // GroundCollider.bounds 是世界坐标；levelWidth 按关卡局部宽度裁剪。
    internal readonly record struct Frame(float Origin, float Scale)
    {
        internal bool Valid => float.IsFinite(Origin) && float.IsFinite(Scale) && Scale > 0;
        internal Span ToLocal(Span world) => new((world.Left - Origin) / Scale, (world.Right - Origin) / Scale);

        internal bool TryEdges(Span groundWorld, float width, Span edges, EdgeSpace space, out Span result)
        {
            result = default;
            if (!Valid || !groundWorld.Valid || !edges.Valid || !float.IsFinite(width) || width <= 0 ||
                space is not (EdgeSpace.Unknown or EdgeSpace.Level or EdgeSpace.World))
                return false;
            var ground = ToLocal(groundWorld);
            if (!ground.Valid) return false;
            Span Clip(Span range) => new(MathF.Max(-width / 2, MathF.Max(ground.Left, range.Left)),
                                        MathF.Min( width / 2, MathF.Min(ground.Right, range.Right)));
            var clipped = Clip(edges);
            if (space != EdgeSpace.Level)
            {
                var converted = ToLocal(edges);
                if (!converted.Valid) return false;
                var worldClipped = Clip(converted);
                // 未认证时两种解释必须给出完全相同的可用区；不能择优、取交集或只用有效的一种。
                if (space == EdgeSpace.Unknown && clipped != worldClipped) return false;
                clipped = worldClipped;
            }
            if (clipped.Left >= 0 || clipped.Right <= 0 || clipped.Right - clipped.Left < 100) return false;
            result = clipped;
            return true;
        }
    }

    // 障碍物不含已按 ID 登记的 Present；缺少任何状态、尺寸或空隙则拒绝整批。
    internal static bool TryPlan(CampaignLayout layout,
        Span edges, float center, IReadOnlyList<Span> obstacles, IReadOnlyDictionary<string, Site> sites,
        out Placement[] placements)
    {
        placements = Array.Empty<Placement>();
        var points = layout.Points;
        if (!edges.Valid || !float.IsFinite(center) || center <= edges.Left || center >= edges.Right ||
            obstacles.Any(s => !s.Valid) || sites.Count != points.Length) return false;

        var occupied = obstacles.ToList();
        foreach (var point in points)
        {
            if (!sites.TryGetValue(point.Id, out var site) || site is null) return false;
            if (site is not Present existing) continue;
            var bounds = existing.Bounds;
            if (!bounds.Valid || occupied.Any(s => s.Left < bounds.Right && s.Right > bounds.Left)) return false;
            occupied.Add(bounds);
        }

        var plan = new List<Placement>();
        foreach (bool right in new[] { false, true })
        {
            // 将左侧镜像为递增坐标，沿逻辑布局从营地向外扫描，保证小门在资源外侧。
            Span Orient(Span s) => right ? s : new Span(-s.Right, -s.Left);
            var spans = occupied.Select(Orient).OrderBy(s => s.Left).ToArray();
            float cursor = (right ? center : -center) + CenterClearance;
            float limit = Orient(edges).Right - EdgeClearance;
            foreach (var point in points.Where(p => (p.X > 0) == right).OrderBy(p => Math.Abs(p.X)))
            {
                var site = sites[point.Id];
                if (site is Removed) continue;
                if (site is Present existing)
                {
                    var bounds = Orient(existing.Bounds);
                    if (bounds.Left < cursor || bounds.Right > limit) return false;
                    cursor = bounds.Right + Padding;
                    continue;
                }
                if (site is not Pending block) return false;
                if (!float.IsFinite(block.LeftOffset) || !float.IsFinite(block.Width) || block.Width <= 0) return false;

                // 从锚点正算占地，和读回时完全相同。左侧先减宽再加宽可能丢失一个浮点位。
                // 若取整后侵入最小间距，将锚点向外移到下一个可表示值，再检查全部边界。
                bool Project(out float anchor, out Span bounds)
                {
                    anchor = (right ? cursor : -(cursor + block.Width)) - block.LeftOffset;
                    bounds = default;
                    for (int attempt = 0; attempt < 4 && float.IsFinite(anchor); attempt++)
                    {
                        float left = anchor + block.LeftOffset;
                        bounds = new(left, left + block.Width);
                        if (!bounds.Valid) return false;
                        if (Orient(bounds).Left >= cursor) return true;
                        anchor = right ? MathF.BitIncrement(anchor) : MathF.BitDecrement(anchor);
                    }
                    return false;
                }
                if (!Project(out var anchor, out var footprint)) return false;
                foreach (var span in spans)
                {
                    if (Orient(footprint).Right + Padding <= span.Left) break;
                    if (span.Right + Padding <= cursor) continue;
                    cursor = span.Right + Padding;
                    if (!Project(out anchor, out footprint)) return false;
                }
                var end = Orient(footprint).Right;
                if (end > limit) return false;
                plan.Add(new Placement(point, anchor, footprint));
                cursor = end + Padding;
            }
        }
        placements = plan.ToArray();
        return true;
    }
}
