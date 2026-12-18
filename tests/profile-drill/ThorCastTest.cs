#if THOR_PAYMENT_TEST && THOR_REWARD_DRILL && PRIVATE_BLOCK_DRILL && PROFILE_DRILL
using UnityEngine;
using Ability = Rulers.ItemBasedRulerAbility;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    // Sampled alongside E only after the actual local keyboard owner was resolved.
    internal static bool TestThorKey(Player p)
    {
        try { return activeStart?.SampleThorKey(p) == true; }
        catch (Exception e) { activeStart?.StopThorCast(e.GetType().Name); return false; }
    }

    private sealed partial class ActiveStart
    {
        private Ability? castHost;
        private ThorItem? castItem;
        private object? castControls;
        private int castFrame, castRequests, castCount;
        private bool castArmed, castObserving, castDone, sawStrike, sawRenderer;
        private float castStarted, castEarliest, castTimeout, castCooldown, castStatus;

        private bool replayCast = false;
        private bool CastRun => restarting ? replayCast && !automatic : automatic && iceCasts == 2;
        private bool CanTestThor(Player p) => CastRun && !testStopped && !failed &&
            activeStart == this && step == 5 && Environment.CurrentManagedThreadId == restoreThread &&
            payment == null && !watchingIce && thorVerified &&
            controls?.Active == true && ReferenceEquals(verifiedControls, controls) &&
            placedArtifacts is { Claimed: true, ThorPlayer: 1 } &&
            Travel is { Pending: false, Current.Current: 1, Current.VisitedCount: 1, Current.Completed: false } &&
            Application.isFocused && Time.timeScale > 0 && !Level.isGenerating &&
            !IslandSaveData.isSavingGame && IslandSaveData._currentlySavingIsland == null &&
            !IslandSaveData.poppingObjectsToScene && ProgramDirector.state == ProgramDirector.State.RunningGame &&
            Managers._Inst._level?.Pointer == level && Managers._Inst.game.currentLand == 0 &&
            Managers._Inst.game.state == Game.State.Playing && Managers._Inst.game.InPlayableState &&
            Managers._Inst.kingdom.playerTwo is not { isActiveAndEnabled: true } &&
            p != null && p == tester && p == Managers._Inst.kingdom.playerOne && p.playerId == 0 &&
            p.hasCrown && !p.IsPetrified && !p.isOnBoat && !p.TunnelInput && !p.isInteractingWithTeleporter &&
            Managers._Inst.game.IsPlayerControllable(p) && Travel.MatchesSession() && SessionBound();

        internal void StopThorCast(string reason)
        {
            if (castDone || !CastRun) return;
            castDone = true;
            castArmed = false;
            Note($"active thor cast stop={reason} verified={castCount} strike={sawStrike} visible={sawRenderer} cooldown={castCooldown:0.00}");
        }

        private bool SameHammer() => ReferenceEquals(castControls, controls) && castHost != null &&
            castItem != null && castHost.player == tester && castHost.isActiveAndEnabled &&
            castHost.CurrentItem == castItem && castItem.isActiveAndEnabled &&
            castItem._lightningStrikePrefab != null;

        internal bool SampleThorKey(Player p)
        {
            if (!castArmed || castDone || !CanTestThor(p) || !SameHammer() || !ThorEquipped() ||
                Time.frameCount - castFrame is not (0 or 1) || !p.IsStationary ||
                p._payState != Player.PayState.None || p._completingPayable != null ||
                Input.GetKey(KeyCode.E) || Input.GetKey(KeyCode.Q) || Input.GetKey(KeyCode.W)) return false;
            castArmed = false;
            castObserving = true;
            castStarted = Time.timeSinceLevelLoad;
            castRequests = controls!.Requests;
            sawStrike = sawRenderer = false;
            castCooldown = 0;
            Note($"active thor cast key=E number={castCount + 1}");
            return true;
        }

        // Called only after the normal claim/restore verifier accepted this player.
        // Observe the exact lightning pool, with an empty baseline before each key.
        private void TickThorCastTest()
        {
            if (castDone || !CastRun) return;
            if (restarting && replayCast && tester == null) tester = Managers._Inst.kingdom.playerOne;
            if (tester == null) return;
            try
            {
                if (!CanTestThor(tester)) return;
                float now = Time.timeSinceLevelLoad;
                if (castControls == null)
                {
                    castHost = tester.GetComponentsInChildren<Ability>(false)
                        .Single(a => a.player == tester && a.gameObject.name == "FiveIslandArtifactHost");
                    castItem = castHost.CurrentItem.TryCast<ThorItem>();
                    castControls = controls;
                    castEarliest = now + 2;
                    castTimeout = now + 120;
                    Note("active thor cast begin=true");
                }
                if (!SameHammer()) { StopThorCast("equipment-changed"); return; }
                var host = castHost!;
                var item = castItem!;
                float remaining = item.CooldownRemaining();
                if (!float.IsFinite(remaining) || !float.IsFinite(host.nextActivationTime))
                { StopThorCast("invalid-clock"); return; }
                if (now > castTimeout) { StopThorCast("readiness-timeout"); return; }
                if (!castObserving && now < castEarliest) return;
                var pool = Pool.GetPoolFromPrefabAsset(item._lightningStrikePrefab.gameObject);
                bool any = false, visible = false;
                if (pool != null)
                    foreach (var bolt in pool._activeCache)
                    {
                        if (bolt == null || !bolt.activeInHierarchy || bolt.GetComponent<LightningStrike>() == null)
                            continue;
                        any = true;
                        visible |= bolt.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled && r.isVisible);
                    }
                if (castObserving)
                {
                    int requests = controls!.Requests - castRequests;
                    sawStrike |= any;
                    sawRenderer |= visible;
                    castCooldown = Math.Max(castCooldown, remaining);
                    if (requests > 1 || requests != 1 && now > castStarted + 1)
                    { StopThorCast("input-count"); return; }
                    if (requests == 1 && sawRenderer && castCooldown > 0)
                    {
                        castObserving = false;
                        castCount++;
                        castDone = castCount == 2;
                        castEarliest = now + Math.Max(1f, remaining);
                        castTimeout = castEarliest + 120;
                        Note($"active thor cast verified={castCount} visible=true cooldown={castCooldown:0.00} elapsed={now - castStarted:0.00}");
                        if (castDone) Note("active thor cast PASS keys=2 lightning=2 naturalCooldown=true");
                    }
                    else if (now > castStarted + 15) StopThorCast("missing-effect-or-cooldown");
                    return;
                }
                if (any || remaining > 0 || now < host.nextActivationTime || host._channelingStarted ||
                    host._isAbilityAnimationRunning || host.CanCancel() || !host.CanActivate() || !item.CanActivate())
                {
                    castArmed = false;
                    if (now >= castStatus)
                    {
                        Note($"active thor cast waiting=true item={remaining:0.00} host={host.nextActivationTime - now:0.00} animation={host._isAbilityAnimationRunning} strike={any}");
                        castStatus = now + 5;
                    }
                    return;
                }
                castFrame = Time.frameCount;
                castArmed = true;
            }
            catch (Exception e) { StopThorCast(e.GetType().Name); }
        }
    }
}
#endif
