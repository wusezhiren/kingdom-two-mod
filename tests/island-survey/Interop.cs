using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Core;
using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;

// 仅模拟 Unity 场景枚举、已验证的地形和模板尺寸，不模拟试排或占地判断。
namespace UnityEngine
{
    internal enum FindObjectsInactive { Exclude }
    internal enum FindObjectsSortMode { None }
    internal static class Object
    {
        internal static readonly List<Component> All = new();
        internal static T[] FindObjectsByType<T>(FindObjectsInactive inactive, FindObjectsSortMode sort) =>
            All.OfType<T>().ToArray();
    }
    internal class Component
    {
        private static int serial;
        private readonly int id = ++serial;
        internal int GetInstanceID() => id;
        internal readonly GameObject gameObject = new();
        internal readonly Transform transform = new();
        internal readonly List<Collider2D> Bodies = new();
        internal readonly List<Component> Attached = new();
        internal T? GetComponent<T>() where T : Component => Attached.OfType<T>().FirstOrDefault();
        internal T[] GetComponentsInChildren<T>(bool inactive) => Bodies.Cast<Component>()
            .Concat(Attached).Where(c => inactive || c.gameObject.activeInHierarchy).OfType<T>().ToArray();
    }
    internal sealed class Transform { internal Vector position; }
    internal sealed class GameObject
    {
        internal bool activeInHierarchy = true;
        internal Scene scene = new(3);
    }
    internal readonly record struct Scene(int handle);
    internal readonly record struct Vector(float x, float y = 0);
    internal sealed class Collider2D : Component
    {
        internal bool enabled = true, isTrigger;
        internal (Vector min, Vector max, Vector size) bounds;
    }
}

internal sealed class Castle : Component;
internal sealed class Campfire : Component;
internal sealed class Wall : Component { internal int level; }
internal sealed class Tower : Component { internal int level; }
internal sealed class Portal : Component;
internal sealed class CliffPortalState : Component;
internal sealed class HermesDock : Component;
internal sealed class Shipyard : Component;
internal sealed class Farmhouse : Component;
internal sealed class Statue : Component;
internal sealed class Cabin : Component;
internal sealed class ChangeRulerShop : Component;
internal sealed class ChangeItemOfPowerShop : Component;
internal sealed class EraUpgradeBuilding : Component;
internal sealed class UnlockNewRulerStatue : Component;
internal sealed class ItemOfPowerReward : Component;
internal sealed class ThorPuzzleHammer : Component;
internal sealed class HeimdallPuzzleHorn : Component;
internal sealed class SteedSpawn : Component;
internal sealed class BeggarCamp : Component;
internal sealed class MerchantSpawner : Component;
internal sealed class Chest : Component;
internal sealed class ForestItem : Component { internal bool controlsForestSize; }
internal enum ContentLayers
{
    BackgroundNearLayer, BackgroundFarLayer, GameLayer, ForestCurtainNearLayer,
    ForestCurtainMidLayer, ForestCurtainFarLayer
}
internal sealed record ScatteredObjectData(ContentLayers layer);
internal sealed class ScatteredObject : Component { internal ScatteredObjectData? data; }
internal sealed class Parallax2DChild : Component;
internal sealed class Payable : Component;

internal sealed class Kingdom
{
    internal readonly Campfire _campfire = new();
    internal readonly Castle _castle_k__BackingField = new();
    internal float _campfireWorldPosition;
}
internal sealed class Managers
{
    internal static readonly Managers _Inst = new();
    internal readonly Kingdom kingdom = new();
}
internal sealed class Level
{
    internal readonly Collider2D _groundCollider = new();
    internal readonly LevelWindow.Sample Sample = new(3, 1, 2, 5, 4, 4, 80, 2, 400, -320, 480, -500, 500);
    internal readonly B.Span Local = new(-200, 200);
}

namespace KingdomThreeIslands.Adapters
{
    internal static class LevelTerrainReader
    {
        internal static bool TryReadSurvey(Level level, LevelWindow.Sample sample, out B.Span local)
        {
            local = level.Local;
            return sample == level.Sample;
        }
    }
    internal static class LevelBlockReader
    {
        internal static float Width = 10;
        internal static Action? DuringRead;
        private static B.Pending Measure() => new(-Width / 2, Width);
        internal static void BindClassic(TemplateRegistry registry)
        {
            registry.Register("building", "core.camp", Measure);
            registry.Register("building", "core.merchant", Measure);
            registry.Register("reward", "core.chest", Measure);
            registry.Register("statue", "core.archer", Measure);
            registry.Register("hermit", "core.stable", Measure);
            registry.Register("mount", "P1Griffin", Measure);
        }
        internal static void BindNorse(TemplateRegistry r, Action<string, GameObject> _) =>
            r.Register("artifact", "extras.thor", Measure);
        internal static void BindEgyptian(TemplateRegistry r, Action<string, GameObject> _) =>
            r.Register("artifact", "extras.ra", () => { DuringRead?.Invoke(); return Measure(); });
    }
}
