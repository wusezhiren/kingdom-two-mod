#pragma warning disable CS0649
namespace Rewired
{
    internal enum ControllerType { Keyboard, Mouse, Joystick, Custom }
    internal class Controller
    {
        private static int next;
        public IntPtr Pointer = ++next;
        public bool enabled = true, isConnected = true;
        public ControllerType type;
    }
    internal sealed class Joystick : Controller
    {
        public bool supported = true;
        public IGamepadTemplate? GetTemplate(Guid guid) => supported ? new() : null;
    }
    internal sealed class IGamepadTemplate { public T? TryCast<T>() where T : class => this as T; }
    internal static class GamepadTemplate { public static Guid typeGuid; }
    internal sealed class Devices
    {
        public bool hasKeyboard;
        public List<Joystick> Joysticks = [];
        public List<Controller> assigned = [];
        public Controller? last;
        public Action? BeforeLast;
        public int joystickCount => Joysticks.Count;
        public Controller? GetLastActiveController() { BeforeLast?.Invoke(); return last; }
        public bool ContainsController(Controller controller) => assigned.Contains(controller) || Joysticks.Contains(controller);
    }
    internal sealed class Player(int id)
    {
        private static int next;
        public IntPtr Pointer = ++next;
        public int id = id;
        public Devices controllers = new();
    }
    internal sealed class Players : Dictionary<int, Player>
    {
        public Player? GetPlayer(int id) => TryGetValue(id, out var value) ? value : null;
        public int[] GetPlayerIds(bool all) => Keys.ToArray();
    }
    internal static class ReInput { public static bool isReady = true; public static Players players = []; }
}
internal sealed class Player(int id)
{
    public IntPtr Pointer = id;
    public bool isActiveAndEnabled = true, hasLocalAuthority = true;
}
internal sealed class Game
{
    public bool InPlayableState = true;
    public Player? _currentControllable, _secondaryControllable;
    public Rewired.Player? _rewired, _secondRewired;
}
internal sealed class Managers { public static Managers _Inst = new(); public Game game = new(); }
