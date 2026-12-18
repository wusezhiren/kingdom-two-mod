using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using Ability = Rulers.ItemBasedRulerAbility;
using Item = ItemOfPower.ItemType;

namespace KingdomThreeIslands.Adapters;

// Unity delivers OnAnimUseItem to the animator, not the independent item host.
// Keep the request on that animator and consume it at most once, including the
// native immediate path. The host owns damage, timing and both cooldowns.
public sealed class FiveIslandHammer : MonoBehaviour
{
    public FiveIslandHammer(IntPtr ptr) : base(ptr) { }

    private static int thread;
    private Ability? waiting;
    private Action? forward;

    internal static void Install(Harmony hooks)
    {
        var use = AccessTools.DeclaredMethod(typeof(Ability), nameof(Ability.OnAnimUseItem), Type.EmptyTypes);
        if (use?.MetadataToken != 0x0600af9a || use.IsStatic || use.ReturnType != typeof(void) ||
            use.Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858") ||
            Harmony.GetPatchInfo(use)?.Owners.Count > 0) throw new NotSupportedException();
        ClassInjector.RegisterTypeInIl2Cpp<FiveIslandHammer>();
        hooks.Patch(use, prefix: new HarmonyMethod(typeof(FiveIslandHammer), nameof(Consumed)));
        thread = Environment.CurrentManagedThreadId;
    }

    // Observation only. Never suppress or modify the native event.
    private static void Consumed(Ability __instance)
    {
        if (thread != Environment.CurrentManagedThreadId) return;
        try
        {
            if (__instance == null || __instance.animator == null ||
                __instance.gameObject.name != "FiveIslandArtifactHost") return;
            var bridge = __instance.animator.gameObject.GetComponent<FiveIslandHammer>();
            if (bridge != null && bridge.waiting == __instance) bridge.Clear();
        }
        catch (Exception) { }
    }

    internal static bool TryActivate(Ability host, Player player, Rewired.Player input,
        Func<bool> current, Action<string> trace)
    {
        if (thread != Environment.CurrentManagedThreadId) return false;
        try
        {
            if (!current() || host == null || player == null || input == null || input.Pointer == IntPtr.Zero ||
                player.playerId is not (0 or 1) || host.CurrentItem == null ||
                host.CurrentItem.TryCast<ThorItem>() is not { } hammer || hammer == null) return false;
            int index = player.playerId;
            var rider = player._activeRider;
            var steed = player.steed;
            var animator = host.animator;
            var holder = host._itemOfPowerHolder;
            var strike = hammer._lightningStrikePrefab;
            IntPtr Peer()
            {
                var k = Managers._Inst.kingdom;
                var other = index == 0 ? k.playerTwo : k.playerOne;
                return other != null && other.isActiveAndEnabled ? other.Pointer : IntPtr.Zero;
            }
            var peer = Peer();
            bool Bound() =>
                current() && player != null && player.playerId == index && Peer() == peer &&
                (index == 0 ? Managers._Inst.kingdom.playerOne : Managers._Inst.kingdom.playerTwo) == player &&
                player.equippedItemOfPower == Item.ThorItem && steed != null && steed == player.steed &&
                steed.Rider == player && rider != null && rider == player._activeRider && rider == steed.activeRider &&
                rider.riderModel == player.model && animator != null && animator == rider.Animator &&
                animator.isActiveAndEnabled && host != null && host.isActiveAndEnabled && host.player == player &&
                host.animator == animator && host._rider == rider && host.controllerInput?.Pointer == input.Pointer &&
                host.gameObject.name == "FiveIslandArtifactHost" && host.transform.parent == player.transform &&
                holder != null && holder == host._itemOfPowerHolder && holder.transform.parent == host.transform &&
                hammer != null && hammer.isActiveAndEnabled && hammer.transform.IsChildOf(holder.transform) &&
                hammer == host.CurrentItem && hammer._player == player && hammer.itemType == Item.ThorItem &&
                host.CurrentItemType == Item.ThorItem && strike != null && strike == hammer._lightningStrikePrefab;

            if (!Bound() || host._channelingStarted || host._isAbilityAnimationRunning) return false;
            var remaining = hammer.CooldownRemaining();
            var deadline = host.nextActivationTime;
            if (!float.IsFinite(deadline) || !(Time.timeSinceLevelLoad >= deadline) ||
                !float.IsFinite(remaining) || remaining > 0 || host.CanCancel() ||
                !host.CanActivate() || !hammer.CanActivate())
            {
                trace($"controls thor player={index + 1} ready=false item={remaining:0.00} host={deadline - Time.timeSinceLevelLoad:0.00}");
                return false;
            }
            var prefab = strike.gameObject;
            if (!FiveIslandPlayerEffects.Prewarm(prefab, Managers._Inst.pools))
            {
                trace($"controls thor pool=false stage={FiveIslandPlayerEffects.Stage}");
                return false;
            }
            if (!Bound()) return false;
            var bridge = animator.gameObject.GetComponent<FiveIslandHammer>();
            if (bridge == null) bridge = animator.gameObject.AddComponent<FiveIslandHammer>();
            if (bridge == null || !bridge.isActiveAndEnabled || bridge.waiting != null ||
                !Bound() || host._channelingStarted || host._isAbilityAnimationRunning) return false;
            int frame = Time.frameCount;
            bridge.waiting = host;
            bool pending = false;
            try
            {
                host.Activate();
                if (bridge.waiting == host && host._isAbilityAnimationRunning)
                {
                    bridge.forward = () =>
                    {
                        try
                        {
                            if (Time.frameCount != frame || !Bound() || !host._isAbilityAnimationRunning ||
                                host._channelingStarted || Pool.GetPoolFromPrefabAsset(prefab) == null) return;
                            host.OnAnimUseItem();
                            trace($"controls thor player={index + 1} forwarded=true item={hammer.CooldownRemaining():0.00}");
                        }
                        catch (Exception e) { trace($"controls thor event={e.GetType().Name}"); }
                    };
                    pending = true;
                }
                trace($"controls thor player={index + 1} pool=true pending={pending} item={hammer.CooldownRemaining():0.00}");
                return true;
            }
            finally { if (!pending) bridge.Clear(); }
        }
        catch (Exception e) { trace($"controls thor activation={e.GetType().Name}"); return false; }
    }

    public void OnAnimUseItem() => Dispatch();
    public void LateUpdate() => Dispatch();
    public void OnDisable() => Clear();

    private void Dispatch()
    {
        if (forward == null) return;
        var action = forward;
        Clear();
        action();
    }

    private void Clear()
    {
        waiting = null;
        forward = null;
    }
}
