using KingdomThreeIslands.Core;
using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using Object = UnityEngine.Object;

namespace KingdomThreeIslands.Adapters;

// 只读试排。现有建筑始终按障碍处理，不能据此认领、移动或删除原版物件。
internal static class ActiveIslandSurvey
{
    internal readonly record struct Obstacle(int Id, B.Span Local, string Kind);
    internal sealed record Survey(int Anchor, float Center, Obstacle[] Obstacles)
    {
        internal bool SameAs(Survey other) =>
            Anchor == other.Anchor && Center == other.Center && Obstacles.SequenceEqual(other.Obstacles);

        // For failed placements only. Never include instance IDs, names or absolute world positions.
        internal string Describe(B.Span window)
        {
            string Range(B.Span span) => FormattableString.Invariant($"{span.Left-Center:F2}..{span.Right-Center:F2}");
            var hits = Obstacles.Where(o => o.Local.Right + .5f > window.Left && o.Local.Left - .5f < window.Right)
                .OrderBy(o => o.Local.Left).ThenBy(o => o.Local.Right).ThenBy(o => o.Kind, StringComparer.Ordinal).ToArray();
            var totals = hits.GroupBy(o => o.Kind).Select(g => $"{g.Key}={g.Count()}");
            var slices = hits.Take(16).Select(o => $"{o.Kind}@{Range(o.Local)}");
            return $"window={Range(window)} count={hits.Length} types=[{string.Join(",", totals)}] first=[{string.Join(",", slices)}]";
        }
    }

    // Build 27444405 has ForestItem even on parallax-only lights and tree curtains.
    // Unknown layers, forest boundaries, interactables and any colliders stay protected.
    internal static bool Backdrop(ForestItem item)
    {
        if (item.controlsForestSize || item.GetComponent<Parallax2DChild>() == null) return false;
        var scatter = item.GetComponent<ScatteredObject>();
        if (scatter == null || scatter.data == null || scatter.data.layer is not
            (ContentLayers.BackgroundNearLayer or ContentLayers.BackgroundFarLayer or
             ContentLayers.ForestCurtainNearLayer or ContentLayers.ForestCurtainMidLayer or
             ContentLayers.ForestCurtainFarLayer)) return false;
        return item.GetComponentsInChildren<Payable>(true).Length == 0 &&
            item.GetComponentsInChildren<Collider2D>(true).Length == 0;
    }

    internal static Survey Read(Level level, LevelWindow.Sample sample, B.Span local)
    {
        void Recheck()
        {
            if (!LevelTerrainReader.TryReadSurvey(level, sample, out var span) || span != local)
                throw new InvalidDataException();
        }

        Recheck();
        bool Here(Component c) => c != null && c.gameObject.activeInHierarchy &&
            c.gameObject.scene.handle == sample.Scene;
        var kingdom = Managers._Inst?.kingdom;
        if (kingdom == null) throw new InvalidDataException();
        Component anchor = kingdom._campfire;
        if (!Here(anchor)) anchor = kingdom._castle_k__BackingField;
        if (!Here(anchor) || anchor.GetInstanceID() == 0) throw new InvalidDataException();
        var frame = new B.Frame(sample.Origin, sample.Scale);
        float center = (kingdom._campfireWorldPosition - frame.Origin) / frame.Scale;
        if (!float.IsFinite(center) || center <= local.Left || center >= local.Right)
            throw new InvalidDataException();

        // 沿用测试岛 e132dac 对静态设施的保护半径，按可碰撞实体扩大。
        // 保留树木、营地和宝箱。未建墙塔的占位点不代表已建成建筑。
        var obstacles = new List<Obstacle>();
        void Scan<T>(float radius, Func<T, bool>? include = null, Func<T, string>? label = null) where T : Component
        {
            foreach (var component in Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (component == null) throw new InvalidDataException();
                if (!Here(component) || include != null && !include(component)) continue;
                float x = component.transform.position.x;
                float left = x - radius, right = x + radius;
                foreach (var collider in component.GetComponentsInChildren<Collider2D>(false))
                {
                    if (collider == null || !Here(collider)) throw new InvalidDataException();
                    if (!collider.enabled || collider.isTrigger || collider == level._groundCollider) continue;
                    var bounds = collider.bounds;
                    // 背景和地面碰撞体可能横跨整张图。
                    if (bounds.size.x > 48 || bounds.size.y > 96) continue;
                    left = MathF.Min(left, bounds.min.x);
                    right = MathF.Max(right, bounds.max.x);
                }
                var footprint = frame.ToLocal(new(left, right));
                if (!footprint.Valid || component.GetInstanceID() == 0) throw new InvalidDataException();
                obstacles.Add(new(component.GetInstanceID(), footprint, label?.Invoke(component) ?? typeof(T).Name));
            }
        }

        Scan<Campfire>(10);
        Scan<Castle>(10);
        Scan<Wall>(3, wall => wall.level > 0);
        Scan<Tower>(4, tower => tower.level > 0);
        Scan<Portal>(6);
        Scan<CliffPortalState>(8);
        Scan<HermesDock>(6);
        Scan<Shipyard>(6);
        Scan<Farmhouse>(5);
        Scan<Statue>(4);
        Scan<Cabin>(5);
        Scan<ChangeRulerShop>(4);
        Scan<ChangeItemOfPowerShop>(4);
        Scan<EraUpgradeBuilding>(5);
        Scan<UnlockNewRulerStatue>(4);
        Scan<ItemOfPowerReward>(3);
        Scan<ThorPuzzleHammer>(3);
        Scan<HeimdallPuzzleHorn>(3);
        Scan<SteedSpawn>(2);
        Scan<BeggarCamp>(5);
        Scan<MerchantSpawner>(4);
        Scan<Chest>(2);
        Scan<ForestItem>(1.2f, item => !Backdrop(item),
            item => item.controlsForestSize ? "ForestEdge" : "ForestItem");
        Recheck();
        if (kingdom != Managers._Inst?.kingdom || !Here(anchor) ||
            center != (kingdom._campfireWorldPosition - frame.Origin) / frame.Scale ||
            !obstacles.Any(o => o.Id == anchor.GetInstanceID() && o.Local.Left <= center && center <= o.Local.Right))
            throw new InvalidDataException();
        return new(anchor.GetInstanceID(), center, obstacles.OrderBy(o => o.Id).ToArray());
    }
}
