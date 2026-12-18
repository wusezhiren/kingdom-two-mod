#if PRIVATE_BLOCK_DRILL && PROFILE_DRILL
using HarmonyLib;
using UnityEngine;
using Item = ItemOfPower.ItemType;
using Ability = Rulers.ItemBasedRulerAbility;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private sealed partial class ActiveStart
    {
        private bool thorVerified;
        private object? verifiedControls;
        internal bool ThorClaimPending =>
#if THOR_REWARD_DRILL
            payment != null ||
#endif
            placedArtifacts?.Claimed == true && (!thorVerified || !ReferenceEquals(verifiedControls, controls));

        private static MonarchType SelectedRuler(CampaignSaveData first, int index)
        {
            var model = index == 0 ? first.player1Appearance.model : first.player2Appearance.model;
            return model is MonarchType.King or MonarchType.Queen or MonarchType.Prince or
                MonarchType.Princess or MonarchType.Hooded ? MonarchType.Miriam : model;
        }

        private static bool RulerMatchesSelection(Player p, CampaignSaveData first, int index)
        {
            var selected = SelectedRuler(first, index);
            var kingdom = Managers._Inst?.kingdom;
            return p != null && p.playerId == index && p.model == selected &&
                kingdom != null && (index == 0 ? kingdom.playerOne : kingdom.playerTwo) == p &&
                p._activeRider != null && p._activeRider.riderModel == selected &&
                p.steed != null && p.steed.Rider == p && p.steed.activeRider == p._activeRider;
        }

        private bool RecordThorAppearance(Player owner, int index, CampaignSaveData first, bool restoring = false)
        {
            bool authenticated;
            if (restoring) authenticated = placedArtifacts is { Claimed: true } proof &&
                proof.ThorPlayer == index + 1;
            else
            {
#if THOR_REWARD_DRILL
                authenticated = placedArtifacts is { Claimed: false } && payment is { PickedUp: true } paid &&
                    paid.Payer == owner && paid.Index == index;
#else
                authenticated = false;
#endif
            }
            if (!authenticated ||
                owner == null || (restoring ? owner.equippedItemOfPower != Item.None :
                    owner.equippedItemOfPower != Item.ThorItem) ||
                !RulerMatchesSelection(owner, first, index) || !SessionBound()) return false;
            int p1 = (int)first.player1Appearance.rulerItem;
            int p2 = (int)first.player2Appearance.rulerItem;
            if (!ArtifactEvidence.OwnerCanBeRecorded(index + 1, p1, p2)) return false;
            if (index == 0)
            {
                var look = first.player1Appearance;
                look.rulerItem = Item.ThorItem;
                first.player1Appearance = look;
            }
            else
            {
                var look = first.player2Appearance;
                look.rulerItem = Item.ThorItem;
                first.player2Appearance = look;
            }
            int savedP1 = (int)first.player1Appearance.rulerItem;
            int savedP2 = (int)first.player2Appearance.rulerItem;
            return restoring ? placedArtifacts!.OwnerRecorded(savedP1, savedP2) :
                ArtifactEvidence.OwnerRecorded(index + 1, savedP1, savedP2);
        }

        private int restoreAttempts;
        private bool RestoreThorPlayer(Player p, int index, CampaignSaveData first)
        {
            if (placedArtifacts is not { Claimed: true } proof || proof.ThorPlayer != index + 1 ||
                storedPuzzle is not { State: 2, HasPillars: true } || !ThorClaimPending ||
                p == null || p.playerId != index || p.equippedItemOfPower != Item.None ||
                !p.hasLocalAuthority || !p.hasCrown || p._activeRider == null ||
                !RulerMatchesSelection(p, first, index) ||
                p.steed == null || p.steed.Rider != p || p.steed.activeRider != p._activeRider ||
                p.isOnBoat || p.TunnelInput || p.IsPetrified || p.isInteractingWithTeleporter ||
                first.Pointer != row || !SessionBound() || IslandSaveData.isSavingGame ||
                IslandSaveData.poppingObjectsToScene || IslandSaveData._currentlySavingIsland != null ||
                Travel is not { Pending: false } trip || !trip.MatchesSession() ||
                restoreAccess is not [{ Status: 1 }, { Status: 1 }] ||
                first.itemOfPowerStatuses == null || first.itemOfPowerStatuses.Length <= (int)Item.ThorItem ||
                first.GetRulerItemStatus(Item.ThorItem).lockState != first.itemOfPowerStatuses[(int)Item.ThorItem].lockState ||
                first.GetRulerItemStatus(Item.ThorItem).lockState != Player.LockState.Unlocked ||
                !ArtifactEvidence.OwnerCanBeRecorded(index + 1, (int)first.player1Appearance.rulerItem,
                    (int)first.player2Appearance.rulerItem)) return false;
            var k = Managers._Inst.kingdom;
            var peer = index == 0 ? k.playerTwo : k.playerOne;
            if ((index == 0 ? k.playerOne : k.playerTwo) != p ||
                peer != null && peer.isActiveAndEnabled && peer.equippedItemOfPower != Item.None) return false;
            // Classic rider reconstruction can leave the transient item empty.
            // Only replay a previously authenticated selection, once per player.
            if (first.currentLand == 0) VerifyPuzzle(storedPuzzle, level);
            stage = "thor-rebind";
            if (itemHosts == null || !RecordThorAppearance(p, index, first, restoring: true)) return false;
            bool Authenticated() => ReferenceEquals(placedArtifacts, proof) && ThorClaimPending &&
                storedPuzzle is { State: 2, HasPillars: true } && SessionBound() &&
                RulerMatchesSelection(p, first, index) && trip.MatchesSession() &&
                (peer == null || !peer.isActiveAndEnabled || peer.equippedItemOfPower == Item.None);
            if (!itemHosts.RestoreRecordedThor(p, first, Authenticated))
            {
                Note($"active thor rebind pending=true stage={itemHosts.Stage}");
                if (++restoreAttempts >= 8) throw new InvalidDataException();
                return false;
            }
            stage = "thor-selection";
            if (p.equippedItemOfPower == Item.None && Authenticated()) p.equippedItemOfPower = Item.ThorItem;
            if (p.equippedItemOfPower != Item.ThorItem || !SessionBound() ||
                !proof.Equipment((int)first.itemOfPowerStatuses[(int)Item.ThorItem].lockState,
                    (int)first.player1Appearance.rulerItem, (int)first.player2Appearance.rulerItem))
                throw new InvalidDataException();
            stage = "thor-readback";
            if (!itemHosts.Observe(p, first) || !ThorEquipped())
            {
                Note($"active thor rebind confirmed=false stage={itemHosts.Stage}");
                throw new InvalidDataException();
            }
            restoreAttempts = 0;
            Note("active thor recorded selection rebound=true");
            return true;
        }

        // Check the actual native equipment at every capture.
        private bool ThorEquipped()
        {
            if (placedArtifacts?.ThorPlayer is not (1 or 2) || !SessionBound() ||
                restoreAccess is not [{ Status: 1 }, { Status: 1 }]) return false;
            var first = Guard().campaigns[0];
            var k = Managers._Inst.kingdom;
            int index = placedArtifacts.ThorPlayer.Value - 1;
            var p = index == 0 ? k.playerOne : k.playerTwo;
            var peer = index == 0 ? k.playerTwo : k.playerOne;
            if (p == null || p == peer || p.playerId != index || !p.hasLocalAuthority || !p.isActiveAndEnabled ||
                p.equippedItemOfPower != Item.ThorItem || p._activeRider == null || p.steed == null ||
                p.steed.Rider != p || p.steed.activeRider != p._activeRider ||
                !RulerMatchesSelection(p, first, index) ||
                peer != null && peer.isActiveAndEnabled && peer.equippedItemOfPower != Item.None ||
                first.GetRulerItemStatus(Item.ThorItem).lockState != Player.LockState.Unlocked ||
                !placedArtifacts.Equipment((int)first.itemOfPowerStatuses[(int)Item.ThorItem].lockState,
                    (int)first.player1Appearance.rulerItem, (int)first.player2Appearance.rulerItem)) return false;
            var hosts = p.GetComponentsInChildren<Ability>(false)
                .Concat(p._activeRider.GetComponentsInChildren<Ability>(true)).DistinctBy(a => a.Pointer).ToArray();
            if (hosts.Length != 1) return false;
            var a = hosts[0];
            return a.isActiveAndEnabled && a.player == p && a._rider == p._activeRider &&
                a.animator == p._activeRider.Animator && a.controllerInput != null &&
                a.CurrentItemType == Item.ThorItem && a.CurrentItem != null && a.CurrentItem.isActiveAndEnabled &&
                a.CurrentItem.itemType == Item.ThorItem && a.CurrentItem._player == p &&
                a.CurrentItem.TryCast<ThorItem>() != null && a._itemOfPowerHolder != null &&
                a.CurrentItem.transform.IsChildOf(a._itemOfPowerHolder.transform);
        }

        private void TickThorReward()
        {
            if (placedArtifacts == null || itemHosts == null || controls?.Active != true ||
                restoreAccess is not [{ Status: 1 }, { Status: 1 }] || !SessionBound()) return;
            if (placedArtifacts.Claimed)
            {
                if (ThorEquipped())
                {
                    verifiedControls = controls;
                    if (!thorVerified)
                    {
                        thorVerified = true;
                        Note("active thor restored=true equipment=true");
                    }
#if THOR_PAYMENT_TEST
                    TickThorCastTest();
#endif
                }
                else
                {
                    verifiedControls = null;
                    thorVerified = false;
                }
                return;
            }
#if THOR_REWARD_DRILL
#if THOR_PAYMENT_TEST
            TickThorPaymentTest();
#endif
            if (payment != null) FinishPayment(payment);
            else if (Travel?.Current.Current == 1 && Time.frameCount >= checkHammer)
            {
                checkHammer = Time.frameCount + 30;
                TryOpenHammer();
            }
#endif
        }

#if THOR_REWARD_DRILL
        private sealed record Payment(ThorPuzzleHammer Hammer, Player Payer, int Index,
            ThorPuzzleEvidence Solved, IntPtr Level, int Started)
        {
            internal bool PickedUp;
        }
        private Payment? payment;
        private ThorPuzzleHammer? openHammer;
        private int checkHammer;
        private readonly IntPtr[] allowed = new IntPtr[2];

        internal bool IsOpenHammer(Payable p) => openHammer != null && openHammer.Pointer == p.Pointer;

        private bool HammerSession => !automatic
#if THOR_PAYMENT_TEST
            || IsPaymentTest && !testStopped
#endif
            ;

        private bool CurrentHammer(ThorPuzzleHammer hammer) => activeStart == this && !failed &&
            Environment.CurrentManagedThreadId == restoreThread && HammerSession && step == 5 &&
            Travel is { Pending: false, Current.Current: 1, Current.Completed: false } && Travel.MatchesSession() &&
            controls?.Active == true && restoreAccess is [{ Status: 1 }, { Status: 1 }] &&
            placedArtifacts is { Claimed: false } && itemHosts != null && SessionBound() &&
            Managers._Inst?._level?.Pointer == level && Managers._Inst.game.currentLand == 0 &&
            hammer != null && hammer.isActiveAndEnabled && hammer.puzzleController != null &&
            hammer.puzzleController.Pointer == puzzleController && hammer.puzzleController._State_k__BackingField == 1 &&
            hammer.gameObject.scene.handle == Managers._Inst._level.gameObject.scene.handle &&
            !IslandSaveData.isSavingGame && IslandSaveData._currentlySavingIsland == null &&
            !IslandSaveData.poppingObjectsToScene && !Level.isGenerating;

        private void TryOpenHammer()
        {
            if (!HammerSession || placedArtifacts == null || itemHosts == null) return;
            var puzzle = ScenePuzzle(level);
            if (puzzle.Pointer != puzzleController) throw new InvalidDataException();
            if (puzzle._State_k__BackingField == 0 && openHammer == null) return;
            if (puzzle._State_k__BackingField != 1) throw new InvalidDataException();
            var hammer = puzzle.GetComponentsInChildren<ThorPuzzleHammer>(true).Single();
            if (!CurrentHammer(hammer) || openHammer == hammer) return;
            if (!hammer.forceBlockPayment || InspectArtifacts(level, false) != placedArtifacts ||
                !LivePuzzle(puzzle).Follows(storedPuzzle)) throw new InvalidDataException();
            var first = Guard().campaigns[0];
            var k = Managers._Inst.kingdom;
            if (!itemHosts.Prepare(k.playerOne, first, Item.ThorItem) ||
                k.playerTwo != null && k.playerTwo.isActiveAndEnabled &&
                    !itemHosts.Prepare(k.playerTwo, first, Item.ThorItem) || !CurrentHammer(hammer)) return;
            Array.Clear(allowed);
            openHammer = hammer;
            hammer.forceBlockPayment = false;
            Note("active thor solved=true host=true nativePayment=true");
        }

        // Only narrow the result of the original CanPay. Never make a negative
        // result positive, synthesize a payment or call a puzzle solution method.
        internal bool Eligible(ThorPuzzleHammer hammer, Player p, bool native)
        {
            if (p == null || p.playerId is not (0 or 1)) return false;
            int index = p.playerId;
            allowed[index] = IntPtr.Zero;
            if (!native || !ReadyForPayment(hammer, p)) return false;
            allowed[index] = p.Pointer;
            return true;
        }

        private bool ReadyForPayment(ThorPuzzleHammer hammer, Player p) =>
            payment == null && !hammer.forceBlockPayment && CurrentHammer(hammer) &&
            itemHosts!.Prepare(p, Guard().campaigns[0], Item.ThorItem);

        internal bool BeginPayment(ThorPuzzleHammer hammer)
        {
            var p = hammer.interactingPlayer;
            if (p == null || p.playerId is not (0 or 1) || p.Pointer == IntPtr.Zero ||
                allowed[p.playerId] != p.Pointer) return false;
            Array.Clear(allowed);
            if (!ReadyForPayment(hammer, p) || InspectArtifacts(level, false) != placedArtifacts) return false;
            var solved = LivePuzzle(ScenePuzzle(level));
            if (solved.State != 1 || !solved.Follows(storedPuzzle) || !CurrentHammer(hammer)) return false;
            payment = new(hammer, p, p.playerId, solved, level, Time.frameCount);
            return true;
        }

        internal void ObservePickup(ThorPuzzleHammer hammer)
        {
            if (payment == null || payment.Hammer.Pointer != hammer.Pointer || payment.PickedUp ||
                level != payment.Level || !SessionBound()) throw new InvalidDataException();
            payment.PickedUp = true;
        }

        private void FinishPayment(Payment pending)
        {
            if (placedArtifacts == null || Travel?.Current.Current != 1 || level != pending.Level ||
                pending.Payer == null || pending.Payer.playerId != pending.Index) throw new InvalidDataException();
            // A save that began before the pickup can complete after the native
            // callbacks. Keep its receipt deferred until the whole trace closes.
            if (trace != null || writes != completedWrites) return;
            if (Time.frameCount - pending.Started > 600) throw new InvalidDataException();
            if (!pending.PickedUp) return;
            var puzzle = ScenePuzzle(level);
            if (puzzle.Pointer != puzzleController) throw new InvalidDataException();
            var first = Guard().campaigns[0];
            if (first.itemOfPowerStatuses == null || first.itemOfPowerStatuses.Length <= (int)Item.ThorItem)
                throw new InvalidDataException();
            var thorStatus = first.itemOfPowerStatuses[(int)Item.ThorItem].lockState;
            var nativeThorStatus = first.GetRulerItemStatus(Item.ThorItem).lockState;
            if (puzzle._State_k__BackingField != 2 || thorStatus != nativeThorStatus ||
                nativeThorStatus != Player.LockState.Unlocked || itemHosts == null ||
                pending.Payer.equippedItemOfPower != Item.ThorItem) throw new InvalidDataException();
            if (!RecordThorAppearance(pending.Payer, pending.Index, first) ||
                !itemHosts.Observe(pending.Payer, first)) return;
            var taken = LivePuzzle(puzzle);
            var next = placedArtifacts.Claim(pending.Index + 1, pending.Solved, taken,
                (int)thorStatus,
                (int)first.player1Appearance.rulerItem, (int)first.player2Appearance.rulerItem);
            foreach (var payable in puzzle.GetComponentsInChildren<Payable>(true)) payable.forceBlockPayment = true;
            openHammer = null;
            placedArtifacts = next;
            if (!ThorEquipped() || InspectArtifacts(level, false) != next) throw new InvalidDataException();
            storedPuzzle = taken;
            verifiedControls = controls;
            thorVerified = true;
            payment = null;
            Note("active thor claimed=true native=true equipment=true");
        }
#endif
    }

