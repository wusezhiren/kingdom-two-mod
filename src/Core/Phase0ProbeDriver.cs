using BepInEx.Logging;
using Il2CppInterop.Runtime.Attributes;
using KingdomThreeIslands.Patches;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace KingdomThreeIslands.Core;

using Level = DifficultyData.DifficultyLevel;

/// <summary>独立于原生菜单回调的只读阶段 0 心跳。</summary>
public sealed class Phase0ProbeDriver : MonoBehaviour
{
    private const int MaxInstances = 32;
    private const int MaxPanels = 32;
    private ManualLogSource? _log;
    private long _nextSample;
    private long _nextHeartbeat;
    private string? _lastObservation;
    private bool _sampleFailed;
    private readonly ProbeSampling.First _rules = new(rules: true);
    private readonly ProbeSampling.First _screen = new(rules: false);
    private StorageBackend _backend;
    private string? _lastBackendIssue;

    public Phase0ProbeDriver(IntPtr ptr) : base(ptr) { }

    [HideFromIl2Cpp]
    internal void StartObserving(ManualLogSource log) => Volatile.Write(ref _log, log);

    [HideFromIl2Cpp]
    internal void StopObserving()
    {
        Volatile.Write(ref _log, null);
        _backend = StorageBackend.Unknown;
        _lastBackendIssue = null;
    }

    public void OnDisable() => StopObserving();
    public void OnDestroy() => StopObserving();

    public void Update()
    {
        var log = Volatile.Read(ref _log);
#if PROFILE_DRILL
        if (log != null) ProfileDrill.Tick();
#endif
#if LEVEL_OBSERVATION
        if (log != null) CampaignProbePatches.SampleLevel();
#endif
        var now = Environment.TickCount64;
        if (log is null || now < _nextSample) return;
        // Unity 主线程实时门控，不受暂停或 timeScale 影响；查询异常也不重试到下一秒之前。
        _nextSample = now + 1000;

        ObserveDifficulty(log, true);
        ObserveDifficulty(log, false);
        CampaignProbePatches.ObserveStructure(log);
        ObserveBackend(log);
        try
        {
            Sample(log, now);
            _sampleFailed = false;
        }
        catch (Exception)
        {
            // 不在异常路径读取 Unity 或异常详情；下一次成功采样重新输出完整心跳。
            _lastObservation = null;
            if (_sampleFailed || !ReferenceEquals(log, Volatile.Read(ref _log))) return;
            _sampleFailed = true;
            CampaignProbePatches.TryLog(log, LogLevel.Warning, "Phase 0 observer sample failed; retrying on a later tick.");
        }
    }

    // 规则按秒限次；难度页尚未出现不算失败。首个有效样本保留到日志写入成功。
    [HideFromIl2Cpp]
    private void ObserveDifficulty(ManualLogSource log, bool rules)
    {
        try
        {
            if (!ReferenceEquals(log, Volatile.Read(ref _log))) return;
            var sampler = rules ? _rules : _screen;
            if (sampler.Observe(rules ? ReadDifficultyRules : ReadDifficultyScreen,
                line => ReferenceEquals(log, Volatile.Read(ref _log)) && CampaignProbePatches.TryLog(log, LogLevel.Info, line)) &&
                ReferenceEquals(log, Volatile.Read(ref _log)))
                CampaignProbePatches.TryLog(log, LogLevel.Warning, rules
                    ? "T05b difficulty rules: budget exhausted."
                    : "T05b difficulty screen: budget exhausted.");
        }
        catch (Exception) { /* 不影响其他探针。 */ }
    }

    [HideFromIl2Cpp]
    private static string? ReadDifficultyRules()
    {
        // 仅访问原生字段；不经过 Inst、difficultyLevels 或任何初始化路径。
        var holder = BiomeHolder.inst;
        if (holder == null) return null;
        var levels = holder._difficultyLevels_k__BackingField;
        if (levels == null ||
            !levels.TryGetValue(Level.Normal, out var normal) || normal == null || normal.difficultyLevel != Level.Normal ||
            !levels.TryGetValue(Level.Hard, out var hard) || hard == null || hard.difficultyLevel != Level.Hard ||
            !levels.TryGetValue(Level.VeryHard, out var veryHard) || veryHard == null || veryHard.difficultyLevel != Level.VeryHard)
            return null;
        return $"T05b difficulty rules: Normal=2 [{FormatRules(normal)}]; Hard=3 [{FormatRules(hard)}]; VeryHard=4 [{FormatRules(veryHard)}].";
    }

    [HideFromIl2Cpp]
    private static string FormatRules(DifficultyData data) => FormattableString.Invariant(
        $"difficultyMultiplier={data.difficultyMultiplier:R}, difficultyMultiplierBosses={data.difficultyMultiplierBosses:R}, difficultyMultiplierBBBCrushers={data.difficultyMultiplierBBBCrushers:R}, retaliationMultiplier={data.retaliationMultiplier:R}, portalDefenseMultiplier={data.portalDefenseMultiplier:R}, eventMultiplier={data.eventMultiplier:R}, portalHealthAddition={data.portalHealthAddition}, levelSizeAddition={data.levelSizeAddition}, maskedTrollHealthAddition={data.maskedTrollHealthAddition}, BerryBushCount={data.BerryBushCount}, FallingStoneToughTrollChance={data.FallingStoneToughTrollChance:R}, BBBDefenseCooldown={data.BBBDefenseCooldown:R}, allowAchievements={data.allowAchievements}");

