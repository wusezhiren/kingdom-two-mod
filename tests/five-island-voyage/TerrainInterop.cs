// Only the native inputs are doubles. The reader, two-frame window and planner are linked from src.
namespace UnityEngine.SceneManagement
{
    internal readonly record struct Scene(int handle, bool isLoaded = true, bool Valid = true)
    {
        internal bool IsValid() => Valid;
    }
    internal static class SceneManager
    {
        internal static Scene Active = new(11);
        internal static Scene GetActiveScene() => Active;
    }
}

namespace UnityEngine
{
    internal readonly record struct Matrix4x4(float m03, float m00, float m01 = 0, float m02 = 0, float m10 = 0, float m20 = 0);
    internal sealed class Transform
    {
        internal Matrix4x4 localToWorldMatrix = new(0, 1);
    }
    internal sealed class GameObject
    {
        internal SceneManagement.Scene scene = SceneManagement.SceneManager.Active;
        internal bool activeInHierarchy = true;
        internal BoxCollider2D[] colliders = [];
        internal T[] GetComponents<T>() => colliders.OfType<T>().ToArray();
    }
    internal sealed class BoxCollider2D(int id)
    {
        internal readonly GameObject gameObject = new();
        internal readonly Transform transform = new();
        internal bool enabled = true, isTrigger;
        internal ((float x, float y) min, (float x, float y) max) bounds = ((-280, -1), (530, 0));
        internal int GetInstanceID() => id;
    }
}

internal sealed class Level
{
    internal static bool isGenerating;
    internal readonly UnityEngine.GameObject gameObject = new();
    internal readonly UnityEngine.Transform transform = new() { localToWorldMatrix = new(80, 2) };
    internal UnityEngine.BoxCollider2D _groundCollider = new(47);
    internal UnityEngine.BoxCollider2D GroundCollider => _groundCollider;
    internal UnityEngine.GameObject ground;
    internal bool isActiveAndEnabled => gameObject.activeInHierarchy;
    internal int levelWidth = 400;
    internal (int min, int max) _levelEdges = (-310, 500);
    internal int GetInstanceID() => 23;
    internal Level() => ground = _groundCollider.gameObject;
}

internal sealed class Managers
{
    internal static Managers? _Inst;
    internal Level? _level;
}

internal static class IslandSaveData
{
    internal static bool poppingObjectsToScene, isSavingGame;
    internal static object? _currentlySavingIsland;
    internal static readonly List<int> registeredPersistents = new() { 1, 2 };
    internal static readonly List<int> idsByObject = new() { 1 };
    internal static readonly List<int> objectsByID = new() { 1 };
}
