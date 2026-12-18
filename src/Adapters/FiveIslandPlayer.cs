using HarmonyLib;
using UnityEngine;
using Rewired;
using Controls = KingdomThreeIslands.Models.FiveIslandControls;
using Command = KingdomThreeIslands.Models.FiveIslandControls.Action;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;
using Item = ItemOfPower.ItemType;
using Artifact = Rulers.ItemBasedRulerAbility;

namespace KingdomThreeIslands.Adapters;

// The game supplies the exact (character, input) pair. Never infer a player's device
// from connection order or install a remap on a shared Rewired profile.
internal sealed class FiveIslandPlayer(V voyage, Func<bool> verified, Action<string> trace) : IDisposable
{
    private static FiveIslandPlayer? active;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly Row[] rows = [new(), new()];
    private Level? level;
    private bool disposed, busy;
    internal int Requests { get; private set; }
    internal bool Active => active == this && !disposed;
    internal string Hint(int index) => rows[index].Hint;

    private sealed class Row
    {
        internal readonly Controls Input = new();
        internal int Frame = -1;
        internal string Hint = "";
        internal (IntPtr Player, IntPtr Input, IntPtr Other, long? Pad, bool Keyboard, IntPtr Steed,
            IntPtr Rider, Item Artifact) Identity;
        internal void Reset() { Frame = -1; Hint = ""; Input.Reset(); }
    }

