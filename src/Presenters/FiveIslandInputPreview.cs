using Rewired;
using UnityEngine;
using Controls = KingdomThreeIslands.Models.FiveIslandControls;
using Command = KingdomThreeIslands.Models.FiveIslandControls.Action;

namespace KingdomThreeIslands.Presenters;

// 只读取当前分配，不占用菜单输入，也不根据手柄连接次序猜 P1/P2。
internal sealed class FiveIslandInputPreview
{
    private sealed class Row
    {
        internal readonly Controls Controls = new();
        internal int? Player;
        internal long? Device;
        internal bool HasKeyboard;
        internal string Hint = "", Feedback = "";
        private Controls.Frame? last;
        internal Command Pressed => last?.Pressed ?? Command.None;
        internal bool PadConfirm => last is { Pressed: Command.Mount, Gamepad: true };

        internal void Clear(string message = "")
        {
            Controls.Reset();
            Player = null;
            Device = null;
            HasKeyboard = false;
            last = null;
            Hint = message;
            Feedback = "";
        }

        internal void Show(int? id, Command keys, Controls.Pad? pad, bool keyboard)
        {
            if (Player != id || Device != pad?.Device || HasKeyboard != keyboard) Clear();
            Player = id;
            Device = pad?.Device;
            HasKeyboard = keyboard;
            var frame = Controls.Sample(keys, pad);
            if (last == frame) return;
            last = frame;
            if (id == null)
            {
                Hint = "试航键盘 · 共享设备";
                Feedback = "Q/E 选岛   F8 确认";
                return;
            }
            Hint = $"ID {id}  {frame.Hint}";
            var latest = Controls.Latest;
            string Mark(Command command) => (latest & command) != 0 ? "›" : "";
            Feedback = $"{Mark(Command.Monarch)}君主 {Controls.MonarchPresses}  " +
                $"{Mark(Command.Mount)}坐骑 {Controls.MountPresses}  " +
                $"{Mark(Command.Artifact)}神器 {Controls.ArtifactPresses}" + (frame.Running ? "  奔跑中" : "");
        }
    }

    private readonly Row[] rows = { new(), new() };
    private bool unavailable;
    internal string Hint(int row) => rows[row].Hint;
    internal string Feedback(int row) => rows[row].Feedback;
    // 确认只跟随最近一次移动光标的玩家及其设备分配，不跟随面板行号。
    private (int? Player, long? Device, bool Keyboard)? selector;
    internal Command Navigation { get; private set; }
    internal int? Selector => selector?.Player;
    internal bool SharedSelection => selector is { Player: null, Keyboard: true };
    internal void CancelSelection() => selector = null;

    private void UpdateNavigation(bool keyboardConfirm)
    {
        var first = rows[0];
        var second = rows[1];
        if (selector != (first.Player, first.Device, first.HasKeyboard) &&
            selector != (second.Player, second.Device, second.HasKeyboard)) selector = null;
        // F8 已经由入口检查绑定与按下边沿。同帧有其他操作时不移动也不确认。
        if (keyboardConfirm)
        {
            if (selector is { Keyboard: true } && first.Pressed == Command.None && second.Pressed == Command.None)
                Navigation = Command.Mount;
            return;
        }
        if ((first.Pressed == Command.None) == (second.Pressed == Command.None)) return;
        var row = first.Pressed != Command.None ? first : second;
        var source = (row.Player, row.Device, row.HasKeyboard);
        if (row.Pressed is Command.Monarch or Command.Artifact) selector = source;
        else if (!row.PadConfirm || selector != source) return;
        Navigation = row.Pressed;
    }

    internal void Tick(bool keyboardConfirm = false)
    {
        Navigation = Command.None;
        if (unavailable) return;
        try { Read(); UpdateNavigation(keyboardConfirm); }
        catch (Exception)
        {
            unavailable = true;
            CancelSelection();
            rows[0].Clear("输入读取失败，请重新打开预览");
            rows[1].Clear();
        }
    }

    private static Command Keyboard()
    {
        var result = Command.None;
        if (Input.GetKey(KeyCode.Q)) result |= Command.Monarch;
        if (Input.GetKey(KeyCode.W)) result |= Command.Mount;
        if (Input.GetKey(KeyCode.E)) result |= Command.Artifact;
        if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) result |= Command.Sprint;
        return result;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Read()
    {
        if (!ReInput.isReady) { rows[0].Clear("等待输入设备"); rows[1].Clear(); return; }
        var players = ReInput.players;
        var ids = players.GetPlayerIds(false);
        // 启动页可能给多位玩家分配同一个键盘。仅在无手柄时允许匿名试航。
        int keyboards = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            var player = players.GetPlayer(ids[i]);
            if (player == null || player.id != ids[i] || player.controllers.joystickCount != 0)
            {
                keyboards = 0;
                break;
            }
            if (player.controllers.hasKeyboard) keyboards++;
        }
        if (keyboards > 1)
        {
            rows[0].Show(null, Keyboard(), null, true);
            rows[1].Clear();
            return;
        }
        int used = 0;
        for (int i = 0; i < ids.Length && used < rows.Length; i++)
        {
            var player = players.GetPlayer(ids[i]);
            if (player == null || player.id != ids[i]) continue;
            var devices = player.controllers;
            bool keyboard = devices.hasKeyboard;
            if (!keyboard && devices.joystickCount == 0) continue;
            var row = rows[used++];
            if (devices.joystickCount > 1) { row.Clear($"ID {ids[i]} 分配了多个手柄"); continue; }
            var stick = devices.joystickCount == 1 ? devices.Joysticks[0] : null;
            bool conflict = false;
            for (int j = 0; j < ids.Length; j++)
            {
                if (i == j) continue;
                var other = players.GetPlayer(ids[j]).controllers;
                if (other.hasKeyboard) keyboard = false;
                if (stick != null && other.ContainsController(stick)) conflict = true;
            }
            if (conflict) { row.Clear($"ID {ids[i]} 手柄归属冲突"); continue; }
            Controls.Pad? pad = null;
            if (stick != null && stick.enabled && stick.isConnected)
            {
                var template = stick.GetTemplate(GamepadTemplate.typeGuid)?.TryCast<IGamepadTemplate>();
                if (template != null)
                    pad = new(stick.Pointer.ToInt64(), template.leftBumper.value, template.leftTrigger.value,
                        template.rightBumper.value, template.rightTrigger.value);
            }
            if (pad == null && !keyboard) { row.Clear($"ID {ids[i]} 等待独立设备"); continue; }
            row.Show(ids[i], keyboard ? Keyboard() : Command.None, pad, keyboard);
        }
        if (used == 0) rows[used++].Clear("等待分配键盘或手柄");
        while (used < rows.Length) rows[used++].Clear();
    }
}
