#if THOR_PAYMENT_TEST && THOR_REWARD_DRILL && PRIVATE_BLOCK_DRILL && PROFILE_DRILL
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace KingdomThreeIslands.Core;

// Isolated, opt-in new-game test only. Feed the same direction and payment
// buttons the game normally receives. The game walks the rider, opens chests,
// picks up currency, chooses the price, pays and advances all animations.
internal static partial class ProfileDrill
{
    private static void InstallThorPaymentTest()
    {
        var move = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.UpdateActionState),
            [typeof(int), typeof(bool), typeof(bool), typeof(bool), typeof(bool)]);
        var input = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.UpdatePayState),
            [typeof(bool), typeof(bool), typeof(bool)]);
        var turn = AccessTools.DeclaredMethod(typeof(ThorPuzzlePillar), nameof(ThorPuzzlePillar.Pay), Type.EmptyTypes);
        if (move?.MetadataToken != 0x06006825 || input?.MetadataToken != 0x0600682F || turn?.MetadataToken != 0x06007137 ||
            move.Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858") ||
            new[] { move, input, turn }.Any(m => m.IsStatic || m.ReturnType != typeof(void) ||
                Harmony.GetPatchInfo(m)?.Owners.Count > 0)) throw new NotSupportedException();
        Hooks.Patch(move, prefix: new HarmonyMethod(typeof(ProfileDrill), nameof(TestWalk)));
        Hooks.Patch(input, prefix: new HarmonyMethod(typeof(ProfileDrill), nameof(TestPay)));
        Hooks.Patch(turn, postfix: new HarmonyMethod(typeof(ProfileDrill), nameof(TestTurn)));
    }

    private static void TestWalk(Player __instance, ref int __0, ref bool __1, ref bool __2, ref bool __3)
    {
        try { activeStart?.TestWalkInput(__instance, ref __0, ref __1, ref __2, ref __3); }
        catch (Exception) { activeStart?.StopPaymentTest("move-input"); }
    }

    private static void TestPay(Player __instance, ref bool __0, ref bool __1, ref bool __2)
    {
        try { activeStart?.TestPayInput(__instance, ref __0, ref __1, ref __2); }
        catch (Exception) { activeStart?.StopPaymentTest("pay-input"); }
    }

    private static void TestTurn(ThorPuzzlePillar __instance)
    {
        try { activeStart?.TestPillarPaid(__instance); }
        catch (Exception) { activeStart?.StopPaymentTest("pillar-callback"); }
    }

    private sealed partial class ActiveStart
    {
        private Player? tester;
        private Payable? target;
        private Chest? supply;
        private bool testStopped, held, sprinting, confirmed, paying;
        private int direction, price, balance, sign, paidCount, inputFrame, started, repeat;
        private float since, resume, supplyX, nearest;
        private CurrencyType currency;

        private bool IsPaymentTest => automatic && !restarting && iceCasts == 2 && !watchingIce &&
            activeStart == this && !failed && step == 5 && Environment.CurrentManagedThreadId == restoreThread &&
            Application.isFocused && Time.timeScale > 0 && controls?.Active == true && placedArtifacts is { Claimed: false } &&
            Travel is { Pending: false, Current.Current: 1, Current.VisitedCount: 1, Current.Completed: false } &&
            Managers._Inst._level?.Pointer == level && Managers._Inst.game.currentLand == 0 &&
            ProgramDirector.state == ProgramDirector.State.RunningGame &&
            Managers._Inst.game.state == Game.State.Playing && Managers._Inst.game.InPlayableState &&
            Managers._Inst.kingdom.playerTwo is not { isActiveAndEnabled: true } &&
            restoreAccess is [{ Status: 1 }, { Status: 1 }] && !IslandSaveData.isSavingGame &&
            IslandSaveData._currentlySavingIsland == null && !IslandSaveData.poppingObjectsToScene &&
            !Level.isGenerating && Travel.MatchesSession() && SessionBound();

        private bool Driving(Player p) => !testStopped && tester != null && p == tester &&
            Time.frameCount - inputFrame is 0 or 1 && IsPaymentTest && payment == null &&
            p == Managers._Inst.kingdom.playerOne && p.isActiveAndEnabled && p.hasLocalAuthority &&
            p.hasCrown && !p.TunnelInput && !p.IsPetrified && !p.isOnBoat && Managers._Inst.game.IsPlayerControllable(p);

        internal void TestWalkInput(Player p, ref int move, ref bool start, ref bool stop, ref bool run)
        {
            if (!Driving(p) || move != 0 || direction == 0 && !sprinting) return;
            bool fast = direction != 0 && nearest > 4 && !p.IsTired;
            move = direction;
            start = fast && !sprinting;
            stop = !fast && sprinting;
            run = sprinting = fast;
        }

        internal void TestPayInput(Player p, ref bool pay, ref bool down, ref bool touch)
        {
            if (!paying || !Driving(p) || target == null || target != p.selectedPayable ||
                !target.isActiveAndEnabled || target.forceBlockPayment || target.selectedByP2 ||
                !target.selectedByP1 || !InReach(p, target) || confirmed ||
                p.wallet.GetCurrency(currency) <= balance - price) return;
            if (!held && (p._payState != Player.PayState.None || target.Currency != currency ||
                target.GetPlayerPrice(p) != price || p.wallet.GetCurrency(currency) != balance ||
                !target.CanSelect(p) || !target.CanPay(p))) { StopPaymentTest("selection-changed"); return; }
            pay = true;
            down = !held;
            touch = false;
            held = true;
        }

        internal void TestPillarPaid(ThorPuzzlePillar pillar)
        {
            if (!automatic || !paying || target == null || target.Pointer != pillar.Pointer || !held) return;
            if (confirmed || pillar.puzzleController?.Pointer != puzzleController)
            { StopPaymentTest("unexpected-turn"); return; }
            confirmed = true;
        }

        internal void StopPaymentTest(string reason)
        {
            if (testStopped || !automatic) return;
            testStopped = true;
            paying = held = false;
            direction = 0;
            Note($"active thor test stop={reason} turns={paidCount}");
        }

        private static bool InReach(Player p, Payable site) =>
            Math.Abs(p.transform.position.x - site.PlayerPayPoint()) <= site.playerPayDistance;

        private void WalkTo(Player p, float x, float radius)
        {
            float offset = x - p.transform.position.x;
            if (!float.IsFinite(offset) || !(radius > 0)) { StopPaymentTest("distance"); return; }
            nearest = Math.Abs(offset);
            direction = nearest > radius ? Math.Sign(offset) : 0;
        }

        private void TickThorPaymentTest()
        {
            if (testStopped || !automatic || !IsPaymentTest) return;
            try
            {
                var p = Managers._Inst.kingdom.playerOne;
                if (p == null || !p.isActiveAndEnabled || !p.hasLocalAuthority || !p.hasCrown ||
                    p.playerId != 0 || p.model != MonarchType.Miriam || p.wallet == null || Wallet.InfiniteMoney ||
                    p.TunnelInput || p.isOnBoat || p.IsPetrified || !Managers._Inst.game.IsPlayerControllable(p)) return;
                var now = Time.timeSinceLevelLoad;
                if (tester == null)
                {
                    if (p._payState != Player.PayState.None || p._completingPayable != null ||
                        itemHosts == null || !itemHosts.Prepare(p, Guard().campaigns[0], ItemOfPower.ItemType.ThorItem))
                        return;
                    tester = p;
                    started = Time.frameCount;
                    since = now;
                    Note("active thor test begin=true");
                }
                if (p != tester || Time.frameCount - started > 30000) { StopPaymentTest("session"); return; }
                if (payment != null || now < resume) return;
                if (paying && !held && Time.frameCount - inputFrame > 1)
                { StopPaymentTest("interrupted"); return; }
                inputFrame = Time.frameCount;
                if (paying)
                {
                    VerifyTurn(p, now);
                    return;
                }
                if (target == null)
                {
                    var puzzle = ScenePuzzle(level);
                    if (puzzle.Pointer != puzzleController) { StopPaymentTest("controller"); return; }
                    if (puzzle._State_k__BackingField == 1) target = openHammer;
                    else if (puzzle._State_k__BackingField == 0)
                    {
                        var pillars = puzzle.GetComponentsInChildren<ThorPuzzlePillar>(true);
                        if (pillars.Length == 0 || pillars.Any(h => h.puzzleController != puzzle))
                        { StopPaymentTest("pillars"); return; }
                        var pillar = pillars.Where(h => !h.IsInCorrectState())
                            .OrderBy(h => Math.Abs(p.transform.position.x - h.transform.position.x)).FirstOrDefault();
                        target = pillar != null ? pillar : puzzle.GetComponentsInChildren<ThorPuzzleStatue>(true).Single();
                    }
                    if (target == null) return;
                    price = target.GetPlayerPrice(p);
                    currency = target.Currency;
                    if (price <= 0 || currency is not (CurrencyType.Coins or CurrencyType.Gems))
                    { StopPaymentTest("unsupported-price"); return; }
                    since = now;
                    Note($"active thor test target={target.GetIl2CppType().Name} price={price} currency={currency} funded={p.wallet.GetCurrency(currency) >= price}");
                }
                // The farthest chest can lie on the opposite side of the island.
                // Allow one approach and one return, each with its own deadline.
                if (now - since > 240) { StopPaymentTest("travel-timeout"); return; }
                // A single coin picked up on the approach is not the whole
                // chest. Finish collecting the payout before walking back.
                if (supply != null || p.wallet.GetCurrency(currency) < price)
                {
                    SeekFunds(p, now);
                    return;
                }
                supply = null;
                WalkTo(p, target.PlayerPayPoint(), Math.Min(0.25f, target.playerPayDistance * 0.5f));
                if (direction != 0)
                {
                    if (Time.frameCount % 180 == 0) Note($"active thor test walking=true gap={nearest:F1}");
                    return;
                }
                if (!p.IsStationary || p._payState != Player.PayState.None || p._completingPayable != null ||
                    !target.isActiveAndEnabled || target.forceBlockPayment || !InReach(p, target) ||
                    !target.CanSelect(p) || !target.CanPay(p) || target.selectedByP2)
                {
                    if (Time.frameCount % 120 == 0)
                        Note($"active thor test waiting=true still={p.IsStationary} pay={p._payState} select={target.CanSelect(p)} canPay={target.CanPay(p)} active={target.isActiveAndEnabled}");
                    return;
                }
                if (p.selectedPayable != target) p.SelectPayable(target);
                if (p.selectedPayable != target || !target.selectedByP1 || target.selectedByP2 ||
                    target.GetPlayerPrice(p) != price || target.Currency != currency ||
                    !target.CanSelect(p) || !target.CanPay(p)) return;
                balance = p.wallet.GetCurrency(currency);
                if (balance < price) return;
                sign = target.TryCast<ThorPuzzlePillar>()?.GetStateIndex() ?? -1;
                held = confirmed = false;
                paying = true;
                since = now;
                Note("active thor test selected=true canPay=true");
            }
            catch (Exception ex) { StopPaymentTest(ex.GetType().Name); }
        }

        private void SeekFunds(Player p, float now)
        {
            if (supply == null)
            {
                supply = Object.FindObjectsByType<Chest>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(c => c.isActiveAndEnabled && c.gameObject.scene.handle == p.gameObject.scene.handle &&
                        !c._wasTriggered && c.currencyType == currency && c.currencyAmount > 0 && c._collider != null &&
                        c._collider.isActiveAndEnabled).OrderBy(c => Math.Abs(c.transform.position.x - p.transform.position.x) +
                            Math.Abs(c.transform.position.x - target!.PlayerPayPoint()))
                    .FirstOrDefault();
                if (supply == null) { StopPaymentTest("insufficient-funds"); return; }
                supplyX = supply.transform.position.x;
                since = now;
                Note("active thor test chest=true");
            }
            WalkTo(p, supplyX, 0.3f);
            if (Time.frameCount % 300 == 0)
                Note($"active thor test supply=true gap={nearest:F1} triggered={supply._wasTriggered}");
            if (direction == 0 && supply._wasTriggered)
            {
                supply = null;
                since = now;
                resume = now + 3;
            }
        }

        private void VerifyTurn(Player p, float now)
        {
            if (target == null) { StopPaymentTest("target-lost"); return; }
            int spent = balance - p.wallet.GetCurrency(currency);
            if (spent < 0 || spent > price) { StopPaymentTest("wallet-delta"); return; }
            if (now - since > 10)
            {
                Note($"active thor test timeout=true input={held} paid={spent == price} callback={confirmed} state={p._payState}");
                StopPaymentTest("payment-timeout");
                return;
            }
            if (!held || spent != price || p._payState != Player.PayState.None || p._completingPayable != null)
                return;
            if (target.TryCast<ThorPuzzlePillar>() is { } pillar)
            {
                int next = pillar.GetStateIndex();
                if (!confirmed || next == sign || !pillar.IsInteractable && !pillar.IsInCorrectState()) return;
                if (next < 0 || next >= pillar.pillarStates.Count) { StopPaymentTest("rune"); return; }
                Note("active thor test pillar=true paid=true changed=true");
                paidCount++;
                repeat = pillar.IsInCorrectState() ? 0 : repeat + 1;
                if (repeat >= pillar.pillarStates.Count) { StopPaymentTest("no-solution"); return; }
            }
            else if (target.TryCast<ThorPuzzleStatue>() != null)
            {
                if (ScenePuzzle(level)._State_k__BackingField != 1) return;
                Note("active thor test statue=true paid=true solved=true");
            }
            else return;
            paying = false;
            target = null;
            resume = now + 0.5f;
        }
    }
}
#endif
