using System.Reflection;
using BepInEx.Logging;
using KingdomThreeIslands.Core;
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
            BindingFlags.Static | BindingFlags.DeclaredOnly | BindingFlags.ExactBinding,
            null, new[] { typeof(int), typeof(int), typeof(int) }, null);
        if (save == null || save.IsGenericMethod || save.ReturnType != typeof(void)) throw new MissingMethodException();
        Add(save, 0x06008070, nameof(OnIslandSave));
    }

    private static void OnCleared() => ObserveLevel("cleared");
    private static void OnGenerated(Level __instance) => ObserveLevel("generated", __instance);
    private static void OnLoaded(Level __instance, bool __0) => ObserveLevel(__0 ? "loaded-save" : "loaded-new", __instance);
    private static void OnGameLoaded() => ObserveLevel("game-loaded");
    private static void OnPopped(bool __result) => ObserveLevel(__result ? "pop-ok" : "pop-failed");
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
        private readonly LevelWindow window = new();
        private long revision;
        private int sequence, remaining;
        private string? previous;
        private bool busy, interrupted;

        internal void Observe(ManualLogSource log, string? action, Level? level)
        {
            if (busy) { interrupted = true; return; }
            if (sequence >= 128 || action == null && remaining == 0) return;
            busy = true;
            try
            {
                var selected = SelectionRevision;
                if (revision != selected || action is "cleared" or "campaign-applied" ||
                    tracked is not null && (tracked == null || level != null && tracked != level))
                {
                    window.Reset();
                    tracked = null;
                    remaining = 0;
                    previous = null;
                    revision = selected;
                    action ??= "selection-changed";
                }
                if (action != null) window.Event(action);
                if (level != null) tracked = level;
                if (action != null && tracked != null) remaining = 120;
                if (action == null) remaining--;
                var generating = Level.isGenerating;
                var popping = IslandSaveData.poppingObjectsToScene;
                var saving = IslandSaveData.isSavingGame || IslandSaveData._currentlySavingIsland != null;
                var status = $"generating={generating} popping={popping} saving={saving}";
                LevelWindow.Sample? sample = null;
                int frame = Time.frameCount;
                if (tracked != null)
                {
                    var scene = tracked.gameObject.scene;
                    var managers = Managers._Inst;
                    var active = scene.IsValid() && scene.isLoaded && SceneManager.GetActiveScene().handle == scene.handle &&
                        tracked.isActiveAndEnabled && managers != null && managers._level == tracked;
                    status += $" active={active}";
                    var ground = tracked._groundCollider;
                    if (active && ground != null && ground.enabled && ground.gameObject.activeInHierarchy &&
                        ground.gameObject.scene.handle == scene.handle && !generating && !popping && !saving)
                    {
                        var matrix = tracked.transform.localToWorldMatrix;
                        var bounds = ground.bounds;
                        var edges = tracked._levelEdges;
                        int registered = IslandSaveData.registeredPersistents?.Count ?? -1;
                        int ids = IslandSaveData.idsByObject?.Count ?? -1;
                        int objects = IslandSaveData.objectsByID?.Count ?? -1;
                        status += $" registered={registered} ids={ids} objects={objects}";
                        status += FormattableString.Invariant($" origin={matrix.m03:R} scale={matrix.m00:R} width={tracked.levelWidth} ground={bounds.min.x:R}:{bounds.max.x:R} edges={edges.min}:{edges.max}");
                        if (matrix.m01 == 0 && matrix.m02 == 0 && selected == SelectionRevision)
                            sample = new(scene.handle, tracked.GetInstanceID(), ground.GetInstanceID(), registered, ids, objects,
                                matrix.m03, matrix.m00, tracked.levelWidth, bounds.min.x, bounds.max.x, edges.min, edges.max);
                    }
                }
                if (interrupted || selected != SelectionRevision) throw new InvalidOperationException();
                if (action == null) status += $" window={window.Tick(frame, sample)}";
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
