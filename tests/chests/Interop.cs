#pragma warning disable CS0649
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityEngine.SceneManagement
{
    internal readonly record struct Scene(int handle)
    {
        public bool IsValid() => handle != 0;
    }
    internal static class SceneManager
    {
        public static Scene GetActiveScene() => new(1);
    }
}

namespace UnityEngine
{
    internal enum FindObjectsInactive { Exclude, Include }
    internal enum FindObjectsSortMode { None }
    internal static class Time { public static int frameCount; }
    internal class Object
    {
        private static int next;
        private readonly int id = ++next;
        public int GetInstanceID() => id;
        public static readonly List<Chest> All = new();
        public static T[] FindObjectsByType<T>(FindObjectsInactive inactive, FindObjectsSortMode sort) =>
            All.Where(c => inactive == FindObjectsInactive.Include || c.gameObject.activeInHierarchy).Cast<T>().ToArray();
    }
    internal sealed class GameObject
    {
        public Scene scene = new(1);
        public bool activeInHierarchy = true;
        public T[] GetComponentsInChildren<T>(bool all) => new[] { new Chest() }.Cast<T>().ToArray();
    }
    internal static class Resources
    {
        public static T Load<T>(string name) where T : class => name == "Prefabs/BlockPrefabs/GemChest_Blocks"
            ? (new GameObject { scene = new(0) } as T)! : throw new InvalidOperationException();
    }
}

internal enum PersistMode { CreateObject, Other }
internal enum CurrencyType { Coins, Gems }
internal enum LevelBlockGroup { GemChest, Chest }
internal sealed class LevelGroupCount
{
    public LevelBlockGroup group;
    public (int min, int max) count;
}
internal sealed class LevelConfig
{
    public List<LevelGroupCount> groupCounts = new();
    public int gemCount;
}
internal sealed class Level
{
    public GameObject gameObject = new();
    public static bool isGenerating;
}
internal sealed class Managers
{
    public static Managers _Inst = new();
    public Level _level = new();
    public (int currentLand, bool InPlayableState) game;
}
internal sealed class BiomeHolder
{
    public static BiomeHolder inst = new();
    public const int OakAndBirchBiomeIndex = 0;
    public int BiomeIndex;
    public BiomeHolder curBiomeData => this;
    public LevelConfig[] levelConfigs = new LevelConfig[5];
}
internal static class ProgramDirector
{
    public enum State { BuildingLevel, RunningGame }
    public static State state;
    public static bool reloadingAfterLoadFailure;
}
internal static class IslandSaveData
{
    public static bool poppingObjectsToScene, isSavingGame;
    public static object? _currentlySavingIsland;
}
internal sealed class Persistent
{
    public PersistMode mode;
    public bool persistObject = true;
    public Persistent? cachedPersistentParent;
    public string path = "trusted/gem-chest";
}
internal sealed class ChestData
{
    public int coins;
    public T Cast<T>() where T : class => (this as T)!;
}
internal sealed class SpriteRenderer(GameObject go)
{
    public GameObject gameObject = go;
    public bool enabled = true;
    public object? sprite = new();
}
internal sealed class SpriteRendererFX(GameObject go)
{
    public SpriteRenderer _renderer = new(go);
}
internal sealed class Collider(GameObject go)
{
    public GameObject gameObject = go;
    public bool isActiveAndEnabled = true;
}
internal sealed class Chest : UnityEngine.Object
{
    private int amount;
    public int Writes;
    public int currencyAmount { get => amount; set { Writes++; amount = value; } }
    public bool isFixedAmount, _wasTriggered;
    public bool isActiveAndEnabled = true;
    public CurrencyType currencyType = CurrencyType.Gems;
    public GameObject gameObject = new();
    public ((float x, float y) position, int extra) transform;
    public Persistent persistence = new();
    public Collider _collider;
    public SpriteRendererFX _spriteFX;
    public int? Recorded;
    public Chest(int initial = 0)
    {
        amount = initial;
        _collider = new(gameObject);
        _spriteFX = new(gameObject);
        transform.position.x = GetInstanceID();
    }
    public T[] GetComponents<T>() => new[] { persistence }.Cast<T>().ToArray();
    public ChestData Persistent_IBehaviour_RetrieveData() => new() { coins = Recorded ?? currencyAmount };
}
