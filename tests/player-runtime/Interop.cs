#pragma warning disable CS0649
using System.Reflection;
using UnityEngine;

namespace HarmonyLib
{
    internal static class AccessTools
    {
        public static MethodInfo? DeclaredMethod(Type type, string name, Type[] args) => type.GetMethod(name, args);
    }
    internal sealed class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    internal sealed class Harmony { public void Patch(MethodInfo method, HarmonyMethod postfix) { } }
}
namespace UnityEngine
{
    internal static class Time { public static int frameCount; public static float timeScale = 1, time = 10; public static float timeSinceLevelLoad => time; }
    internal static class Application { public static bool isFocused = true; }
    internal readonly record struct Scene(int handle) { public bool IsValid() => handle != 0; }
    internal sealed class GameObject(string name)
    {
        public string Name = name;
        public Scene scene = new(1);
        private object? component;
        public T? GetComponent<T>() where T : class => component as T;
        public T AddComponent<T>() where T : new()
        {
            var value = new T();
            component = value;
            return value;
        }
    }
    internal sealed class Animator { public RuntimeAnimatorController? runtimeAnimatorController; }
    internal enum KeyCode { Q, W, E, LeftShift, RightShift }
    internal static class Input
    {
        public static KeyCode[] keys = [];
        public static bool GetKey(KeyCode key) => keys.Contains(key);
    }
    internal class Component
    {
        private static int next;
        public IntPtr Pointer = ++next;
        public bool isActiveAndEnabled = true;
        public T? TryCast<T>() where T : class => this as T;
        public Type GetIl2CppType() => GetType();
        public List<RulerAbility> children = new();
        public T[] GetComponentsInChildren<T>(bool all) => children.OfType<T>().ToArray();
    }
}
namespace Rewired
{
    internal static class ReInput
    {
        public static bool isReady = true;
        public static Players players = new();
    }
    internal sealed class Players
    {
        public Player[] inputs = [new(7), new(3)];
        public int[] GetPlayerIds(bool all) => inputs.Select(i => i.id).ToArray();
        public Player GetPlayer(int id) => inputs.Single(i => i.id == id);
    }
    internal sealed class Player(int number) : Component
    {
        public int id = number;
        public Devices controllers = new();
    }
    internal sealed class Devices
    {
        public bool hasKeyboard;
        public int joystickCount => Joysticks.Count;
        public List<Stick> Joysticks = new();
        public bool ContainsController(Stick stick) => Joysticks.Contains(stick);
    }
    internal sealed class Stick : Component
    {
        public bool enabled = true, isConnected = true;
        public IGamepadTemplate mapping = new();
        public IGamepadTemplate GetTemplate(Guid guid) => mapping;
    }
    internal static class GamepadTemplate { public static Guid typeGuid; }
    internal sealed class Control<T> { public T value = default!; }
    internal sealed class IGamepadTemplate : Component
    {
        public Control<bool> leftBumper = new(), rightBumper = new();
        public Control<float> leftTrigger = new(), rightTrigger = new();
    }
}
internal enum MonarchType { Miriam, Gebel, Alfred, Zangetsu, King }
internal enum SteedType { P1Griffin, P2Griffin, Lizard, CatCart, DayNight, Sleipnir, Cerberus, Other }
internal sealed class Steed : Component
{
    public Rider? activeRider;
    public SteedType steedType;
    public Player? Rider;
    public float Stamina = 10;
    public bool IsTired, busy;
    public bool IsAbilityInProgress() => busy;
    public SteedAbility[] steedAbilities = [];
}
internal sealed class SteedAbility : Component
{
    public Steed? _steed;
    public Player? _rider;
    public bool IsAutomaticAbility, IsAbilityInProgress, CanActivateStanding, IsAbilityReady = true;
    public float _nextActivationTime, _staminaCost = 5;
    public int calls;
    public void Activate() => calls++;
}
internal sealed class Rider : Component { public MonarchType riderModel; public GameObject torch = new("torch"), gameObject = new("rider"); }
internal class RulerAbility : Component
{
    public Player? player;
    public Rewired.Player? controllerInput;
    public Animator animator = new();
    public bool allowed = true, cancel;
    public int calls, cancels;
    public int binds;
    public void UpdateControllerInput()
    {
        binds++;
        var game = Managers._Inst.game;
        controllerInput = game._currentControllable == player ? game._rewired :
            game._secondaryControllable == player ? game._secondRewired : null;
    }
    public float nextActivationTime;
    public virtual bool CanActivate() => allowed;
    public bool CanCancel() => cancel;
    public virtual void Activate() => calls++;
    public void CancelRulerAbility() => cancels++;
}
internal sealed class ItemOfPower
{
    public enum ItemType { ThorItem, StaffOfRa, HephaestusHammer, HeimdalItem, HelItem, FlailOfAnubus, None }
    public ItemType itemType;
    public Player? _player;
    public float remaining;
    public bool allowed = true;
    public float CooldownRemaining() => remaining;
    public bool CanActivate() => allowed;
}
namespace Rulers
{
    internal sealed class ItemBasedRulerAbility : RulerAbility
    {
        public Rider? _rider;
        public ItemOfPower.ItemType CurrentItemType;
        public ItemOfPower CurrentItem = new();
    }
}
internal sealed class Player : Component
{
    public int playerId;
    public bool hasLocalAuthority = true, hasCrown = true, IsPetrified, isOnBoat, isInteractingWithTeleporter,
        TunnelInput, IsStationary, IsTired;
    public Steed steed = new();
    public Rider _activeRider = new();
    public MonarchType model;
    public ItemOfPower.ItemType equippedItemOfPower;
    public void IControllable_ReceiveInput(Rewired.Player input) { }
}
internal sealed class Kingdom { public Player playerOne = new(), playerTwo = new() { playerId = 1 }; }
internal sealed class Level { public static bool isGenerating; }
internal sealed class Game
{
    public Player? _currentControllable, _secondaryControllable;
    public Rewired.Player? _rewired, _secondRewired;
    public enum State { Playing, Menu }
    public State state;
    public bool InPlayableState = true, playingOrInMenuWithClientOrIsClient = true, blocked;
    public int currentLand;
    public bool IsPlayerControllable(Player p) => !blocked;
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
internal static class ProgramDirector
{
    public enum State { RunningGame, Other }
    public static State state;
    public static bool reloadingAfterLoadFailure;
}
internal static class IslandSaveData { public static bool poppingObjectsToScene, isSavingGame; }
internal sealed class BiomeHolder
{
    public const int OakAndBirchBiomeIndex = 0;
    public int BiomeIndex;
    public static BiomeHolder inst = new();
}