    internal static void Install(Harmony hooks)
    {
        var input = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.IControllable_ReceiveInput),
            [typeof(Rewired.Player)]);
        if (input == null || input.MetadataToken != 0x0600681e ||
            input.Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858"))
            throw new NotSupportedException();
        hooks.Patch(input, postfix: new HarmonyMethod(typeof(FiveIslandPlayer), nameof(Receive)));
#if PROFILE_DRILL && PRIVATE_BLOCK_DRILL
        FiveIslandHammer.Install(hooks);
#endif
    }

    internal bool Activate()
    {
        if (disposed || active != null || thread != Environment.CurrentManagedThreadId) return false;
        try
        {
            voyage.RequireActiveIsland(voyage.Capture().Owner, voyage.Current);
            level = Managers._Inst._level;
            if (!Current() || active != null) return false;
            active = this;
            return true;
        }
        catch (Exception) { return false; }
    }

    private bool Current()
    {
        if (disposed || !verified() || disposed) return false;
        var m = Managers._Inst;
        return level != null && m?._level == level && m.game.currentLand == voyage.Current - 1 &&
            !NetworkBigBoss.IsOnline && !NetworkBigBoss.IsClientPresent && m.game.state == Game.State.Playing &&
            m.game.InPlayableState && ProgramDirector.state == ProgramDirector.State.RunningGame &&
            BiomeHolder.inst?.BiomeIndex == BiomeHolder.OakAndBirchBiomeIndex && !Level.isGenerating &&
            !IslandSaveData.poppingObjectsToScene && !IslandSaveData.isSavingGame &&
            !ProgramDirector.reloadingAfterLoadFailure;
    }

    internal static void Receive(Player __instance, Rewired.Player __0)
    {
        var session = active;
        if (session == null || session.thread != Environment.CurrentManagedThreadId || session.busy) return;
        session.busy = true;
        try
        {
            if (!Application.isFocused || !(Time.timeScale > 0) || !ReInput.isReady || !session.Current())
            {
                foreach (var row in session.rows) row.Reset();
                return;
            }
            session.Sample(__instance, __0);
        }
        catch (Exception)
        {
            foreach (var row in session.rows) row.Reset();
        }
        finally { session.busy = false; }
    }

    private static bool Local(Player p) => p != null && p.isActiveAndEnabled && p.hasLocalAuthority &&
        p.hasCrown && !p.IsPetrified && !p.isOnBoat && !p.isInteractingWithTeleporter &&
        !p.TunnelInput && Managers._Inst.game.IsPlayerControllable(p);

    private static bool Owns(Player p, Rewired.Player input, bool split)
    {
        var game = Managers._Inst.game;
        bool first = game._currentControllable?.Pointer == p.Pointer;
        bool second = game._secondaryControllable?.Pointer == p.Pointer;
        if (first == second || input.Pointer == IntPtr.Zero ||
            (first ? game._rewired : game._secondRewired)?.Pointer != input.Pointer ||
            ReInput.players.GetPlayer(input.id)?.Pointer != input.Pointer) return false;
        var other = first ? game._secondRewired : game._rewired;
        return !split || other != null && other.Pointer != input.Pointer && other.id != input.id;
    }

    private void Sample(Player p, Rewired.Player input)
    {
        var k = Managers._Inst.kingdom;
        int index = p == k.playerOne ? 0 : p == k.playerTwo ? 1 : -1;
        if (index < 0) return;
        var row = rows[index];
        var other = index == 0 ? k.playerTwo : k.playerOne;
        bool split = other != null && other.isActiveAndEnabled;
        if (!Local(p) || p.playerId != index || input == null || !Owns(p, input, split) || p == other ||
            p.steed == null || p.steed.Rider != p || p._activeRider == null || p.steed.activeRider != p._activeRider ||
            split && (other!.steed == p.steed || other._activeRider == p._activeRider))
        { row.Reset(); return; }
        var devices = input.controllers;
        bool keyboard = devices.hasKeyboard;
        if (devices.joystickCount > 1) { row.Reset(); return; }
        var pad = devices.joystickCount == 1 ? devices.Joysticks[0] : null;
        if (split)
        {
            foreach (int id in ReInput.players.GetPlayerIds(false))
            {
                if (id == input.id) continue;
                var peer = ReInput.players.GetPlayer(id).controllers;
                if (peer.hasKeyboard) keyboard = false;
                if (pad != null && peer.ContainsController(pad)) pad = null;
            }
        }
        Controls.Pad? buttons = null;
        if (pad != null && pad.enabled && pad.isConnected &&
            pad.GetTemplate(GamepadTemplate.typeGuid)?.TryCast<IGamepadTemplate>() is { } mapping)
            buttons = new(pad.Pointer.ToInt64(), mapping.leftBumper.value, mapping.leftTrigger.value,
                mapping.rightBumper.value, mapping.rightTrigger.value);
        if (!keyboard && buttons == null) { row.Reset(); return; }
        var identity = (p.Pointer, input.Pointer, split ? other!.Pointer : IntPtr.Zero, buttons?.Device, keyboard,
            p.steed.Pointer, p._activeRider.Pointer, p.equippedItemOfPower);
        if (row.Identity != identity || Time.frameCount - row.Frame > 1) row.Reset();
        if (row.Frame == Time.frameCount) return;
        if (row.Frame < 0)
        {
            // Rewired can replace a player object during local join/leave. Refresh only
            // this rider's native binding, never assign the incoming controller ourselves.
            foreach (var ability in p._activeRider.GetComponentsInChildren<RulerAbility>(false))
                if (ability != null && ability.isActiveAndEnabled && ability.player == p &&
                    ability.controllerInput?.Pointer != input.Pointer) ability.UpdateControllerInput();
        }
        row.Identity = identity;
        row.Frame = Time.frameCount;
        var keys = Command.None;
        if (keyboard)
        {
            if (Input.GetKey(KeyCode.Q)) keys |= Command.Monarch;
            if (Input.GetKey(KeyCode.W)) keys |= Command.Mount;
            if (Input.GetKey(KeyCode.E)) keys |= Command.Artifact;
#if THOR_PAYMENT_TEST && THOR_REWARD_DRILL && PRIVATE_BLOCK_DRILL && PROFILE_DRILL
            if (KingdomThreeIslands.Core.ProfileDrill.TestThorKey(p)) keys |= Command.Artifact;
#endif
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) keys |= Command.Sprint;
        }
        var frame = row.Input.Sample(keys, buttons);
        row.Hint = frame.Hint;
        if (frame.Pressed == Command.None) return;
        // Both rider powers share the same animator. A successful monarch request wins.
        bool monarch = Try(Command.Monarch);
        Try(Command.Mount);
        if (!monarch) Try(Command.Artifact);

        bool Try(Command action)
        {
            if ((frame.Pressed & action) == 0 || !Current() || !Local(p) || !Owns(p, input, split) ||
                Managers._Inst.kingdom != k || p.playerId != index || (index == 0 ? k.playerOne : k.playerTwo) != p ||
                p.steed?.Pointer != row.Identity.Steed || p.steed.Rider != p ||
                p._activeRider?.Pointer != row.Identity.Rider || p.steed.activeRider != p._activeRider ||
                p.equippedItemOfPower != row.Identity.Artifact) return false;
            bool sent = action == Command.Mount ? Mount(p) : Ruler(p, input, action);
            if (sent)
            {
                Requests++;
                trace($"controls player={index + 1} request={action} pad={frame.Gamepad}");
            }
            return sent;
        }
    }

    private static bool Mount(Player p)
    {
        var steed = p.steed;
        if (steed == null || !steed.isActiveAndEnabled || steed.Rider != p || steed.IsAbilityInProgress() ||
            steed.IsTired || p.IsTired || steed.steedType is not (SteedType.P1Griffin or SteedType.P2Griffin or
                SteedType.Lizard or SteedType.CatCart or SteedType.DayNight or SteedType.Sleipnir or SteedType.Cerberus))
            return false;
        SteedAbility? selected = null;
        foreach (var a in steed.steedAbilities)
        {
            if (a == null || !a.isActiveAndEnabled || a._steed != steed || a._rider != p ||
                a.IsAutomaticAbility || !a.IsAbilityReady || a.IsAbilityInProgress ||
                !(Time.time >= a._nextActivationTime) || !(steed.Stamina >= a._staminaCost) ||
                p.IsStationary && !a.CanActivateStanding) continue;
            if (selected != null) return false;
            selected = a;
        }
        if (selected == null) return false;
        selected.Activate();
        return true;
    }

