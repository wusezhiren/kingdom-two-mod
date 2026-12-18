#if PRIVATE_BLOCK_DRILL
using HarmonyLib;
using KingdomThreeIslands.Adapters;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private static void InstallTravelHooks()
    {
        if (activeStart == null || failed) return;
        void Patch(Type type, string method, int token, string? before, string? after, params Type[] parameters)
        {
            var target = AccessTools.DeclaredMethod(type, method, parameters);
            var result = method == nameof(CliffPortalState.ShouldDeferGreedDefeat) ? typeof(bool) : typeof(void);
            if (target?.MetadataToken != token || target.IsStatic || target.ReturnType != result)
                throw new NotSupportedException();
            var prefix = before == null ? null : new HarmonyMethod(typeof(ProfileDrill), before);
            var postfix = after == null ? null : new HarmonyMethod(typeof(ProfileDrill), after);
            var finalizer = method == nameof(Game.DefeatGreed) ? new HarmonyMethod(typeof(ProfileDrill), nameof(FinishEnding)) : null;
            Hooks.Patch(target, prefix, postfix, finalizer: finalizer);
            var info = Harmony.GetPatchInfo(target);
            if (info?.Prefixes.Count != (prefix == null ? 0 : 1) || info.Postfixes.Count != (postfix == null ? 0 : 1) ||
                prefix != null && (info.Prefixes[0].owner != Hooks.Id || info.Prefixes[0].PatchMethod != prefix.method) ||
                postfix != null && (info.Postfixes[0].owner != Hooks.Id || info.Postfixes[0].PatchMethod != postfix.method) ||
                info.Finalizers.Count != (finalizer == null ? 0 : 1) ||
                finalizer != null && (info.Finalizers[0].owner != Hooks.Id || info.Finalizers[0].PatchMethod != finalizer.method) ||
                info.Transpilers.Count + info.ILManipulators.Count != 0)
                throw new InvalidOperationException();
        }
        Patch(typeof(MapTimelineMenu), nameof(MapTimelineMenu.OnButtonConfirm), 0x0600515E,
            nameof(BeforeTravelConfirm), nameof(AfterTravelConfirm));
        Patch(typeof(MapTimelineMenu), nameof(MapTimelineMenu.OnButtonClose), 0x06005159,
            nameof(BeforeTravelClose), nameof(AfterTravelClose));
        Patch(typeof(Game), nameof(Game.SailAway), 0x0600394A, null, nameof(AfterTravelSail),
            typeof(SailAwayGroup), typeof(Il2CppSystem.Nullable<int>));
        Patch(typeof(EraUpgradeBuilding), nameof(EraUpgradeBuilding.Start), 0x06003133,
            nameof(BeforeTravelUpgrade), nameof(AfterTravelUpgrade));
        Patch(typeof(CliffPortalState), nameof(CliffPortalState.DestroyCave), 0x06001D8C,
            nameof(BeforeDestroyCave), nameof(AfterDestroyCave));
        Patch(typeof(CliffPortalState), nameof(CliffPortalState.ShouldDeferGreedDefeat), 0x06001D8A,
            null, nameof(AfterDeferEnding));
        Patch(typeof(CampaignSaveData), nameof(CampaignSaveData.SetSecuredIsland), 0x06007E78,
            null, nameof(AfterSecure), typeof(int), typeof(bool));
        Patch(typeof(Game), nameof(Game.DefeatGreed), 0x0600394C,
            nameof(BeforeEnding), null, typeof(bool), typeof(float));
        Patch(typeof(MapTimelineMenu), nameof(MapTimelineMenu.UpdateLands), 0x06005154,
            nameof(BeforeMapLands), null, typeof(CampaignSaveData.ReignInfo));
        Note("travel hooks installed=true private=true");
    }

    private sealed partial class ActiveStart
    {
        private long nextTowerCheck;
        internal void TickTravelWorld()
        {
            if (failed || Travel == null || Travel.Pending || Travel.Current.Completed) return;
            bool changed = Travel.CheckCave();
            if (Environment.TickCount64 >= nextTowerCheck || Travel.Current.At(Travel.Current.Current).AwaitingLighthouse)
            {
                nextTowerCheck = Environment.TickCount64 + 500;
                changed |= Travel.ObserveTower();
            }
            if (changed) SyncTravelProgress(Travel);
        }

        internal void SyncTravelProgress(FiveIslandTravel travel)
        {
            if (Travel != travel || failed) return;
            voyage = travel.Current;
            progressDigest = travel.Digest;
        }

        // A disabled menu, an unknown binding or an unsupported UI layout must retain native behavior.
        internal bool IsTravelPicker(MapTimelineMenu menu, bool cancelling = false)
        {
            try
            {
                if (Travel == null || id == null || menu == null || !menu.isActiveAndEnabled ||
                    !menu.currentOptions.userCanSelectLand ||
                    !cancelling && (menu.isAnimating || !menu.HasScrolledTargetLand) ||
                    menu.CurrentState is not (MapTimelineMenu.State.ShowingMapOnly or MapTimelineMenu.State.ShowingWithTimeline) ||
                    menu.lands?.Count != V.Count || menu.focusedLand is < 0 or >= V.Count ||
                    !cancelling && menu.focusedLand != menu.targetFocusedLand ||
                    ProgramDirector.state != ProgramDirector.State.RunningGame ||
                    Managers._Inst?.kingdom?.playerOne?.hasLocalAuthority != true ||
                    Managers._Inst.game?.currentLand != Travel.Current.Current - 1 ||
                    Managers._Inst.game.state is not (Game.State.Menu or Game.State.Playing or Game.State.SailingAway) ||
                    Level.isGenerating || IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame ||
                    CampaignSaveData.newReignForIslandPostLoss) return false;
                for (int i = 0; i < V.Count; i++)
                    if (menu.lands[i]?._landIndex != i) return false;
                var item = Guard().campaigns[0];
                if (row == IntPtr.Zero || item.Pointer != row || item.currentLand != Travel.Current.Current - 1 ||
                    item.biomeIndex != BiomeHolder.OakAndBirchBiomeIndex) return false;
                return Native.Restore(new(1, 0, item.challengeId, (int)item.difficultyLevel, item.currentLand,
                    item.maxIslands), id, item.customChallengeSettingsString, Travel.Digest) != null;
            }
            catch (Exception) { return false; }
        }
    }

    private static bool BeforeTravelConfirm(MapTimelineMenu __instance, out FiveIslandTravel? __state)
    {
        __state = null;
        if (failed || activeStart?.Travel is not { } travel || !activeStart.IsTravelPicker(__instance)) return true;
        if (travel.CanConfirm(__instance)) __state = travel;
        else
        {
            Note("travel selection blocked=true");
            return false;
        }
        return true;
    }

    private static void AfterTravelConfirm(MapTimelineMenu __instance, FiveIslandTravel? __state)
    {
        if (failed || __state == null || activeStart?.Travel != __state) return;
        bool accepted = __state.ObserveSelection(__instance);
        if (accepted && __state.Preview != null) SuspendCrossing(__state);
        Note($"travel selection accepted={accepted} stage={__state.Stage}");
    }

    private static void BeforeTravelClose(MapTimelineMenu __instance, out FiveIslandTravel? __state)
    {
        __state = null;
        if (!failed && activeStart?.Travel is { Pending: true, Preview: null } travel &&
            activeStart.IsTravelPicker(__instance, cancelling: true) && __instance.currentOptions.userCanCloseMap)
            __state = travel;
    }

    private static void AfterTravelClose(MapTimelineMenu __instance, FiveIslandTravel? __state)
    {
        if (failed || __state == null || activeStart?.Travel != __state || __state.Preview != null ||
            __instance == null || __instance.CurrentState is not (MapTimelineMenu.State.Closing or MapTimelineMenu.State.Closed))
            return;
        __state.Cancel();
        Note("travel selection cancelled=true");
    }

    private static void AfterTravelSail(Game __instance, SailAwayGroup __0, Il2CppSystem.Nullable<int>? __1)
    {
        if (failed || activeStart?.Travel is not { } travel || __0 != SailAwayGroup.Boats ||
            __instance == null || Managers._Inst?.game != __instance) return;
        try
        {
            int? direct = __1?.HasValue == true ? __1.Value : null;
            bool crossingStarted = travel.Preview != null;
            bool accepted = travel.Sailing(__instance, __0, direct);
            if (crossingStarted && !accepted) { RejectTrip("boat-mismatch"); return; }
            if (!crossingStarted && accepted && travel.Preview != null) SuspendCrossing(travel);
            Note($"travel boat accepted={accepted} stage={travel.Stage} directed={direct.HasValue}");
        }
        catch (Exception) { RejectTrip("boat-argument"); }
    }

    private static void SuspendCrossing(FiveIslandTravel travel)
    {
        try { PauseTravelSaves(); }
        catch (Exception)
        {
            travel.Cancel();
            failed = true;
            Note("failed travel=overlapping-save");
        }
    }

    private static void BeforeTravelUpgrade(EraUpgradeBuilding __instance, out FiveIslandTravel? __state)
    {
        __state = null;
        if (!failed && activeStart?.Travel is { } travel && travel.BeginPurchase(__instance)) __state = travel;
    }

    private static void AfterTravelUpgrade(EraUpgradeBuilding __instance, FiveIslandTravel? __state)
    {
        if (failed || __state == null || activeStart?.Travel != __state) return;
        bool purchased = __state.RecordPurchase(__instance);
        if (purchased) activeStart.SyncTravelProgress(__state);
        Note($"travel technology purchased={purchased} stage={__state.Stage}");
    }

    private static void BeforeDestroyCave(CliffPortalState __instance, out FiveIslandTravel? __state)
    {
        __state = null;
        if (!failed && activeStart?.Travel is { } trip && trip.BeginCave(__instance)) __state = trip;
    }

    private static void AfterDestroyCave(FiveIslandTravel? __state)
    {
        if (!failed && __state != null && activeStart?.Travel == __state && __state.CheckCave())
            activeStart.SyncTravelProgress(__state);
    }

    private static void AfterDeferEnding(CliffPortalState __instance, ref bool __result)
    {
        if (!failed && !__result && activeStart?.Travel?.ShouldDefer(__instance) == true) __result = true;
    }

    private static void AfterSecure(CampaignSaveData __instance, int __0, bool __1)
    {
        if (!failed && __1 && activeStart?.Travel is { } trip && trip.CheckCave(__instance, __0))
            activeStart.SyncTravelProgress(trip);
    }

    private static bool BeforeEnding(Game __instance, out FiveIslandTravel? __state)
    {
        __state = null;
        if (failed || activeStart?.Travel is not { } trip) return true;
        bool? allow = trip.BeginEnding(__instance);
        if (allow.HasValue) activeStart.SyncTravelProgress(trip);
        if (allow == true) __state = trip;
        return allow != false;
    }

    private static void FinishEnding(Game __instance, FiveIslandTravel? __state, Exception? __exception)
    {
        if (failed || __state == null || activeStart?.Travel != __state) return;
        bool completed = __state.EndEnding(__instance, __exception == null);
        if (completed) activeStart.SyncTravelProgress(__state);
        Note($"travel ending completed={completed}");
    }

    private static void BeforeMapLands(ref CampaignSaveData.ReignInfo __0)
    {
        if (!failed && activeStart?.Travel is { } trip) trip.ProjectMap(ref __0);
    }
}
#endif
