using Rewired;

namespace KingdomThreeIslands.Adapters;

// Match the live controllable to its Rewired player. This never changes device
// assignment, mappings, input state or a controller's last-active selection.
internal static class CampaignHudDevice
{
    internal enum Mode { Unknown, Keyboard, Gamepad }

    internal static bool IsGamepad(Player player) => Read(player) == Mode.Gamepad;

    internal static Mode Read(Player player)
    {
        try
        {
            if (player == null || !player.isActiveAndEnabled || !player.hasLocalAuthority ||
                !ReInput.isReady || player.Pointer == IntPtr.Zero) return Mode.Unknown;
            var managers = Managers._Inst;
            var game = managers?.game;
            if (game == null || !game.InPlayableState) return Mode.Unknown;
            bool first = game._currentControllable?.Pointer == player.Pointer;
            bool second = game._secondaryControllable?.Pointer == player.Pointer;
            if (first == second) return Mode.Unknown;
            var input = first ? game._rewired : game._secondRewired;
            var other = first ? game._secondRewired : game._rewired;
            if (input == null || input.Pointer == IntPtr.Zero ||
                other != null && (other.Pointer == input.Pointer || other.id == input.id) ||
                ReInput.players.GetPlayer(input.id)?.Pointer != input.Pointer) return Mode.Unknown;
            var devices = input.controllers;
            if (devices == null || devices.joystickCount > 1) return Mode.Unknown;
            bool keyboard = devices.hasKeyboard;
            var pad = devices.joystickCount == 1 ? devices.Joysticks[0] : null;
            foreach (int id in ReInput.players.GetPlayerIds(false))
            {
                if (id == input.id) continue;
                var peer = ReInput.players.GetPlayer(id)?.controllers;
                if (peer == null) continue;
                if (peer.hasKeyboard) keyboard = false;
                if (pad != null && peer.ContainsController(pad)) pad = null;
            }
            if (pad != null && (!pad.enabled || !pad.isConnected ||
                pad.GetTemplate(GamepadTemplate.typeGuid)?.TryCast<IGamepadTemplate>() == null)) pad = null;
            var last = devices.GetLastActiveController();
            Mode result;
            if (last != null)
            {
                if (!last.enabled || !last.isConnected || !devices.ContainsController(last)) return Mode.Unknown;
                result = last.type switch
                {
                    ControllerType.Joystick when pad != null && last.Pointer == pad.Pointer => Mode.Gamepad,
                    ControllerType.Keyboard or ControllerType.Mouse when keyboard => Mode.Keyboard,
                    _ => Mode.Unknown
                };
            }
            else result = keyboard ? Mode.Keyboard : pad != null ? Mode.Gamepad : Mode.Unknown;
            // A local join can replace the input pair while its getters run.
            if (managers != Managers._Inst || game != managers.game || !game.InPlayableState ||
                !player.isActiveAndEnabled || !player.hasLocalAuthority ||
                (first ? game._currentControllable : game._secondaryControllable)?.Pointer != player.Pointer ||
                (first ? game._rewired : game._secondRewired)?.Pointer != input.Pointer ||
                ReInput.players.GetPlayer(input.id)?.Pointer != input.Pointer) return Mode.Unknown;
            return result;
        }
        catch (Exception) { return Mode.Unknown; }
    }
}
