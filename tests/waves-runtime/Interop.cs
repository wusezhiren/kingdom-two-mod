#pragma warning disable CS0649
using System.Reflection;
using UnityEngine;
using QueueList = Il2CppSystem.Collections.Generic.List<EnemyBlueprint>;

namespace HarmonyLib
{
    internal static class AccessTools
    {
        public static MethodInfo? DeclaredMethod(Type t, string n, Type[] args) => t.GetMethod(n, args);
    }
    internal sealed class HarmonyMethod
    {
        public HarmonyMethod(Type t, string n) { }
    }
    internal sealed class Harmony
    {
        public void Patch(MethodInfo target, HarmonyMethod prefix, HarmonyMethod postfix, HarmonyMethod finalizer) { }
    }
}
namespace Il2CppSystem.Collections.Generic
{
    internal sealed class List<T>(int capacity) : global::System.Collections.Generic.List<T>(capacity)
    {
        public readonly IntPtr Pointer = Component.Identity();
    }
}
namespace UnityEngine
{
    internal static class Time { public static int frameCount; }
    internal readonly record struct Scene(int handle) { public bool IsValid() => handle != 0; }
    internal sealed class GameObject { public Scene scene = new(1); }
    internal class Component
    {
        private static int next;
        public static IntPtr Identity() => ++next;
        public readonly IntPtr Pointer = Identity();
        public int GetInstanceID() => (int)Pointer;
        public GameObject gameObject = new();
        public bool isActiveAndEnabled = true;
        public ((float x, float y) position, int other) transform;
    }
}
internal enum Side { Left, Right }
internal enum WaveType { None, Regular, BossWave, Recovery, Retaliation, PortalDefence, EventWave, PortalProximity }
internal enum EnemyType
{
    TrollWeak, TrollMedium, ToughTroll, Ogre, Squid, Boss, KillerBoss, Stealer, BossWithStealer,
    GauntletBoss, Crusher, Knight, Archer, Object, Lurker
}
internal sealed class Wave { public WaveType type; }
internal sealed class EnemyBlueprint(EnemyType kind, uint id)
{
    public readonly IntPtr Pointer = Component.Identity();
    public EnemyType type = kind;
    public WaveType waveType;
    public uint waveID = id;
    public bool trollRetreatAtDawn;
}
internal sealed class Lurker { }
internal sealed class Enemy : Component
{
    public EnemyType _type;
    public Lurker? lurker = new();
    public T? GetComponent<T>() where T : class => lurker as T;
}
internal sealed class EnemyManager
{
    public bool isEndlessNight, isRedMoon;
    public Wave? debugWave;
    public Enemy? lurkerPrefab;
    public Enemy? resolved;
    public Enemy? GetPrefab(EnemyType type) => type == EnemyType.Lurker ? resolved : null;
    public bool SpawnWave(Wave wave, int day, int multiplier, int here, Side side, bool fallback) => false;
}
internal sealed class Portal : Component
{
    public bool Fail, Ignore;
    private QueueList queue = new(0);
    public QueueList _spawnQueue
    {
        get => queue;
        set { if (Fail) throw new InvalidOperationException(); if (!Ignore) queue = value; }
    }
}
internal sealed class Player { public bool hasLocalAuthority = true; }
internal sealed class Kingdom
{
    public Player playerOne = new();
    public float _campfireWorldPosition;
    public List<Portal> _portals = new();
}
internal sealed class Level : Component { public static bool isGenerating; }
internal sealed class Game
{
    public enum State { Playing, Menu }
    public State state;
    public int currentLand;
    public bool InPlayableState = true, playingOrInMenuWithClientOrIsClient = true;
}
internal sealed class TutorialManager
{
    public bool TutorialsEnabled;
    public static bool IsStartingTutorialComplete;
}
internal static class NetworkBigBoss { public static bool IsOnline, IsClientPresent; }
internal sealed class Managers
{
    public static Managers _Inst = new();
    public Level _level = new();
    public Game game = new();
    public EnemyManager enemies = new();
    public Kingdom kingdom = new();
    public TutorialManager tutorial = new();
}
internal static class IslandSaveData
{
    public static bool poppingObjectsToScene, isSavingGame;
    public static object? _currentlySavingIsland;
}
internal static class ProgramDirector
{
    public enum State { RunningGame, Other }
    public static State state;
    public static bool reloadingAfterLoadFailure;
}
internal sealed class BiomeHolder
{
    public static BiomeHolder inst = new();
    public const int OakAndBirchBiomeIndex = 0;
    public int BiomeIndex;
}
