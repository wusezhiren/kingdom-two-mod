using UnityEngine;
using UnityEngine.SceneManagement;

// 仅提供原生字段及场景枚举。玩家解析、日历与失效判定均由实际适配器执行。
namespace UnityEngine.SceneManagement
{
    internal readonly record struct Scene(int handle, bool isLoaded = true, bool Valid = true)
    {
        internal bool IsValid() => Valid;
    }

    internal static class SceneManager
    {
        internal static Scene Active = new(7);
        internal static Scene GetActiveScene() => Active;
    }
}

namespace UnityEngine
{
    internal static class Time { internal static float timeScale = 1; }
    internal enum FindObjectsInactive { Exclude }
    internal enum FindObjectsSortMode { None }
    internal static class Object
    {
        internal static int Scans;
        internal static Player[] Players = [];
        internal static T[] FindObjectsByType<T>(FindObjectsInactive inactive, FindObjectsSortMode sort)
        {
            Scans++;
            return Players.Where(p => p.gameObject.activeInHierarchy).OfType<T>().ToArray();
        }
    }

    internal class Behaviour
    {
        internal bool enabled = true;
        internal bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy;
        internal readonly GameObject gameObject = new();
    }
    internal sealed class GameObject
    {
        internal bool activeInHierarchy = true;
        internal Scene scene = SceneManager.Active;
    }
    internal sealed class Transform { internal (float x, float y) position; }
}

internal static class ProgramDirector
{
    internal enum State { RunningGame, LoadingMainScene }
    internal static State state = State.RunningGame;
}

internal sealed class Managers
{
    internal static Managers _Inst = new();
    internal Game game = new();
    internal Level _level = new();
    internal Kingdom kingdom = new();
    internal Director director = new();
}

internal sealed class Level : Behaviour
{
    internal static bool _isGenerating_k__BackingField;
    internal int Id = 101;
    internal Action? DuringRead;
    internal int GetInstanceID()
    {
        DuringRead?.Invoke();
        return Id;
    }
}

internal static class IslandSaveData { internal static bool _poppingObjectsToScene_k__BackingField; }
internal sealed class Game : Behaviour
{
    internal enum State { Playing, NetworkClientPlaying, Menu, SailingAway, Intro }
    internal State state = State.Playing;
    internal bool InPlayableState = true;
    internal int _currentLand_k__BackingField = 3;
    internal readonly Divider _dividerInterface_k__BackingField = new();
    internal readonly Behaviour _secondCameraComponent = new() { enabled = false };
}

internal sealed class Divider : Behaviour
{
    internal readonly Behaviour targetImageRef = new() { enabled = false };
}

internal sealed class Kingdom : Behaviour
{
    internal Player playerOne = new(0, 124);
    internal Player playerTwo = new(1, -32) { enabled = false };
}

internal sealed class Player(int id, float x) : Behaviour
{
    internal int playerId = id;
    internal bool hasLocalAuthority = true;
    internal readonly Transform transform = new() { position = (x, 0) };
}

internal enum Season { Spring, Summer, Autumn, Winter }
internal sealed class Director : Behaviour
{
    internal bool _playing = true;
    internal int _islandDays = 14;
    internal Season _currentSeason = Season.Autumn;
}
