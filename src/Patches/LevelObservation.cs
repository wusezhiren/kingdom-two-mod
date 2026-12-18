using System.Reflection;
using BepInEx.Logging;
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Core;
using UnityEngine;

namespace KingdomThreeIslands.Patches;

// Dedicated build, postfixes only. No calls to save, generate, restore or select a campaign.
internal static partial class CampaignProbePatches
{
    private static void AddLevelTargets(Dictionary<MethodBase, MethodInfo> targets)
    {
        if (typeof(Level).Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858"))
            throw new NotSupportedException();
        void Add(MethodInfo method, int token, string callback)
        {
            if (method.MetadataToken != token) throw new MissingMethodException();
            targets.Add(method, FindPostfix(callback));
        }
        Add(FindTarget(typeof(Level), nameof(Level.ClearLevel)), 0x06004B7F, nameof(OnCleared));
        Add(FindTarget(typeof(Level), nameof(Level.GenerateInternal), typeof(LevelConfig), typeof(int)),
            0x06004B83, nameof(OnGenerated));
        Add(FindTarget(typeof(Level), nameof(Level.OnLevelLoaded), typeof(bool)), 0x06004B74, nameof(OnLoaded));
        Add(FindTarget(typeof(Game), nameof(Game.OnLevelLoaded)), 0x06003937, nameof(OnGameLoaded));
        Add(FindReturningTarget(typeof(IslandSaveData), nameof(IslandSaveData.TryPopObjectsToScene), typeof(bool)),
            0x06008077, nameof(OnPopped));
        Add(FindTarget(typeof(Game), nameof(Game.TriggerSave)), 0x06003968, nameof(OnSaveTrigger));
        // 保存观测已启用时与关卡时间线共用同一个 Postfix。
        var save = FindIslandSave();
        if (save.Module != typeof(Level).Module || save.MetadataToken != 0x06008070) throw new MissingMethodException();
        var callback = FindPostfix(nameof(AfterIslandSave));
        if (!targets.TryAdd(save, callback) && targets[save] != callback) throw new InvalidOperationException();
    }

    private static void OnCleared() => ObserveLevel("cleared");
    private static void OnGenerated(Level __instance)
    {
        ObserveLevel("generated", __instance);
#if PRIVATE_BLOCK_DRILL
        ProfileDrill.OnGenerated(__instance);
#endif
    }
    private static void OnLoaded(Level __instance, bool __0)
    {
        ObserveLevel(__0 ? "loaded-save" : "loaded-new", __instance);
#if PRIVATE_BLOCK_DRILL
        ProfileDrill.TravelLoaded(__instance, __0);
#endif
    }
    private static void OnGameLoaded() => ObserveLevel("game-loaded");
    private static void OnPopped(IslandSaveData __instance, bool __result)
    {
        ObserveLevel(__result ? "pop-ok" : "pop-failed", island: __instance);
#if PRIVATE_BLOCK_DRILL
        ProfileDrill.TravelPopped(__instance, __result);
#endif
    }
    private static void OnSaveTrigger() => ObserveLevel("save-trigger-return");
    // The native indices identify a call, not a UI selection or a durable result.
    private static void OnIslandSave(int __0, int __1, int __2)
    {
        try
        {
            ObserveLevel(__2 == 0 && __0 is >= 0 and < 10 && __1 is >= 0 and < 11
                ? FormattableString.Invariant($"island-save-return campaign={__0} land={__1} challenge=0")
                : "island-save-return scope=other");
        }
        catch (Exception) { }
    }
    internal static void SampleLevel() => ObserveLevel(null);

    private static void ObserveLevel(string? action, Level? level = null, CampaignSaveData? campaign = null,
        IslandSaveData? island = null)
    {
        try
        {
            var session = Volatile.Read(ref _session);
            if (session == null || session.InstallThread != Environment.CurrentManagedThreadId) return;
            session.Timeline.Observe(session.Log, action, level, campaign, island);
        }
        catch (Exception) { /* Never propagate diagnostics into the original callback. */ }
    }

    private sealed class LevelTimeline
    {
        private Level? tracked;
        private readonly LevelWindow window = new();
        private long revision;
        private int sequence, remaining;
        private string? previous;
        private bool busy, interrupted;

        // 直接读活动对象，不调用可能创建岛屿的 CurrentIsland 或 GetIsland。
        private static LevelWindow.World? ReadWorld(long revision, Level? expected, CampaignSaveData? campaign = null,
            IslandSaveData? island = null)
        {
            if (ReadTarget(campaign, out var land, true) is not { } target ||
                campaign != null && target.First != target.Receiver || land is not (>= 0 and <= 10)) return null;
            var root = GlobalSaveData._loaded;
            var managers = Managers._Inst;
            var game = managers?.game;
            var level = managers?._level;
            if (root?.Pointer != target.Root || root.campaigns?.Pointer != target.List || game == null ||
                game.currentLand != land || level == null || expected != null && expected != level) return null;
            var first = root.campaigns[0];
            var lands = first?._islands;
            if (first?.Pointer != target.First || lands == null || land.Value >= lands.Count) return null;
            var active = lands[land.Value];
            if (active == null || active.land != land || island != null && island.Pointer != active.Pointer ||
                SelectionRevision != revision) return null;
            return new(revision, target.Root, target.List, target.Version, target.First, active.Pointer,
                land.Value, game.Pointer, level.Pointer, level.gameObject.scene.handle);
        }

        internal void Observe(ManualLogSource log, string? action, Level? level, CampaignSaveData? campaign,
            IslandSaveData? island)
        {
            if (busy) { interrupted = true; return; }
            if (sequence >= 128 || action == null && remaining == 0) return;
            busy = true;
            try
            {
                var selected = SelectionRevision;
                int frame = Time.frameCount;
                if (revision != selected || action == "cleared" ||
                    tracked is not null && (tracked == null || level != null && tracked != level))
                {
                    window.Reset();
                    tracked = null;
                    remaining = 0;
                    previous = null;
                    revision = selected;
                    action ??= "selection-changed";
                }
                var world = action is "pop-ok" or "loaded-save" or "campaign-applied" or null
                    ? ReadWorld(selected, level ?? tracked, campaign, island) : null;
                if (action == "campaign-applied")
                {
                    if (campaign == null || tracked == null || !window.TryApply(frame, world))
                    {
                        window.Reset();
                        tracked = null;
                        remaining = 0;
                    }
                }
                else if (action != null) window.Event(action, frame, world);
                if (level != null) tracked = level;
                if (action != null && tracked != null) remaining = 120;
                if (action == null) remaining--;
                var generating = Level.isGenerating;
                var popping = IslandSaveData.poppingObjectsToScene;
                var saving = IslandSaveData.isSavingGame || IslandSaveData._currentlySavingIsland != null;
                var status = $"generating={generating} popping={popping} saving={saving}";
                LevelWindow.Sample? sample = null;
                if (action is "pop-ok" or "loaded-save" or "campaign-applied") status += $" bound={world.HasValue}";
                if (action == null)
                {
                    bool bound = window.CheckWorld(world);
                    if (LevelTerrainReader.TrySampleActive(tracked, out var terrain, out var issue)) sample = terrain;
#if PROFILE_DRILL
                    else if (bound && issue == LevelTerrainReader.Issue.Edges &&
                        LevelTerrainReader.TrySampleSurvey(tracked, out terrain, out issue)) sample = terrain;
#endif
                    else status += $" blocked={issue}";
                    var phase = window.Tick(frame, sample);
                    status += $" bound={bound} window={phase}";
                    if (phase == LevelWindow.Phase.StableRestore && bound && sample is { } stable &&
                        LevelTerrainReader.TryReadSurvey(tracked, stable, out var local) &&
                        window.CheckWorld(ReadWorld(selected, tracked)))
                    {
                        status += $" terrain={local.Valid} rechecked=True surveyOnly={stable.SurveyOnly}";
#if PROFILE_DRILL
                        if (!interrupted && tracked != null && selected == SelectionRevision)
                            ProfileDrill.Survey(tracked, stable, local);
#endif
                    }
                }
                if (interrupted || selected != SelectionRevision) throw new InvalidOperationException();
                if (action == null && previous == status && remaining != 0) return;
                previous = status;
                TryLog(log, LogLevel.Info, $"Level timeline seq={++sequence} frame={frame} revision={revision} event={action ?? "tick"} {status}");
                if ((remaining == 0 && action == null) || sequence >= 128)
                {
                    tracked = null;
                    window.Reset();
                }
            }
            catch (Exception)
            {
                tracked = null;
                window.Reset();
                remaining = 0;
                TryLog(log, LogLevel.Warning, $"Level timeline seq={++sequence} unavailable");
            }
            finally
            {
                if (interrupted)
                {
                    tracked = null;
                    remaining = 0;
                    window.Reset();
                    interrupted = false;
                }
                busy = false;
            }
        }
    }
}
