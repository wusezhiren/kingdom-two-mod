#pragma warning disable CS0649
using UnityEngine;
using Item = ItemOfPower.ItemType;

namespace HarmonyLib
{
    using System.Reflection;
    internal static class AccessTools
    {
        public static MethodInfo? DeclaredMethod(Type type, string name, Type[] args) => type.GetMethod(name, args);
    }
    internal sealed class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    internal sealed class Harmony
    {
        public List<string> Owners = [];
        public static Harmony? GetPatchInfo(MethodInfo method) => null;
        public void Patch(MethodInfo method, HarmonyMethod? prefix = null,
            HarmonyMethod? postfix = null, HarmonyMethod? finalizer = null) { }
    }
}

namespace UnityEngine
{
    internal readonly record struct Scene(int handle) { public bool IsValid() => handle != 0; }
    internal sealed class Transform(GameObject owner)
    {
        public GameObject gameObject => owner;
        public readonly List<Transform> children = [];
        public Transform? parent;
        public void SetParent(Transform target, bool retain)
        {
            parent?.children.Remove(this);
            parent = target;
            parent.children.Add(this);
        }
        public bool IsChildOf(Transform t) => this == t || parent?.IsChildOf(t) == true;
    }
    internal sealed class GameObject
    {
        public static Action<GameObject>? Enabled;
        public readonly string name;
        public readonly Transform transform;
        public readonly List<Component> components = [];
        public Scene scene = new(1);
        public bool activeInHierarchy => active && (transform.parent?.gameObject.activeInHierarchy ?? true);
        public bool active = true;
        public GameObject(string name) { this.name = name; transform = new(this); }
        public T AddComponent<T>() where T : Component, new()
        {
            var c = new T { gameObject = this };
            components.Add(c);
            return c;
        }
        public T? GetComponent<T>() => components.OfType<T>().FirstOrDefault();
        public T[] GetComponentsInChildren<T>(bool inactive) => !inactive && !activeInHierarchy ? [] :
            components.OfType<T>().Concat(transform.children.SelectMany(t =>
                t.gameObject.GetComponentsInChildren<T>(inactive))).ToArray();
        public void SetActive(bool value) { active = value; if (value) Enabled?.Invoke(this); }
    }
    internal class Component
    {
        private static int next;
        public readonly IntPtr Pointer = ++next;
        public GameObject gameObject = null!;
        public Transform transform => gameObject.transform;
        public bool isActiveAndEnabled => gameObject.activeInHierarchy;
        public T[] GetComponentsInChildren<T>(bool inactive) => gameObject.GetComponentsInChildren<T>(inactive);
        public T? TryCast<T>() where T : class => this as T;
    }
    internal static class Object
    {
        public static int clones;
        public static void Destroy(GameObject o) { o.transform.parent?.children.Remove(o.transform); }
        public static ItemOfPower Instantiate(ItemOfPower source, Transform parent, bool retain)
        {
            if (parent.gameObject.activeInHierarchy || source.gameObject.scene.IsValid())
                throw new InvalidOperationException();
            clones++;
            var o = new GameObject("clone");
            o.transform.SetParent(parent, false);
            ItemOfPower clone = source is ThorItem ? o.AddComponent<ThorItem>() : o.AddComponent<StaffOfRa>();
            clone.itemType = source.itemType;
            return clone;
        }
    }
    internal static class Resources
    {
        public static readonly Dictionary<string, GameObject> files = new();
        public static T? Load<T>(string path) where T : class => files.GetValueOrDefault(path) as T;
    }
    internal sealed class Animator : Component { }
}
namespace UnityEngine.SceneManagement
{
    internal static class SceneManager { public static Scene GetActiveScene() => new(1); }
}
namespace Rewired
{
    internal sealed class Player(int number) { public int id = number; public IntPtr Pointer = number + 1; }
    internal static class ReInput { public static bool isReady = true; public static Inputs players = new(); }
    internal sealed class Inputs
    {
        public Player[] all = [new(7), new(3)];
        public Player? GetPlayer(int id) => all.SingleOrDefault(p => p.id == id);
    }
}
namespace Rulers
{
    internal sealed class ItemBasedRulerAbility : Component
    {
        public void SetRulerItemLocal(Item type) => throw new InvalidOperationException();
        public Player? player;
        public Rider? _rider;
        public Animator? animator;
        public GameObject? torchObject;
        public void SetupRulerTorch(GameObject torch) => torchObject = torch;
        public GameObject _itemOfPowerHolder = null!;
        public Rewired.Player? controllerInput;
        public ItemOfPower? _itemOfPower;
        public ItemOfPower? CurrentItem => _itemOfPower;
        public Item CurrentItemType;
        public bool _isAbilityAnimationRunning, _channelingStarted;
        public int cooldown;
        public void UpdateControllerInput()
        {
            var game = Managers._Inst.game;
            controllerInput = game._currentControllable == player ? game._rewired :
                game._secondaryControllable == player ? game._secondRewired : null;
        }
    }
}
internal sealed class Payable : Component { }
internal sealed class Persistent : Component { }
internal class ItemOfPower : Component
{
    public enum ItemType { None, ThorItem, HelItem, StaffOfRa = 9 }
    public Item itemType;
    public Player? _player;
}
internal sealed class ThorItem : ItemOfPower { }
internal sealed class StaffOfRa : ItemOfPower { }
internal enum DlcType { NorseLands, Egypt }
internal sealed class Rider : Component { public Animator Animator = null!; public int riderModel; public GameObject torch = new("torch"); }
internal sealed class Steed : Component { public Player Rider = null!; public Rider activeRider = null!; }
internal sealed class Player : Component
{
    public enum LockState { Restricted, Locked, Unlocked }
    public int playerId, model;
    public Item equippedItemOfPower;
    public bool hasLocalAuthority = true, hasCrown = true, isOnBoat, IsPetrified, TunnelInput, isInteractingWithTeleporter;
    public Steed steed = null!;
    public Rider _activeRider = null!;
    public void ChangeSteed()
    {
        steed = new GameObject("steed").AddComponent<Steed>();
        steed.Rider = this;
        _activeRider = steed.activeRider = new GameObject("rider").AddComponent<Rider>();
        _activeRider.Animator = _activeRider.gameObject.AddComponent<Animator>();
        _activeRider.torch.transform.SetParent(_activeRider.transform, false);
    }
}
internal sealed class CampaignSaveData
{
    private static int next;
    public readonly IntPtr Pointer = ++next;
    public int currentLand, biomeIndex, challengeId, maxIslands = 5;
    public readonly record struct Appearance(Item rulerItem);
    public Appearance player1Appearance, player2Appearance;
    public readonly record struct Status(Player.LockState lockState);
    public Status[] itemOfPowerStatuses = new Status[10];
    public Status? overrideStatus;
    public Status GetRulerItemStatus(Item item) => overrideStatus ?? itemOfPowerStatuses[(int)item];
}
internal sealed class GlobalSaveData
{
    public static GlobalSaveData _loaded = new();
    public int _currentCampaign, _currentChallenge;
    public List<CampaignSaveData> campaigns = Enumerable.Range(0, 10).Select(_ => new CampaignSaveData()).ToList();
}
internal sealed class Level : Component { public static bool isGenerating; }
internal sealed class Game
{
    public enum State { Playing, Paused }
    public State state;
    public bool InPlayableState = true;
    public int currentLand;
    public Player? _currentControllable, _secondaryControllable;
    public Rewired.Player _rewired = Rewired.ReInput.players.all[0], _secondRewired = Rewired.ReInput.players.all[1];
    public bool IsPlayerControllable(Player p) => p == _currentControllable || p == _secondaryControllable;
}
internal sealed class Kingdom
{
    public Player playerOne = new GameObject("P1").AddComponent<Player>();
    public Player playerTwo = new GameObject("P2").AddComponent<Player>();
}
internal sealed class Managers
{
    public static Managers _Inst = new();
    public Level _level = new GameObject("level").AddComponent<Level>();
    public Kingdom kingdom = new();
    public Game game = new();
    public Managers()
    {
        game._currentControllable = kingdom.playerOne;
        game._secondaryControllable = kingdom.playerTwo;
        kingdom.playerTwo.playerId = 1;
        kingdom.playerOne.ChangeSteed();
        kingdom.playerTwo.ChangeSteed();
    }
}
internal sealed class BiomeSpecificAssets
{
    public readonly List<ItemOfPower> itemsOfPower = [];
    public ItemOfPower GetItemOfPowerByType(Item type) => throw new InvalidOperationException();
}
internal sealed class BiomeData { public readonly BiomeSpecificAssets biomeSpecificAssets = new(); }
internal sealed class BiomeHolder
{
    public static BiomeHolder inst = new();
    public const int OakAndBirchBiomeIndex = 0, NorselandsBiomeIndex = 1, EgyptBiomeIndex = 2;
    public int BiomeIndex;
    public BiomeData[] biomeData = [new(), new(), new()];
    public BiomeSpecificAssets curBiomeAssets => biomeData[0].biomeSpecificAssets;
}
internal static class NetworkBigBoss { public static bool IsOnline, IsClientPresent; }
internal static class ProgramDirector
{
    public enum State { RunningGame, Other }
    public static State state;
    public static bool reloadingAfterLoadFailure;
}
internal static class IslandSaveData
{
    public static bool poppingObjectsToScene, isSavingGame;
    public static object? _currentlySavingIsland;
}
