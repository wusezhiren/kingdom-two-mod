#pragma warning disable CS0649
using UnityEngine;

namespace UnityEngine
{
    internal static class Time { public static float timeScale = 1, timeSinceLevelLoad; public static int frameCount; }
    internal static class Application { public static bool isFocused = true; }
    internal enum KeyCode { E, W, Q }
    internal static class Input { public static bool GetKey(KeyCode k) => false; }
    internal sealed class Renderer { public bool enabled = true, isVisible = true; }
    internal sealed class GameObject
    {
        internal string name = "FiveIslandArtifactHost";
        internal bool activeInHierarchy = true;
        internal Renderer r = new();
        internal T GetComponent<T>() where T : new() => new();
        internal T[] GetComponentsInChildren<T>(bool inactive) => new[] { r }.OfType<T>().ToArray();
    }
}
internal sealed class Pool
{
    internal List<GameObject> _activeCache = new();
    internal static Pool instance = new();
    internal static Pool GetPoolFromPrefabAsset(GameObject g) => instance;
}
internal sealed class Level { public IntPtr Pointer = new(1); public static bool isGenerating; }
internal static class IslandSaveData
{
    public static bool isSavingGame, poppingObjectsToScene;
    public static object? _currentlySavingIsland;
}
internal static class ProgramDirector { public enum State { RunningGame } public static State state; }
internal sealed class Game
{
    public enum State { Playing }
    public State state;
    public int currentLand;
    public bool InPlayableState = true;
    public bool IsPlayerControllable(Player p) => true;
}
internal sealed class Kingdom { public Player playerOne = new(); public Player? playerTwo; }
internal sealed class Managers
{
    public static Managers _Inst = new();
    public Kingdom kingdom = new();
    public Level _level = new();
    public Game game = new();
}
internal sealed class Player
{
    public int playerId;
    public bool isActiveAndEnabled = true, hasCrown = true, IsStationary = true;
    public bool IsPetrified, isOnBoat, TunnelInput, isInteractingWithTeleporter;
    public enum PayState { None }
    public PayState _payState;
    public object? _completingPayable;
    public Rulers.ItemBasedRulerAbility host;
    public Player() => host = new() { player = this };
    public T[] GetComponentsInChildren<T>(bool inactive) => new[] { host }.OfType<T>().ToArray();
}
internal sealed class LightningStrike { public GameObject gameObject = new(); }
internal sealed class ThorItem
{
    public LightningStrike _lightningStrikePrefab = new();
    public T? TryCast<T>() where T : class => this as T;
    public bool isActiveAndEnabled = true;
    public bool CanActivate() => true;
    public float remaining;
    public float CooldownRemaining() => remaining;
}
namespace Rulers
{
    internal sealed class ItemBasedRulerAbility
    {
        public GameObject gameObject = new();
        public Player player = null!;
        public bool isActiveAndEnabled = true, _channelingStarted, _isAbilityAnimationRunning;
        public float nextActivationTime;
        public ThorItem CurrentItem = new();
        public bool CanCancel() => false;
        public bool CanActivate() => true;
    }
}
