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

                foreach (var span in spans)
                {
                    if (cursor + block.Width + Padding <= span.Left) break;
                    cursor = MathF.Max(cursor, span.Right + Padding);
                }
                var end = cursor + block.Width;
                var footprint = Orient(new Span(cursor, end));
                var anchor = footprint.Left - block.LeftOffset;
                if (!footprint.Valid || end > limit || !float.IsFinite(anchor)) return false;
                plan.Add(new Placement(point, anchor, footprint));
                cursor = end + Padding;
            }
        }
        placements = plan.ToArray();
        return true;
    }
}
