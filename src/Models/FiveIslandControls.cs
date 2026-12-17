namespace KingdomThreeIslands.Models;

// 每位本地玩家持有一个实例。设备切换、暂停或失焦后以首次采样为基线。
internal sealed class FiveIslandControls
{
    [Flags]
    internal enum Action { None = 0, Monarch = 1, Mount = 2, Artifact = 4, Sprint = 8 }
    internal readonly record struct Pad(long Device, bool LB, float LT, bool RB, float RT);
    internal readonly record struct Frame(Action Pressed, Action Held, bool Gamepad)
    {
        internal bool Running => (Held & Action.Sprint) != 0;
        internal string Hint => Gamepad ? "LB 君主  LT 坐骑  RB 神器  RT 跑" : "Q 君主  W 坐骑  E 神器  Shift 跑";
    }

    private long? device;
    private Action keyboard, buttons;
    private bool usingPad, initialized;
    internal int MonarchPresses { get; private set; }
    internal int MountPresses { get; private set; }
    internal int ArtifactPresses { get; private set; }
    internal Action Latest { get; private set; }

    internal void Reset()
    {
        device = null;
        keyboard = buttons = Action.None;
        usingPad = initialized = false;
        MonarchPresses = MountPresses = ArtifactPresses = 0;
        Latest = Action.None;
    }

    private static bool Trigger(float value, bool held) => held ? value > 0.35f : value >= 0.65f;

    internal Frame Sample(Action keys, Pad? pad)
    {
        if (pad is { } raw && (!float.IsFinite(raw.LT) || !float.IsFinite(raw.RT))) pad = null;
        bool changed = device != pad?.Device;
        var next = Action.None;
        if (pad is { } p)
        {
            if (p.LB) next |= Action.Monarch;
            if (p.RB) next |= Action.Artifact;
            if (Trigger(p.LT, !changed && (buttons & Action.Mount) != 0)) next |= Action.Mount;
            if (Trigger(p.RT, !changed && (buttons & Action.Sprint) != 0)) next |= Action.Sprint;
        }
        // 刚接入时已经按住的技能必须先释放。键盘和手柄按住同一槽只算一次。
        var keyDown = initialized ? keys & ~keyboard : Action.None;
        var padDown = changed ? Action.None : next & ~buttons;
        var pressed = (keyDown | padDown) & ~(keyboard | (changed ? Action.None : buttons) | Action.Sprint);
        if (pressed != Action.None) Latest = pressed;
        if ((pressed & Action.Monarch) != 0) MonarchPresses++;
        if ((pressed & Action.Mount) != 0) MountPresses++;
        if ((pressed & Action.Artifact) != 0) ArtifactPresses++;
        if (pad == null || keyDown != 0) usingPad = false;
        else if (changed || padDown != 0) usingPad = true;
        initialized = true;
        device = pad?.Device;
        keyboard = keys;
        buttons = next;
        return new(pressed, keys | next, usingPad);
    }
}
