// 测试替身只提供只读预览用到的 API。真实方法签名由插件构建校验。
namespace UnityEngine
{
    internal enum KeyCode { Q, W, E, LeftShift, RightShift }
    internal static class Input
    {
        internal static readonly HashSet<KeyCode> Keys = new();
        internal static bool GetKey(KeyCode key) => Keys.Contains(key);
    }
}
namespace Rewired
{
    internal static class ReInput
    {
        internal static bool isReady = true;
        internal static readonly Roster players = new();
    }
    internal sealed class Roster : Dictionary<int, Player>
    {
        internal int[] GetPlayerIds(bool includeSystem) => !includeSystem ? Keys.ToArray() : throw new Exception();
        internal Player GetPlayer(int id) => this[id];
    }
    internal sealed class Player(int number)
    {
        internal int id => number;
        internal readonly Devices controllers = new();
    }
    internal sealed class Devices
    {
        internal bool hasKeyboard;
        internal int joystickCount => Joysticks.Count;
        internal readonly List<Stick> Joysticks = new();
        internal bool ContainsController(Stick stick) => Joysticks.Contains(stick);
    }
    internal sealed class Stick(long pointer)
    {
        internal IntPtr Pointer => new(pointer);
        internal bool enabled = true, isConnected = true;
        internal GamepadTemplate? Template = new();
        internal GamepadTemplate? GetTemplate(Guid type) => type == GamepadTemplate.typeGuid ? Template : null;
    }
    internal class IGamepadTemplate
    {
        internal sealed class Element<T> { internal T value = default!; }
        internal readonly Element<bool> leftBumper = new(), rightBumper = new();
        internal readonly Element<float> leftTrigger = new(), rightTrigger = new();
    }
    internal sealed class GamepadTemplate : IGamepadTemplate
    {
        internal static readonly Guid typeGuid = Guid.NewGuid();
        internal T? TryCast<T>() where T : class => this as T;
    }
}