#if THOR_REWARD_DRILL
    private static void InstallThorReward()
    {
        var can = AccessTools.DeclaredMethod(typeof(ThorPuzzleHammer), nameof(ThorPuzzleHammer.CanPay), [typeof(Player)]);
        var pay = AccessTools.DeclaredMethod(typeof(ThorPuzzleHammer), nameof(ThorPuzzleHammer.Pay), Type.EmptyTypes);
        var pickup = AccessTools.DeclaredMethod(typeof(ThorPuzzleHammer), nameof(ThorPuzzleHammer.OnHammerPickedUp), Type.EmptyTypes);
        if (can?.MetadataToken != 0x06007117 || pay?.MetadataToken != 0x06007116 || pickup?.MetadataToken != 0x06007118 ||
            can.Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858") ||
            can.IsStatic || pay.IsStatic || pickup.IsStatic || can.ReturnType != typeof(bool) ||
            pay.ReturnType != typeof(void) || pickup.ReturnType != typeof(void) ||
            new[] { can, pay, pickup }.Any(m => Harmony.GetPatchInfo(m)?.Owners.Count > 0))
            throw new NotSupportedException();
        Hooks.Patch(can, postfix: new HarmonyMethod(typeof(ProfileDrill), nameof(CheckHammerPayment)));
        Hooks.Patch(pay, prefix: new HarmonyMethod(typeof(ProfileDrill), nameof(StartHammerPayment)));
        Hooks.Patch(pickup, postfix: new HarmonyMethod(typeof(ProfileDrill), nameof(ObserveHammerPickup)));
#if THOR_PAYMENT_TEST
        InstallThorPaymentTest();
#endif
    }

    private static void CheckHammerPayment(ThorPuzzleHammer __instance, Player __0, ref bool __result)
    {
        if (activeStart?.IsOpenHammer(__instance) != true) return;
        try { __result = activeStart.Eligible(__instance, __0, __result); }
        catch (Exception) { __result = false; failed = true; Note("failed thor eligibility"); }
    }

    private static bool StartHammerPayment(ThorPuzzleHammer __instance)
    {
        if (activeStart?.IsOpenHammer(__instance) != true) return true;
        try { return activeStart.BeginPayment(__instance); }
        catch (Exception) { failed = true; Note("failed thor payment"); return false; }
    }

    private static void ObserveHammerPickup(ThorPuzzleHammer __instance)
    {
        if (activeStart?.IsOpenHammer(__instance) != true) return;
        try { activeStart.ObservePickup(__instance); }
        catch (Exception) { failed = true; Note("failed thor pickup"); }
    }
#endif
}
#endif