#if PRIVATE_BLOCK_DRILL
    internal bool TryMiriamDrill(Player p)
    {
        if (!Active || busy || thread != Environment.CurrentManagedThreadId) return false;
        busy = true;
        try
        {
            if (!Application.isFocused || !(Time.timeScale > 0) || !ReInput.isReady || !Current() ||
                !Local(p) || p.playerId != 0 || p.model != MonarchType.Miriam ||
                p.steed == null || p.steed.Rider != p || p.steed.activeRider != p._activeRider) return false;
            var world = Managers._Inst;
            var input = world.game._rewired;
            var other = world.kingdom.playerTwo;
            if (world.kingdom.playerOne != p || other != null && other.isActiveAndEnabled ||
                input == null || !Owns(p, input, false)) return false;
            if (!Ruler(p, input, Command.Monarch, allowCancel: false)) return false;
            Requests++;
            return true;
        }
        catch (Exception error) { trace($"controls miriam error={error.GetType().Name}"); return false; }
        finally { busy = false; }
    }
#endif

    private bool Ruler(Player p, Rewired.Player input, Command action, bool allowCancel = true)
    {
        var rider = p._activeRider;
        if (rider == null || rider.riderModel != p.model) return false;
        RulerAbility? selected = null;
        IEnumerable<RulerAbility> abilities = rider.GetComponentsInChildren<RulerAbility>(false);
        if (action == Command.Artifact) abilities = abilities.Concat(p.GetComponentsInChildren<RulerAbility>(false));
        foreach (var a in abilities)
        {
            if (a == null || !a.isActiveAndEnabled || a.player != p ||
                a.controllerInput?.Pointer != input.Pointer) continue;
            if (action == Command.Artifact)
            {
                var host = a.TryCast<Artifact>();
                if (host == null || host._rider != rider || host.CurrentItem == null ||
                    host.CurrentItem._player != p || host.CurrentItemType != p.equippedItemOfPower ||
                    host.CurrentItem.itemType != host.CurrentItemType || host.CurrentItemType is not
                    (Item.ThorItem or Item.StaffOfRa or Item.HephaestusHammer or Item.HeimdalItem or
                     Item.HelItem or Item.FlailOfAnubus)) continue;
            }
            else if (p.model is not (MonarchType.Miriam or MonarchType.Gebel or MonarchType.Alfred or MonarchType.Zangetsu) ||
                a.GetIl2CppType().Name != p.model + "RulerAbility") continue;
            if (selected != null && selected != a) return false;
            selected = a;
        }
        if (selected == null) return false;
        if (selected.TryCast<Assets.Scripts.Rulers.MiriamRulerAbility>() is { } miriam)
        {
            bool ready = FiveIslandPlayerEffects.Prepare(miriam, rider);
            bool recovered = ready && FiveIslandPlayerEffects.FinishExpiredIndicator(miriam);
            trace($"controls miriam player={p.playerId + 1} pool={ready} torch={miriam.torchObject != null} " +
                $"recovered={recovered} animationOver={miriam.isCooldownAnimationOver} " +
                $"broadcaster={miriam._recoverEventBroadcaster != null} cancel={miriam.CanCancel()} " +
                $"remaining={Math.Max(0f, miriam.nextActivationTime - Time.timeSinceLevelLoad):0.00}");
            if (!ready || !Current() || !Local(p) || p._activeRider != rider ||
                miriam.player != p || miriam.controllerInput?.Pointer != input.Pointer) return false;
        }
        if (selected.CanCancel())
        {
            if (!allowCancel) return false;
            selected.CancelRulerAbility();
            return true;
        }
#if PROFILE_DRILL && PRIVATE_BLOCK_DRILL
        if (selected.TryCast<Artifact>() is { CurrentItemType: Item.ThorItem } hammer)
            return FiveIslandHammer.TryActivate(hammer, p, input, () => Active && Current() &&
                Local(p) && Owns(p, input, Managers._Inst.kingdom.playerTwo is { isActiveAndEnabled: true }), trace);
#endif
        if (!(Time.timeSinceLevelLoad >= selected.nextActivationTime) || !selected.CanActivate()) return false;
        if (selected.TryCast<Artifact>() is { } artifact &&
            (!(artifact.CurrentItem.CooldownRemaining() <= 0) || !artifact.CurrentItem.CanActivate())) return false;
        selected.Activate();
        return true;
    }

    public void Dispose()
    {
        disposed = true;
        if (active == this) active = null;
    }
}