    [HideFromIl2Cpp]
    private static string? ReadDifficultyScreen()
    {
        var menus = Object.FindObjectsByType<BiomeSelect>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (var i = 0; i < Math.Min(menus.Length, MaxInstances); i++)
        {
            var menu = menus[i];
            if (menu == null || !menu.isActiveAndEnabled || !menu._isShown ||
                menu._activeScreen != BiomeSelect.Screen.DifficultySelect) continue;
            var screen = menu._difficultySelectScreen;
            if (screen == null || !screen.gameObject.activeInHierarchy) continue;
            var selected = menu._selectedDifficultyIndex;
            if ((uint)selected > (uint)Level.VeryHard) continue;
            return $"T05b difficulty screen: first visible sample selected={selected} ({(int)selected}); input timing unknown, not default proof.";
        }
        return null;
    }

    [HideFromIl2Cpp]
    private void ObserveBackend(ManualLogSource log)
    {
        if (_backend != StorageBackend.Unknown) return;
        StorageBackend backend;
        string? issue;
        try
        {
            backend = MenuProbeSnapshot.ReadBackend();
            issue = backend switch
            {
                StorageBackend.Unknown => "Unknown (identity unavailable)",
                StorageBackend.Other => "Other (backend unrecognized)",
                _ => null
            };
        }
        catch (Exception)
        {
            backend = StorageBackend.Unknown;
            issue = "Unknown (read failure)";
        }

        if (issue != null && issue == _lastBackendIssue) return;
        if (!ReferenceEquals(log, Volatile.Read(ref _log))) return;
        if (!CampaignProbePatches.TryLog(log, LogLevel.Info,
            $"Phase 0 storage backend observed: {issue ?? backend.ToString()}; read-only identity, not persistence proof.")) return;
        // 未识别只去重，白名单结果成功输出后才停止读取。
        if (!ReferenceEquals(log, Volatile.Read(ref _log))) return;
        _lastBackendIssue = issue;
        if (issue == null) _backend = backend;
    }

    [HideFromIl2Cpp]
    private void Sample(ManualLogSource log, long now)
    {
        var scene = ReadActiveScene();
        var flow = MenuProbeSnapshot.ReadFlow();
        var menu = ReadInstances<Menu>("Menu", MaxInstances / 2, ReadMenu, out var inspected, readInactive: true);
        var remainingPanels = MaxPanels;
        // 给两个类型各留机会；菜单类型没用完的预算可给档槽菜单。
        var slots = ReadInstances<UI.SaveSlotsMenu>("UI.SaveSlotsMenu", MaxInstances - inspected,
            instance => CampaignProbePatches.ReadSlotMenu(instance, ref remainingPanels), out _, readInactive: true);
        var observation = $"activeScene={scene}; flow (state only, not input routing): {flow}; " +
            $"loadedSceneObjects (including inactive): {menu}; {slots}";
        var changed = observation != _lastObservation;
        if ((!changed && now < _nextHeartbeat) || !ReferenceEquals(log, Volatile.Read(ref _log))) return;

        // 变化立即输出，静态状态只重复心跳，不重复候选详情。
        var message = changed ? observation : $"activeScene={scene}; unchanged since previous observation";
        if (CampaignProbePatches.TryLog(log, LogLevel.Info, $"Phase 0 observer heartbeat: {message}."))
        {
            _lastObservation = observation;
            _nextHeartbeat = now + 10000;
        }
    }

    private static string ReadActiveScene()
    {
        try
        {
            var scene = SceneManager.GetActiveScene();
            return scene.IsValid() ? $"{SceneName(scene)} (loaded={scene.isLoaded})" : "<invalid>";
        }
        catch (Exception ex) { return $"<read failed: {ex.GetType().Name}>"; }
    }

    private static string SceneName(Scene scene)
    {
        var name = scene.name;
        return string.IsNullOrEmpty(name) ? "<unnamed>" : $"\"{name[..Math.Min(name.Length, 100)].Replace('\r', ' ').Replace('\n', ' ')}\"";
    }

    private static string ReadInstances<T>(string type, int budget, Func<T, string> read, out int inspected,
        bool readInactive = false)
        where T : Behaviour
    {
        inspected = 0;
        try
        {
            // 不查询通用 MonoBehaviour；Unity 返回该类型匹配项，托管端只检查预算内的实例。
            var instances = Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var total = instances.Length;
            var count = Math.Min(total, budget);
            var active = 0;
            var failures = 0;
            var details = new List<string>();
            for (; inspected < count; inspected++)
            {
                try
                {
                    var instance = instances[inspected];
                    if (instance == null) continue;
                    var enabled = instance.isActiveAndEnabled;
                    if (enabled) active++;
                    if (enabled || readInactive)
                        details.Add($"[scene={SceneName(instance.gameObject.scene)}; activeAndEnabled={enabled}; {read(instance)}]");
                }
                catch (Exception ex)
                {
                    failures++;
                    details.Add($"[candidate read failed: {ex.GetType().Name}]");
                }
            }
            details.Sort(StringComparer.Ordinal);
            return $"{type} found={total}, inspected={inspected}, activeAndEnabled={active}, readFailures={failures}" +
                (inspected < total ? ", truncated" : "") + (details.Count == 0 ? "" : $" {string.Join(" ", details)}");
        }
        catch (Exception ex) { return $"{type} query failed ({ex.GetType().Name}); presence unknown"; }
    }

    private static string ReadMenu(Menu menu) => MenuProbeSnapshot.ReadMenu(menu, out _);
}
