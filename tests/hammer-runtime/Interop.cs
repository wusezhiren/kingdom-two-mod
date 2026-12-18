#pragma warning disable CS0649
using System.Reflection;
using UnityEngine;
using Item = ItemOfPower.ItemType;

namespace HarmonyLib
{
    internal static class AccessTools
    {
        public static MethodInfo? DeclaredMethod(Type type, string name, Type[] args) => type.GetMethod(name, args);
    }
    internal sealed class HarmonyMethod { public HarmonyMethod(Type t, string name) { } }
    internal sealed class Harmony
    {
        public List<string> Owners = new();
        public static Harmony? GetPatchInfo(MethodInfo m) => null;
        public void Patch(MethodInfo method, HarmonyMethod prefix) { }
    }
}
namespace Il2CppInterop.Runtime.Injection
{
    internal static class ClassInjector { public static void RegisterTypeInIl2Cpp<T>() { } }
}
namespace UnityEngine
{
    internal static class Time { public static int frameCount; public static float timeSinceLevelLoad = 12; }
    internal sealed class Transform
    {
        public Transform? parent;
        public bool IsChildOf(Transform t) => parent == t;
    }
    internal readonly record struct Scene(int handle) { public bool IsValid() => handle != 0; }
    internal sealed class Animator { public RuntimeAnimatorController? runtimeAnimatorController; }
    internal sealed class GameObject(string initialName = "")
    {
        public Scene scene = new(1);
        public string name = initialName;
        public Transform transform = new();
        private object? component;
        public T? GetComponent<T>() where T : class => component as T;
        public T AddComponent<T>() where T : class
        {
            component = typeof(T) == typeof(AnimationEventBroadcaster)
                ? new AnimationEventBroadcaster() : Activator.CreateInstance(typeof(T), (IntPtr)1);
            return (T)component!;
        }
    }
    public class MonoBehaviour
    {
        internal GameObject gameObject = new();
        internal Transform transform => gameObject.transform;
        internal bool isActiveAndEnabled = true;
        public MonoBehaviour(IntPtr pointer = default) { }
    }
}
namespace Rewired { internal sealed class Player { public IntPtr Pointer = 1; } }
internal class RulerAbility
{
    public Animator animator = new();
    public float nextActivationTime;
    public virtual bool CanActivate() => true;
    public bool CanCancel() => false;
    public virtual void Activate() { }
}
internal sealed class Steed { public Player Rider = null!; public Rider activeRider = new(); }
internal sealed class Rider : MonoBehaviour
{
    public MonoBehaviour Animator = new();
    public int riderModel;
    public GameObject torch = new();
}
internal sealed class Player : MonoBehaviour
{
    public int playerId, model;
    public IntPtr Pointer => playerId + 10;
    public Item equippedItemOfPower = Item.ThorItem;
    public Steed steed = new();
    public Rider _activeRider => steed.activeRider;
}
internal sealed class Kingdom { public Player playerOne = new(), playerTwo = new() { playerId = 1 }; }
internal sealed class Managers
{
    public static Managers _Inst = new();
    public Kingdom kingdom = new();
    public PoolManager pools = new();
}
internal class ItemOfPower : MonoBehaviour
{
    public enum ItemType { ThorItem, None }
    public Item itemType = Item.ThorItem;
    public Player _player = null!;
    public T? TryCast<T>() where T : class => this as T;
    public float remaining;
    public bool ready = true;
    public bool CanActivate() => ready;
    public float CooldownRemaining() => remaining;
}
internal sealed class ThorItem : ItemOfPower
{
    private static readonly MonoBehaviour prefab = new() { gameObject = new("strike") { scene = new(0) } };
    public MonoBehaviour _lightningStrikePrefab = prefab;
}
namespace Rulers
{
    internal sealed class ItemBasedRulerAbility : MonoBehaviour
    {
        public Player player;
        public Rider _rider;
        public MonoBehaviour animator;
        public GameObject _itemOfPowerHolder = new();
        public Rewired.Player controllerInput;
        public Item CurrentItemType = Item.ThorItem;
        public ItemOfPower CurrentItem = new ThorItem();
        public bool _isAbilityAnimationRunning, _channelingStarted, cancel, ready = true;
        public int activations, uses;
        public float nextActivationTime;
        public Action? duringActivate, duringEvent;
        public ItemBasedRulerAbility(Player p)
        {
            player = p;
            controllerInput = new() { Pointer = p.Pointer };
            p.steed.Rider = p;
            _rider = p._activeRider;
            animator = _rider.Animator;
            gameObject.name = "FiveIslandArtifactHost";
            transform.parent = p.transform;
            _itemOfPowerHolder.transform.parent = transform;
            CurrentItem.transform.parent = _itemOfPowerHolder.transform;
            CurrentItem._player = p;
        }
        public bool CanCancel() => cancel;
        public bool CanActivate() => ready;
        public void Activate()
        {
            activations++;
            _isAbilityAnimationRunning = true;
            duringActivate?.Invoke();
        }
        public void OnAnimUseItem()
        {
            uses++;
            duringEvent?.Invoke();
            CurrentItem.remaining = 8;
        }
    }
}
