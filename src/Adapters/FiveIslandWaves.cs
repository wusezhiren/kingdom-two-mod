using HarmonyLib;
using KingdomThreeIslands.Models;
using UnityEngine;
using Budget = KingdomThreeIslands.Models.FiveIslandWaveBudget;
using QueueList = Il2CppSystem.Collections.Generic.List<EnemyBlueprint>;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// Observe one successful native dispatch. GetEnemies also serves previews and special
// spawners, so never scale its return or edit curves on the shared Wave asset.
internal sealed class FiveIslandWaves(V voyage, Func<bool> verified, Action<string> trace) : IDisposable
{
    private static FiveIslandWaves? active;
    [ThreadStatic] private static Dispatch? pending;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly HashSet<uint> seen = new();
    private Level? level;
    private EnemyManager? manager;
    private Kingdom? kingdom;
    private bool disposed;
    internal string Stage { get; private set; } = "idle";
    internal int Expanded { get; private set; }

    internal static void Install(Harmony hooks)
    {
        var target = AccessTools.DeclaredMethod(typeof(EnemyManager), nameof(EnemyManager.SpawnWave),
            [typeof(Wave), typeof(int), typeof(int), typeof(int), typeof(Side), typeof(bool)]);
        if (target == null || target.ReturnType != typeof(bool) || target.MetadataToken != 0x06002ffc ||
            target.Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858"))
            throw new NotSupportedException();
        hooks.Patch(target, prefix: new HarmonyMethod(typeof(FiveIslandWaves), nameof(Begin)),
            postfix: new HarmonyMethod(typeof(FiveIslandWaves), nameof(End)),
            finalizer: new HarmonyMethod(typeof(FiveIslandWaves), nameof(Release)));
    }

    internal bool Activate()
    {
        if (disposed || active != null || thread != Environment.CurrentManagedThreadId) return false;
        try
        {
            Stage = "session";
            voyage.RequireActiveIsland(voyage.Capture().Owner, voyage.Current);
            var world = Managers._Inst;
            level = world._level;
            manager = world.enemies;
            kingdom = world.kingdom;
            if (!Current() || active != null) return false;
            active = this;
            Stage = "active";
            return true;
        }
        catch (Exception) { return false; }
    }

    private bool Current()
    {
        if (disposed || thread != Environment.CurrentManagedThreadId || !verified() || disposed) return false;
        var world = Managers._Inst;
        return level != null && world?._level == level && manager != null && world.enemies == manager &&
            kingdom != null && world.kingdom == kingdom && kingdom.playerOne != null &&
            kingdom.playerOne.hasLocalAuthority && !NetworkBigBoss.IsOnline && !NetworkBigBoss.IsClientPresent &&
            world.game.currentLand == voyage.Current - 1 && world.game.state == Game.State.Playing &&
            world.game.InPlayableState && ProgramDirector.state == ProgramDirector.State.RunningGame &&
            BiomeHolder.inst?.BiomeIndex == BiomeHolder.OakAndBirchBiomeIndex && !Level.isGenerating &&
            !IslandSaveData.poppingObjectsToScene && !IslandSaveData.isSavingGame &&
            IslandSaveData._currentlySavingIsland == null && !ProgramDirector.reloadingAfterLoadFailure;
    }

    internal sealed class Dispatch(FiveIslandWaves session, Wave wave, Budget.Window kind)
    {
        internal readonly FiveIslandWaves Session = session;
        internal readonly Wave Source = wave;
        internal readonly WaveType Type = wave.type;
        internal readonly Budget.Window Kind = kind;
        internal readonly int Frame = Time.frameCount;
        internal readonly Dictionary<int, (Portal Portal, IntPtr[] Before)> Portals = new();
        internal bool Invalid;
    }

    private static EnemyBlueprint[] Snapshot(Portal portal)
    {
        var queue = portal._spawnQueue;
        if (queue == null) return [];
        var items = new EnemyBlueprint[queue.Count];
        for (int i = 0; i < items.Length; i++) items[i] = queue[i] ?? throw new InvalidDataException();
        return items;
    }

    internal static void Begin(EnemyManager __instance, Wave __0, out Dispatch? __state)
    {
        __state = null;
        var session = active;
        if (session == null || Environment.CurrentManagedThreadId != session.thread) return;
        if (pending != null) { pending.Invalid = true; return; }
        try
        {
            if (__instance != session.manager || __0 == null || !session.Current() ||
                __instance.isEndlessNight || __0 == __instance.debugWave) return;
            var tutorial = Managers._Inst.tutorial;
            if (tutorial == null || tutorial.TutorialsEnabled && !TutorialManager.IsStartingTutorialComplete) return;
            var kind = __0.type switch
            {
                WaveType.Regular => __instance.isRedMoon ? Budget.Window.BloodMoon : Budget.Window.Night,
                WaveType.BossWave => Budget.Window.BloodMoon,
                WaveType.Retaliation => Budget.Window.Retaliation,
                _ => Budget.Window.Unknown
            };
            if (kind == Budget.Window.Unknown) return;
            session.Stage = "snapshot";
            var dispatch = new Dispatch(session, __0, kind);
            foreach (var portal in session.kingdom!._portals)
            {
                if (portal == null) return;
                dispatch.Portals.Add(portal.GetInstanceID(), (portal, Snapshot(portal).Select(b => b.Pointer).ToArray()));
            }
            pending = __state = dispatch;
        }
        catch (Exception) { session.Log("skip=snapshot"); }
    }

    internal static void End(EnemyManager __instance, Wave __0, bool __result, Dispatch? __state)
    {
        if (__state == null || __state != pending || !__result || __state.Invalid) return;
        var session = __state.Session;
        try
        {
            if (session != active || __instance != session.manager || __0 != __state.Source ||
                __0 == null || __0.type != __state.Type || !session.Current()) return;
            session.Expand(__state);
        }
        catch (Exception) { session.Log("skip=" + session.Stage); }
    }

    internal static void Release(Dispatch? __state)
    {
        if (__state != null && pending == __state) pending = null;
    }

    private sealed record Batch(Portal Portal, QueueList Native, EnemyBlueprint[] Items, bool Left)
    {
        internal EnemyBlueprint[] Ordinary { get; } = Items.Where(b =>
            b.type is EnemyType.TrollWeak or EnemyType.TrollMedium).ToArray();
        internal QueueList? Expanded;
        internal bool Unchanged() => Portal != null && Portal._spawnQueue?.Pointer == Native.Pointer &&
            Snapshot(Portal).Select(b => b.Pointer).SequenceEqual(Items.Select(b => b.Pointer));
    }

    private void Expand(Dispatch dispatch)
    {
        Stage = "queues";
        var batches = new List<Batch>();
        float center = kingdom!._campfireWorldPosition;
        if (!float.IsFinite(center) || dispatch.Portals.Count != kingdom._portals.Count) return;
        foreach (var portal in kingdom._portals)
        {
            if (portal == null || !dispatch.Portals.TryGetValue(portal.GetInstanceID(), out var old) ||
                old.Portal != portal) return;
            var items = Snapshot(portal);
            if (items.Select(b => b.Pointer).SequenceEqual(old.Before)) continue;
            float x = portal.transform.position.x;
            if (old.Before.Length != 0 || items.Length == 0 || !float.IsFinite(x) || x == center ||
                !portal.isActiveAndEnabled || portal.gameObject.scene.handle != level!.gameObject.scene.handle ||
                items.Any(b => b.waveType != dispatch.Type)) return;
            batches.Add(new(portal, portal._spawnQueue, items, x < center));
        }
        if (batches.Count == 0 || batches.GroupBy(b => b.Left).Any(g => g.Count() != 1))
        { Log("skip=queues"); return; }
        Stage = "wave";
        uint id = batches.SelectMany(b => b.Items).Select(b => b.waveID).Distinct().Single();
        if (!seen.Add(id)) return;
        int Count(bool left) => batches.Where(b => b.Left == left).Sum(b => b.Ordinary.Length);
        int l = Count(true), r = Count(false);
        var plan = Budget.Calculate(voyage, new(voyage.Capture().Owner, voyage.Current, dispatch.Kind,
            (int)(id & int.MaxValue), l, r));
        if (plan.Total == (long)l + r) { Log($"id={id} original={l}/{r} extra=0"); return; }
        Stage = "prefab";
        bool mix = plan.AllowMix && CanMix();
        int mixed = 0;
        Stage = "build";
        foreach (var batch in batches)
        {
            int extra = checked((int)((batch.Left ? plan.Left : plan.Right) - batch.Ordinary.Length));
            if (extra == 0) continue;
            var queue = new QueueList(checked(batch.Items.Length + extra));
            foreach (var b in batch.Items) queue.Add(b);
            for (int i = 0; i < extra; i++)
            {
                var source = batch.Ordinary[i % batch.Ordinary.Length];
                var type = source.type;
                // One foreign ordinary per reinforced side, strictly within the extra budget.
                if (i == 0 && mix) { type = EnemyType.Lurker; mixed++; }
                queue.Add(new EnemyBlueprint(type, id) {
                    waveType = dispatch.Type, trollRetreatAtDawn = source.trollRetreatAtDawn });
            }
            batch.Expanded = queue;
        }
        Stage = "publish";
        if (!Current() || active != this || dispatch.Invalid || dispatch.Frame != Time.frameCount ||
            batches.Any(b => !b.Unchanged())) return;
        try
        {
            foreach (var batch in batches)
                if (batch.Expanded != null) batch.Portal._spawnQueue = batch.Expanded;
            foreach (var batch in batches)
                if (batch.Expanded != null && batch.Portal._spawnQueue?.Pointer != batch.Expanded.Pointer)
                    throw new InvalidOperationException();
        }
        catch (Exception)
        {
            foreach (var batch in batches)
                if (batch.Expanded != null && batch.Portal._spawnQueue?.Pointer == batch.Expanded.Pointer)
                    batch.Portal._spawnQueue = batch.Native;
            throw;
        }
        Expanded++;
        Stage = "expanded";
        Log($"id={id} kind={dispatch.Kind} original={l}/{r} planned={plan.Left}/{plan.Right} mixed={mixed}");
    }

    private bool CanMix()
    {
        try
        {
            var prefab = manager!.lurkerPrefab;
            return prefab != null && prefab._type == EnemyType.Lurker && !prefab.gameObject.scene.IsValid() &&
                prefab.GetComponent<Lurker>() != null && manager.GetPrefab(EnemyType.Lurker) == prefab;
        }
        catch (Exception) { return false; }
    }

    private void Log(string message)
    {
        try { trace("waves " + message); }
        catch (Exception) { }
    }

    public void Dispose()
    {
        disposed = true;
        if (active == this) active = null;
    }
}
