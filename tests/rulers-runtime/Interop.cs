#pragma warning disable CS0649
using UnityEngine;
using Assets.Scripts.Rulers;
namespace UnityEngine
{
    internal static class Time { public static int frameCount; public static float timeSinceLevelLoad; }
    internal static class Application { public static bool isFocused = true; }
    internal class Object
    {
        public static Rider Instantiate(Rider prefab, Transform parent, bool retain) =>
            new(prefab.riderModel);
        public static void Destroy(GameObject target) => target.SetActive(false);
    }
    internal readonly record struct Scene(int handle) { public bool IsValid() => handle != 0; }
    internal sealed class GameObject(string name)
    {
        public readonly string Name = name;
        public Transform transform = new();
        public Rider? rider;
        public Scene scene = new(1);
        public bool activeSelf = true;
        public bool activeInHierarchy => activeSelf;
        public void SetActive(bool value) => activeSelf = value;
        private object? component;
        public T GetComponent<T>() where T : class => (rider as T ?? component as T)!;
        public T AddComponent<T>() where T : new()
        {
            var value = new T();
            component = value;
            return value;
        }
    }
    internal sealed class Transform
    {
        public Transform? parent;
        public void SetParent(Transform t, bool retain) => parent = t;
        public bool IsChildOf(Transform t) => parent == t;
    }
    internal sealed class Animator { public RuntimeAnimatorController? runtimeAnimatorController; }
}
internal enum MonarchType { King, Miriam, Alfred, Gebel, Zangetsu, Queen, Prince, Princess, Hooded, Unknown }
internal class RulerAbility
{
    public Player? player;
    public Animator? animator;
    public object? controllerInput;
    public bool isActiveAndEnabled = true;
    public float nextActivationTime;
    public bool CanCancel() => false;
    public virtual bool CanActivate() => true;
    public virtual void Activate() { }
    public void UpdateControllerInput() => controllerInput = player;
    public T? TryCast<T>() where T : class => this as T;
    public Type GetIl2CppType() => GetType();
}
internal sealed class AlfredRulerAbility : RulerAbility { }
internal sealed class ZangetsuRulerAbility : RulerAbility { }
internal sealed class GebelRulerAbility : RulerAbility { public Steed? steed; }
internal sealed class Rider
{
    private static int next;
    public readonly IntPtr Pointer = ++next;
    public readonly MonarchType riderModel;
    public readonly GameObject gameObject;
    public readonly Transform transform = new();
    public readonly Animator Animator = new();
    public readonly GameObject torch = new("torch");
    public readonly RulerAbility skill;
    public Rider(MonarchType model)
    {
        riderModel = model;
        gameObject = new("rider") { rider = this };
        skill = model switch
        {
            MonarchType.Miriam => new MiriamRulerAbility(),
            MonarchType.Alfred => new AlfredRulerAbility(),
            MonarchType.Gebel => new GebelRulerAbility(),
            MonarchType.Zangetsu => new ZangetsuRulerAbility(),
            _ => new RulerAbility()
        };
    }
    public T[] GetComponentsInChildren<T>(bool inactive) => new[] { skill }.Cast<T>().ToArray();
    public T? GetComponentInChildren<T>(bool inactive) where T : class => Animator as T;
}
internal sealed class RiderData
{
    public static RiderData Inst = new();
    public static bool blocked;
    public static bool TryGetRiderDLC(MonarchType model, out int dlc) { dlc = 0; return blocked; }
    public Rider? last;
    public Rider GetRiderPrefab(MonarchType model)
    {
        last = new(model);
        last.gameObject.scene = new(0);
        return last;
    }
}
internal sealed class Steed
{
    private static int next;
    public readonly IntPtr Pointer = ++next;
    public bool isActiveAndEnabled = true;
    public GameObject gameObject = new("steed");
    public Player? Rider;
    public Rider activeRider = new(MonarchType.King);
    public List<Rider> _steedRiders = [];
    public Dictionary<MonarchType, GameObject> _riderObjectPairs = [];
    public Transform transform = new();
    public Transform riderAnchor => transform;
    public void SetActiveRiderVisual(MonarchType model)
    {
        activeRider.gameObject.SetActive(false);
        activeRider = _riderObjectPairs[model].rider!;
        activeRider.gameObject.SetActive(true);
    }
}
internal sealed class Player
{
    private static int next;
    public readonly IntPtr Pointer = ++next;
    public bool isOnBoat, isInteractingWithTeleporter, IsPetrified, TunnelInput;
    public enum LockState { Restricted, Locked, Unlocked }
    public int playerId;
    public bool hasLocalAuthority = true, hasCrown = true, isActiveAndEnabled = true, fail;
    public GameObject gameObject = new("player");
    public Steed steed = new();
    public MonarchType model;
    public Rider _activeRider;
    public Player()
    {
        steed.Rider = this;
        _activeRider = steed.activeRider;
        steed._steedRiders.Add(_activeRider);
        steed._riderObjectPairs.Add(model, _activeRider.gameObject);
    }
    public void SetupPlayerModel() { if (fail) throw new InvalidOperationException(); }
    public void ResetAnimRefs() { }
}
internal sealed class CampaignSaveData
{
    public record struct Appearance(MonarchType model);
    public record struct Status(Player.LockState lockState);
    private static int next;
    public readonly IntPtr Pointer = ++next;
    public int challengeId, currentLand;
    public Appearance player1Appearance, player2Appearance;
    public Status status;
    public Status GetRulerStatus(MonarchType model) => status;
}
internal sealed class GlobalSaveData
{
    public static GlobalSaveData _loaded = new();
    public int _currentCampaign, _currentChallenge;
    public List<CampaignSaveData> campaigns = Enumerable.Range(0, 10).Select(_ => new CampaignSaveData()).ToList();
}
internal sealed class Kingdom { public Player playerOne = new(), playerTwo = new() { playerId = 1 }; }
internal sealed class Level { public static bool isGenerating; public GameObject gameObject = new("level"); public IntPtr Pointer = 7; }
internal sealed class Game
{
    public enum State { Playing, Other }
    public State state;
    public bool InPlayableState = true, playingOrInMenuWithClientOrIsClient = true;
    public bool IsPlayerControllable(Player player) => true;
    public int currentLand;
}
internal static class NetworkBigBoss { public static bool IsOnline, IsClientPresent; }
internal sealed class Managers
{
    public PoolManager pools = new();
    public static Managers _Inst = new();
    public Level _level = new();
    public Kingdom kingdom = new();
    public Game game = new();
}
internal static class ProgramDirector { public static bool reloadingAfterLoadFailure; }
internal static class IslandSaveData { public static bool poppingObjectsToScene, isSavingGame; public static object? _currentlySavingIsland; }
internal sealed class BiomeHolder
{
    public const int OakAndBirchBiomeIndex = 0, DeadlandsBiomeIndex = 2;
    public int BiomeIndex;
    public bool enabled = true;
    public bool IsBiomeEnabledForCampaign(int biome) => enabled && biome == DeadlandsBiomeIndex;
    public static BiomeHolder inst = new();
}
