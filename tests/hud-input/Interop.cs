// 控制器和布局直接链接生产源码。此处只替代宿主 API、时钟及采集输入。
namespace KingdomThreeIslands.Hud
{
    internal static class Environment { internal static long TickCount64 = 10000; }
}
namespace KingdomThreeIslands.Adapters
{
    internal static class CampaignHudContext
    {
        internal readonly record struct Frame(int Scene, int Level, float PlayerX, float? SecondX, string Calendar,
            Player FirstPlayer = null!, Player? SecondPlayer = null);
        internal static int Reads;
        internal static Frame Current = new(7, 101, 0, null, "第1岛");
        internal static bool Ready = true;
        internal static bool TryRead(out Frame frame, out string stage)
        {
            Reads++;
            stage = "player";
            frame = Current;
            return Ready;
        }
    }
    internal static class CampaignCooldowns
    {
        internal readonly record struct Slot(string Key, string Name, float Remaining, float Progress, bool Equipped);
        internal static Slot[] Read(Player p) => p?.Skills ?? [];
    }
    internal static class CampaignHudDevice
    {
        internal static bool IsGamepad(Player p) => p.Gamepad;
    }
    internal static class CampaignPlayerStatus
    {
        internal readonly record struct Snapshot(string Wallet, string Mount);
        internal struct MountSample { }
        internal static Snapshot Read(Player? p, ref MountSample previous) => p?.Status ?? default;
    }
    internal static class CampaignPopulation
    {
        internal static readonly List<int> Scans = [];
        internal static string[] Read(int scene)
        {
            Scans.Add(scene);
            return [$"人口 {Scans.Count}", "工匠", "弓手"];
        }
    }
    internal static class CampaignLandmarks
    {
        internal static readonly List<int> Scans = [];
        internal static Action? DuringScan;
        internal static (string Label, float X)[] Points = [];
        internal static (string Label, float X)[] Read(int scene)
        {
            Scans.Add(scene);
            DuringScan?.Invoke();
            return Points;
        }
    }
}

internal sealed class Player
{
    internal bool Gamepad;
    internal KingdomThreeIslands.Adapters.CampaignCooldowns.Slot[] Skills = [];
    internal KingdomThreeIslands.Adapters.CampaignPlayerStatus.Snapshot Status;
}
internal static class Level { internal static bool isGenerating; }
internal static class ProgramDirector
{
    internal enum State { RunningGame, Menu }
    internal static State state = State.RunningGame;
}
internal sealed class Managers
{
    internal static readonly Managers _Inst = new();
    internal readonly Game game = new();
}
internal sealed class Game
{
    internal enum State { Playing, NetworkClientPlaying, Paused }
    internal State state = State.Playing;
}

