using System.Reflection;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;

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
        var save = typeof(IslandSaveData).GetMethod(nameof(IslandSaveData.Save), BindingFlags.Public |
            BindingFlags.Static | BindingFlags.DeclaredOnly, null, new[] { typeof(int), typeof(int), typeof(int) }, null);
        if (save == null || save.ReturnType != typeof(void)) throw new MissingMethodException();
        Add(save, 0x06008070, nameof(OnIslandSave));
    }

    private static void OnCleared() => ObserveLevel("cleared");
    private static void OnGenerated(Level __instance) => ObserveLevel("generated", __instance);
    private static void OnLoaded(Level __instance, bool __0) => ObserveLevel(__0 ? "loaded-save" : "loaded-new", __instance);
    private static void OnGameLoaded() => ObserveLevel("game-loaded");
    private static void OnPopped(bool __result) => ObserveLevel(__result ? "pop-ok" : "pop-failed");
    private static void OnSaveTrigger() => ObserveLevel("save-trigger");
    private static void OnIslandSave(int __0, int __1, int __2) => ObserveLevel(
        __0 == 0 && __1 is >= 0 and < 5 && __2 == 0 ? "island-save-first-range" : "island-save-other");
    internal static void SampleLevel() => ObserveLevel(null);

    private static void ObserveLevel(string? action, Level? level = null)
    {
        try
        {
            var session = Volatile.Read(ref _session);
            if (session == null || session.InstallThread != Environment.CurrentManagedThreadId) return;
            session.Timeline.Observe(session.Log, action, level);
        }
        catch (Exception) { /* Never propagate diagnostics into the original callback. */ }
    }

    private sealed class LevelTimeline
    {
        private Level? tracked;
        private long revision;
        private int sequence, remaining;
        private string? previous;
        private bool busy;

        internal void Observe(ManualLogSource log, string? action, Level? level)
        {
            if (busy || sequence >= 128 || action == null && remaining == 0) return;
            busy = true;
            try
            {
                if (revision != SelectionRevision || action is "cleared" or "campaign-applied" or "pop-failed")
                {
                    tracked = null;
                    remaining = 0;
                    previous = null;
                    revision = SelectionRevision;
                    action ??= "selection-changed";
                }
                if (level != null) tracked = level;
                if (action != null && tracked != null) remaining = 120;
                if (action == null) remaining--;
                var status = $"generating={Level.isGenerating} popping={IslandSaveData.poppingObjectsToScene} saving={IslandSaveData.isSavingGame}";
                if (tracked != null)
                {
                    var scene = tracked.gameObject.scene;
                    var active = scene.isLoaded && SceneManager.GetActiveScene().handle == scene.handle;
                    status += $" active={active}";
                    var ground = tracked._groundCollider;
                    if (active && ground != null && ground.enabled && ground.gameObject.activeInHierarchy &&
                        ground.gameObject.scene.handle == scene.handle && !Level.isGenerating && !IslandSaveData.poppingObjectsToScene)
                    {
                        var matrix = tracked.transform.localToWorldMatrix;
                        var bounds = ground.bounds;
                        var edges = tracked._levelEdges;
                        status += FormattableString.Invariant($" origin={matrix.m03:R} scale={matrix.m00:R} width={tracked.levelWidth} ground={bounds.min.x:R}:{bounds.max.x:R} edges={edges.min}:{edges.max}");
                    }
                }
                if (action == null && previous == status && remaining != 0) return;
                previous = status;
                TryLog(log, LogLevel.Info, $"Level timeline seq={++sequence} frame={Time.frameCount} revision={revision} event={action ?? "tick"} {status}");
                if (remaining == 0) tracked = null;
            }
            catch (Exception)
            {
                tracked = null;
                remaining = 0;
                TryLog(log, LogLevel.Warning, $"Level timeline seq={++sequence} unavailable");
            }
            finally { busy = false; }
        }
    }
}