namespace UnityEngine
{
    internal static class Application { internal static bool isFocused = true; }
    internal static class Time { internal static float timeScale = 1; }
    internal static class Screen { internal static int width = 1440, height = 720; }
    internal enum KeyCode { F6, F7, LeftShift, RightShift }
    internal static class Input
    {
        internal static KeyCode[] Down = [], Held = [];
        internal static bool GetKeyDown(KeyCode key) => Down.Contains(key);
        internal static bool GetKey(KeyCode key) => Held.Contains(key);
    }
    internal enum EventType { Layout, Repaint }
    internal sealed class Event
    {
        internal static readonly Event current = new();
        internal EventType type = EventType.Repaint;
    }
    internal readonly record struct Rect(float x, float y, float width, float height);
    internal readonly record struct Color(float r, float g, float b, float a = 1)
    {
        internal static Color white => new(1, 1, 1);
    }
    internal readonly record struct Matrix4x4(int Value)
    {
        internal static Matrix4x4 identity => new(1);
    }
    internal sealed class Texture2D { internal static readonly Texture2D whiteTexture = new(); }
    internal static class GUI
    {
        internal static readonly List<Rect> Boxes = [];
        internal static readonly List<Rect> Bars = [];
        internal static readonly List<Rect> Tracks = [];
        internal readonly record struct Draw(Rect Rect, string Text, Color Color, TextAnchor Align, int Size)
        {
            internal bool Shadow => Color is { r: 0, g: 0, b: 0 };
        }
        internal static readonly List<Draw> Draws = [];
        internal static IEnumerable<Draw> Labels => Draws.Where(l => !l.Shadow);
        internal static bool ThrowOnDraw;
        internal static readonly GUISkin skin = new();
        internal static Color color = new(.3f, .2f, .1f), backgroundColor = new(.4f, .5f, .6f), contentColor = new(.7f, .8f, .9f);
        internal static Matrix4x4 matrix = new(77);
        internal static int depth = 37;
        internal static void Box(Rect rect, string value) => Boxes.Add(rect);
        internal static void DrawTexture(Rect rect, Texture2D texture)
        {
            if (texture != Texture2D.whiteTexture || color.a <= 0 || rect.width <= 0 || rect.height <= 0)
                throw new InvalidOperationException("invalid cooldown bar");
            (color.a < 1 ? Tracks : Bars).Add(rect);
        }
        internal static void Label(Rect rect, string value, GUIStyle? style)
        {
            if (ThrowOnDraw) throw new InvalidOperationException("draw failed");
            if (style?.normal.background != null)
            {
                if (value != string.Empty || style.background || rect.height > 5)
                    throw new InvalidOperationException("unexpected opaque HUD panel");
                DrawTexture(rect, style.normal.background);
                return;
            }
            if (style == null || style.background || style.wordWrap || style.font == null ||
                style.normal.textColor != Color.white || contentColor != Color.white ||
                matrix != Matrix4x4.identity || color.a <= 0)
                throw new InvalidOperationException("expected transparent, unwrapped HUD with neutral GUI transform");
            Draws.Add(new(rect, value, color, style.alignment, style.fontSize));
        }
    }
    internal sealed class GUISkin
    {
        internal readonly GUIStyle label = new() { background = true };
        internal readonly Font font = new();
    }
    internal enum TextAnchor { MiddleLeft, MiddleRight }
    internal sealed class GUIStyle
    {
        internal GUIStyle() { }
        internal GUIStyle(GUIStyle template) { font = template.font; background = template.background; }
        internal bool background;
        internal Font? font;
        internal int fontSize;
        internal bool wordWrap;
        internal TextAnchor alignment;
        internal readonly GUIStyleState normal = new();
    }
    internal sealed class GUIStyleState { internal Color textColor; internal Texture2D? background; }
    internal sealed class Font : Object
    {
        internal string missing = "";
        internal bool HasCharacter(char c) => !missing.Contains(c);
        internal static Font CreateDynamicFontFromOSFont(string name, int size) => new();
    }
    internal static class Resources { internal static T[] FindObjectsOfTypeAll<T>() => []; }
    internal static class Mathf { internal static int RoundToInt(float value) => (int)MathF.Round(value); }
    public class Object { internal static void Destroy(Object obj) { } }
    public class MonoBehaviour : Object { protected MonoBehaviour(IntPtr ptr) { } }
}
namespace BepInEx
{
    internal sealed class BepInPlugin : Attribute
    {
        internal BepInPlugin(string guid, string name, string version) { }
    }
    internal sealed class Configuration
    {
        internal Configuration Bind(string section, string name, bool value, string description) => this;
        internal bool Value => false;
    }
}
namespace BepInEx.Logging
{
    internal sealed class ManualLogSource
    {
        internal readonly List<string> Warnings = [];
        internal void LogInfo(string value) { }
        internal void LogWarning(string value) => Warnings.Add(value);
    }
}
namespace BepInEx.Unity.IL2CPP
{
    public abstract class BasePlugin
    {
        internal Configuration Config { get; } = new();
        internal Logging.ManualLogSource Log { get; } = new();
        internal T AddComponent<T>() => throw new NotSupportedException();
        public abstract void Load();
        public abstract bool Unload();
    }
}
namespace Il2CppInterop.Runtime.Attributes
{
    internal sealed class HideFromIl2Cpp : Attribute;
}
