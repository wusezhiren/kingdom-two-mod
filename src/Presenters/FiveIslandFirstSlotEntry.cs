using BepInEx.Logging;
using Il2CppInterop.Runtime.Attributes;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Patches;
using UnityEngine;

namespace KingdomThreeIslands.Presenters;

public sealed class FiveIslandFirstSlotEntry : MonoBehaviour
{
    private readonly FiveIslandPreviewLifetime _preview = new();
    private FiveIslandRoutePreview? _routePreview;
    private FiveIslandInputPreview? _inputPreview;
    private FiveIslandEntryFlow _flow { [HideFromIl2Cpp] get => _preview.Flow; }
    private ManualLogSource? _log;
    private ManualLogSource? _cleanupLog;
    private GUIStyle? _labelStyle;
    private GUIStyle? _disabledLabelStyle;
    private GUIStyle? _litStyle;
    private FiveIslandCarousel? _carousel;
    private FiveIslandCarousel.Selection? _trialChoice;
    private GUIStyle? _notice;
    private bool _allowPreview;
    private bool _lostFocus;
    private Exception? _drawFailure;
    private string _stage = "start";
    private bool _previewKeyBlocked;
    private bool _reportedBlockedKey;
#if ISLAND_SCENE_DRILL
    private IslandSceneDrill? _sceneDrill;
#endif
#if NATIVE_SLOT_DRILL
    private NativeSlotView? _slotView;
    private NativeCopyWrite? _copyWrite;
    private FiveIslandCarousel.Selection? _frozen;

    [HideFromIl2Cpp]
    private void RetireWrite()
    {
        _copyWrite?.Revoke();
        if (_copyWrite?.Pending != true) _copyWrite = null;
    }
#endif
    private string _bindingStage = "input";

    public FiveIslandFirstSlotEntry(IntPtr ptr) : base(ptr) { }

    [HideFromIl2Cpp]
    internal void StartEntry(ManualLogSource log) => StartEntry(log, true, false);

    [HideFromIl2Cpp]
    internal void StartEntry(ManualLogSource log, bool showLauncher, bool allowPreview) =>
        StartEntry(log, showLauncher, allowPreview, true);

    [HideFromIl2Cpp]
    internal void StartEntry(ManualLogSource log, bool showLauncher, bool allowPreview, bool hotkeys)
    {
        if (_log != null) StopEntry();
        _log = log;
        if (showLauncher)
        {
            _carousel = new FiveIslandCarousel(log);
            _carousel.Install();
        }
        _allowPreview = allowPreview;
        CampaignProbePatches.TryLog(log, LogLevel.Info, $"Five-island entry: launcher={showLauncher}, preview={allowPreview}.");
    }

    [HideFromIl2Cpp]
    internal void StopEntry()
    {
        var log = _cleanupLog ??= _log;
        _log = null;
#if ISLAND_SCENE_DRILL
        _sceneDrill?.Dispose();
        _sceneDrill = null;
#endif
        _flow.SetHome(default, default, false, false);
        _carousel?.Stop();
        _carousel = null;
        _trialChoice = null;
        _notice = null;
        _previewKeyBlocked = false;
        _reportedBlockedKey = false;
        _drawFailure = null;
        _preview.Stop();
        _inputPreview = null;
        _routePreview = null;
#if NATIVE_SLOT_DRILL
        RetireWrite();
        _slotView?.Dispose();
        _slotView = null;
        _frozen = null;
#endif
        _cleanupLog = null;
        if (log != null) ReportHooks(log, _preview.CloseReason);
        _labelStyle = null;
        _disabledLabelStyle = null;
        _litStyle = null;
        if (log is not null) CampaignProbePatches.TryLog(log, LogLevel.Info, "Five-island preview entry stopped.");
    }

    public void OnDisable() => StopEntry();
    public void OnDestroy() => StopEntry();

    [HideFromIl2Cpp]
    private void ReportHooks(ManualLogSource log, string phase)
    {
        const string owner = PluginInfo.PLUGIN_GUID + ".preview.lifecycle";
        try
        {
            var count = HarmonyLib.Harmony.GetAllPatchedMethods().Sum(target =>
                HarmonyLib.Harmony.GetPatchInfo(target)?.Prefixes.Count(p => p.owner == owner) ?? 0);
            CampaignProbePatches.TryLog(log, LogLevel.Info, $"Preview {phase} owner prefixes={count}");
        }
        catch (Exception) { CampaignProbePatches.TryLog(log, LogLevel.Warning, "Preview owner count unavailable"); }
    }

    public void OnApplicationFocus(bool focused)
    {
        if (!focused) _lostFocus = true;
    }

    public void Update()
    {
        if (_log is not { } log) return;
        var attached = _preview.Attached;
        try
        {
            if (_drawFailure is { } error) { Fail(log, error); return; }
            _stage = "update";
            _stage = "carousel";
            _carousel?.Tick();
            if (_lostFocus || !Application.isFocused)
            {
                _lostFocus = false;
                _carousel?.CancelTrial();
                _trialChoice = null;
                _preview.LoseFocus();
                return;
            }
            var previous = _flow.Page;
            // 菜单试航只占用本次轮播确认，不经过诊断开档演练。
            _carousel?.RefreshTrial(previous == FiveIslandEntryPage.Closed && !_preview.Attached);
            if (_carousel?.Trial is { } trial)
            {
                if (!ReferenceEquals(_trialChoice, trial))
                {
                    _trialChoice = trial;
                    _routePreview = new FiveIslandRoutePreview(RandomSeed(), trial.Difficulty);
                    _inputPreview = new FiveIslandInputPreview();
                    _inputPreview.Tick();
                    return;
                }
                var route = _routePreview!;
                var input = _inputPreview!;
                bool confirm = Input.GetKeyDown(KeyCode.Space) && Unmodified();
                int before = route.Current;
                input.Tick(confirm && route.Manual);
                if (confirm && !route.Manual && input.Navigation == Models.FiveIslandControls.Action.None) route.Next();
                else route.Navigate(input.Navigation);
                if (before != route.Current) CampaignProbePatches.TryLog(log, LogLevel.Info,
                    $"Menu trial arrival island={route.Current} difficulty={trial.Difficulty} manual={route.Manual}");
                return;
            }
            if (_trialChoice != null) { _trialChoice = null; return; }
            if (!_allowPreview) return;
            if (previous == FiveIslandEntryPage.Closed && _preview.Attached)
            {
                _preview.Stop("deferred close");
                return;
            }
            var advance = _allowPreview && !_flow.Choosing && PreviewKey(KeyCode.F8);
            if (!advance && previous == FiveIslandEntryPage.Closed) return;
#if NATIVE_SLOT_DRILL
            if (previous == FiveIslandEntryPage.Closed)
            {
                if (_copyWrite?.Pending == true) return;
                _frozen = _carousel?.ReadSelection();
                if (_frozen == null) return;
                CampaignProbePatches.TryLog(log, LogLevel.Info, $"Native choice frozen difficulty={_frozen.Difficulty}");
            }
            else if (_frozen == null || _carousel?.ReadSelection() != _frozen)
            {
                _preview.Stop("choice changed");
                CampaignProbePatches.TryLog(log, LogLevel.Info, "Native choice invalidated; reconfirm required");
                return;
            }
#endif
            Refresh(advance, _allowPreview && previous != FiveIslandEntryPage.Closed && PreviewKey(KeyCode.F9));
            if (_flow.Page == FiveIslandEntryPage.Preview)
            {
                var entering = previous != FiveIslandEntryPage.Preview;
                if (entering)
                {
                    _routePreview = new FiveIslandRoutePreview(RandomSeed());
#if NATIVE_SLOT_DRILL
                    var choice = _frozen!;
                    var session = _flow.Session;
                    var outcome = NativeSlotDrill.Run(choice.Difficulty, () => _flow.IsCurrent(session) && !_lostFocus &&
                        Application.isFocused && ReferenceEquals(_frozen, choice) && _carousel?.ReadSelection() == choice,
                        out _copyWrite, out var restart);
                    CampaignProbePatches.TryLog(log, LogLevel.Info, outcome);
                    if (outcome.Contains("snapshot=PASS")) _slotView = new NativeSlotView(log, restart);
#endif
                }
#if NATIVE_SLOT_DRILL
                _slotView?.Tick();
                if (_slotView is { Finished: true } && _copyWrite?.Completion(_slotView) is { } status)
                {
                    CampaignProbePatches.TryLog(log, LogLevel.Info, "Native copy write " + status);
                    RetireWrite();
                }
#endif
                var route = _routePreview!;
                var input = _inputPreview ??= new FiveIslandInputPreview();
                input.Tick(advance && route.Manual);
                if (advance && !route.Manual)
                {
                    input.CancelSelection();
                    if (!entering) route.Next();
                }
                else route.Navigate(input.Navigation);
            }
            if (_flow.Page == previous) return;
            if (_flow.Page == FiveIslandEntryPage.Closed)
                CampaignProbePatches.TryLog(log, LogLevel.Info, "Five-island preview closed; session cleared.");
            else if (_flow.Page == FiveIslandEntryPage.Entry)
                CampaignProbePatches.TryLog(log, LogLevel.Info, "Five-island preview opened.");
            else if (_flow.Page == FiveIslandEntryPage.Confirm)
                CampaignProbePatches.TryLog(log, LogLevel.Info, "Five-island preview awaiting confirmation.");
            else if (_flow.Page == FiveIslandEntryPage.Preview)
                CampaignProbePatches.TryLog(log, LogLevel.Info, "Five-island in-memory preview prepared; no campaign started.");
        }
        catch (Exception ex) { Fail(log, ex); }
        finally
        {
#if ISLAND_SCENE_DRILL
#if AUTO_SCENE_DRILL
            if (_log != null && _carousel?.SceneTestHome == true && _flow.Page == FiveIslandEntryPage.Closed
#if PRIVATE_BLOCK_DRILL
                && Core.ProfileDrill.ReadyForBlocks
#endif
                )
                (_sceneDrill ??= new IslandSceneDrill(log)).RunFixture();
            else _sceneDrill?.AbortFixture();
#else
            if (_trialChoice != null && _routePreview != null && _log != null)
                (_sceneDrill ??= new IslandSceneDrill(log)).Tick(_routePreview.Voyage, _routePreview.Owner);
            else if (_sceneDrill != null && _sceneDrill.Close()) _sceneDrill = null;
#endif
#endif
            if (_flow.Page != FiveIslandEntryPage.Preview && _trialChoice == null) { _routePreview = null; _inputPreview = null; }
#if NATIVE_SLOT_DRILL
            if (_flow.Page != FiveIslandEntryPage.Preview) { RetireWrite(); _slotView?.Dispose(); _slotView = null; }
            if (_flow.Page == FiveIslandEntryPage.Closed) _frozen = null;
#endif
            if (attached != _preview.Attached) ReportHooks(log, _preview.Attached ? "open" : _preview.CloseReason);
        }
    }

    [HideFromIl2Cpp]
    private static long RandomSeed() => BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0);

    public void OnGUI()
    {
        if (_log == null || _drawFailure != null) return;
        try
        {
            _stage = "event";
            if (Event.current?.type != EventType.Repaint) return;
#if PRIVATE_BLOCK_DRILL
            if (ProfileDrill.VerifiedIsland is > 0 and var land)
            {
                EnsureStyles();
                _notice ??= new GUIStyle(_labelStyle) { alignment = TextAnchor.MiddleCenter };
                _notice.fontSize = Math.Clamp(Screen.height / 45, 14, 32);
                _notice.normal.textColor = new Color(1f, .84f, .52f);
                GUI.Label(new Rect(0, Screen.height * .025f, Screen.width, Screen.height * .055f),
                    $"五岛战役  ·  第 {land} 岛  /  5  ·  隔离试玩", _notice);
                return;
            }
#endif
            if (_flow.Page != FiveIslandEntryPage.Closed || (_trialChoice != null && _carousel?.Trial == _trialChoice)) Draw();
            else if (_carousel?.DifficultyVisible == true)
            {
                EnsureStyles();
                _notice ??= new GUIStyle(_labelStyle) { alignment = TextAnchor.MiddleCenter };
                _notice.fontSize = Math.Clamp(Screen.height / 38, 14, 40);
                _notice.normal.textColor = new Color(1f, .84f, .52f);
                GUI.Label(new Rect(0, Screen.height * .19f, Screen.width, Screen.height * .09f),
#if PRIVATE_BLOCK_DRILL
                    ProfileDrill.AwaitingIslandChoice ? "五岛战役 · 确认新建隔离试玩" :
#endif
                    "五岛战役 · 确认进入试航（不存档）", _notice);
            }
        }
        catch (Exception ex) { _drawFailure = ex; }
    }

    [HideFromIl2Cpp]
    private void Refresh(bool advance, bool cancel)
    {
        // 只从启动 Loader 取选择器；每次更新都重新验证原生实例与子页。
        _stage = "selector";
        var loader = Loader._Inst;
        var selector = loader == null ? null : loader._biomeSelect;
        if (selector == null || !selector.isActiveAndEnabled || !selector.gameObject.activeInHierarchy || !selector.IsShown)
        {
            _flow.SetHome(default, default, false, false);
            if (_allowPreview) _preview.Stop(cancel ? "cancel" : "context change");
            return;
        }
        _stage = "panel";
        var screen = selector._activeScreen;
        var panel = screen switch
        {
            BiomeSelect.Screen.BiomeSelect => selector._biomeSelectScreen,
            BiomeSelect.Screen.DifficultySelect => selector._difficultySelectScreen,
            BiomeSelect.Screen.SkinSelect => selector._skinSelectScreen,
            _ => null
        };
        var pointer = panel != null && panel.gameObject.activeInHierarchy ? panel.Pointer : IntPtr.Zero;
        if (screen == BiomeSelect.Screen.BiomeSelect && pointer != IntPtr.Zero &&
            !MenuProbeSnapshot.IsLauncherVisible(selector._rootCanvasGroup, panel!.gameObject))
            pointer = IntPtr.Zero;
        if (_allowPreview && (advance || _preview.Attached || _flow.Page != FiveIslandEntryPage.Closed))
            _preview.Refresh(selector.Pointer, (int)screen, pointer, advance, cancel);
    }

    [HideFromIl2Cpp]
    private static bool Unmodified()
    {
        try
        {
            return !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift) &&
                !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl) &&
                !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.RightAlt) &&
                !Input.GetKey(KeyCode.LeftCommand) && !Input.GetKey(KeyCode.RightCommand) &&
                !Input.GetKey(KeyCode.LeftWindows) && !Input.GetKey(KeyCode.RightWindows) && !Input.GetKey(KeyCode.AltGr);
        }
        catch (Exception) { return false; }
    }

    [HideFromIl2Cpp]
    private bool PreviewKey(KeyCode key)
    {
        try
        {
            if (!Input.GetKeyDown(key)) return false;
            _previewKeyBlocked = CheckBindings(new[] { key }) == 0;
            if (!_previewKeyBlocked)
            {
                _bindingStage = "modifiers";
                _previewKeyBlocked = !Unmodified();
            }
        }
        catch (Exception) { _previewKeyBlocked = true; }
        // 入口关闭时没有预览面板可显示按键被拒原因；每次挂载只报告一次。
        if (_previewKeyBlocked && !_reportedBlockedKey && _log is { } log)
            _reportedBlockedKey = CampaignProbePatches.TryLog(log, LogLevel.Info,
                $"Preview shortcut blocked at {_bindingStage}.");
        return !_previewKeyBlocked;
    }

    [HideFromIl2Cpp]
    private int CheckBindings(KeyCode[] keys)
    {
        _bindingStage = "ready";
        try { return ReadBindings(keys); }
        catch (Exception ex) { _bindingStage += " (" + ex.GetType().Name + ")"; return 0; }
    }

    // 将 Rewired 类型隔离在调用边界内，缺失程序集或接口也不能使卡片消失。
    [HideFromIl2Cpp, System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private int ReadBindings(KeyCode[] keys)
    {
        if (!Rewired.ReInput.isReady) return 0;
        _bindingStage = "roster";
        var players = Rewired.ReInput.players;
        var ids = players.GetPlayerIds(true);
        int count = players.allPlayerCount;
        if (ids == null || count <= 1 || count > 129 || count != players.playerCount + 1 || ids.Length != count) return 0;
        var seenPlayers = new HashSet<IntPtr>();
        int keyboardMaps = 0;
        int available = (1 << keys.Length) - 1;
        for (int p = 0; p < count; p++)
        {
            _bindingStage = "player";
            var player = players.GetPlayer(ids[p]);
            if (player == null || player.id != ids[p] || !seenPlayers.Add(player.Pointer)) return 0;
            _bindingStage = "maps";
            var maps = new Il2CppSystem.Collections.Generic.List<Rewired.ControllerMap>();
            int seen = player.controllers.maps.GetAllMaps(maps);
            if (seen < 0 || seen > 4096 || maps.Count != seen) return 0;
            for (int m = 0; m < seen; m++)
            {
                var map = maps[m];
                if (map == null) return 0;
                if (map.controllerType != Rewired.ControllerType.Keyboard) continue;
                keyboardMaps++;
                _bindingStage = "keyboard";
                for (int i = 0; i < keys.Length; i++)
                    if (map.ContainsKeyboardKey(keys[i], Rewired.ModifierKeyFlags.None)) available &= ~(1 << i);
            }
        }
        _bindingStage = "no keyboard maps";
        if (keyboardMaps == 0) return 0;
        _bindingStage = "roster recheck";
        if (!Rewired.ReInput.isReady || players.allPlayerCount != count || players.playerCount + 1 != count ||
            players.SystemPlayer == null || !seenPlayers.Contains(players.SystemPlayer.Pointer)) return 0;
        var current = players.GetPlayerIds(true);
        if (current == null || current.Length != count) return 0;
        for (int p = 0; p < count; p++) if (current[p] != ids[p]) return 0;
        _bindingStage = "key conflict";
        return available;
    }

    [HideFromIl2Cpp]
    private void Fail(ManualLogSource log, Exception ex)
    {
        CampaignProbePatches.TryLog(log, LogLevel.Warning,
            $"Five-island entry failure stage={_stage} type={ex.GetType().Name}.");
        StopEntry();
        CampaignProbePatches.TryLog(log, LogLevel.Warning, "Five-island preview unavailable; entry stopped safely.");
    }

    [HideFromIl2Cpp]
    private void Draw()
    {
        EnsureStyles();
        const int width = 300;
        var x = Math.Max(8, Screen.width - width - 12);
        const int y = 12;
        int inputTop = 62 + 24 * (_routePreview?.Lines.Length ?? 0);
        int previewHeight = inputTop + 136;
        bool trial = _trialChoice != null;
        var page = trial ? FiveIslandEntryPage.Preview : _flow.Page;
        GUI.Box(new Rect(x, y, width, page == FiveIslandEntryPage.Preview ? previewHeight : 174), string.Empty);
        GUI.Label(new Rect(x + 12, y + 8, 276, 24), trial ? $"五岛试航 · {_routePreview!.DifficultyName} · 不存档" : "独立五岛战役 · 第1槽", _labelStyle);
        var help = trial ? "Q/E 或 LB/RB 选岛 · 空格/LT 试航" : page == FiveIslandEntryPage.Preview ? "Q/E 或 LB/RB 选岛 · F8/LT 试航" : "使用 F8/F9 操作预览";
        GUI.Label(new Rect(x + 12, y + 32, 276, 24), !trial && _previewKeyBlocked ? "按键未确认或冲突 · 已禁用" : help, _labelStyle);

        switch (page)
        {
            case FiveIslandEntryPage.Entry:
                GUI.Label(new Rect(x + 12, y + 64, 276, 24), "五岛战役入口预览", _labelStyle);
                GUI.Label(new Rect(x + 12, y + 138, 276, 24), "F8 下一步     F9 取消", _labelStyle);
                break;
            case FiveIslandEntryPage.Confirm:
                GUI.Label(new Rect(x + 12, y + 60, 276, 24), "仅以第 1 槽为目标，不操作后续槽位。", _labelStyle);
                GUI.Label(new Rect(x + 12, y + 84, 276, 24), "当前试验版未开通真实开档。", _labelStyle);
                GUI.Label(new Rect(x + 12, y + 138, 276, 24), "F8 准备五岛战役     F9 取消", _labelStyle);
                break;
            case FiveIslandEntryPage.Preview when (trial || _flow.Session != null) && _routePreview is { } route:
                for (int i = 0; i < route.Lines.Length; i++)
                    GUI.Label(new Rect(x + 12, y + 60 + 24 * i, 276, 24), route.Lines[i], _labelStyle);
                if (_inputPreview is { } inputs)
                    for (int i = 0; i < 2; i++)
                    {
                        GUI.Label(new Rect(x + 12, y + inputTop + 48 * i, 276, 24), inputs.Hint(i), _labelStyle);
                        GUI.Label(new Rect(x + 12, y + inputTop + 24 + 48 * i, 276, 24), trial ? inputs.Feedback(i).Replace("F8", "空格") : inputs.Feedback(i), _labelStyle);
                    }
                var controls = trial ? (route.Manual ? "↑ 返回难度选择" : "空格 下一站    ↑ 返回难度选择") :
                    route.Manual ? "F9 退出试航 · 仅内存预览" : "F8 下一站   F9 退出 · 仅内存预览";
                GUI.Label(new Rect(x + 12, y + inputTop + 100, 276, 24), controls, _labelStyle);
                DrawMap(route, x, y + previewHeight + 4);
                break;
        }
    }

    [HideFromIl2Cpp]
    private void DrawMap(FiveIslandRoutePreview route, int x, int y)
    {
        if (Screen.height < y + 270 && x >= 312) { x -= 306; y = 12; }
        var bounds = new Rect(x, y, 300, 270);
        // 本机 IL2CPP 的 DrawTexture 重载不可用。叠加原生半透明框，压暗轮播背景。
        for (int layer = 0; layer < 3; layer++) GUI.Box(bounds, string.Empty);
        var selection = !route.Manual || _inputPreview?.SharedSelection == true ? route.Selection : _inputPreview?.Selector is int id
            ? $"ID {id} · {route.Selection}" : "设备已变更，请重新选岛";
        GUI.Label(new Rect(x + 12, y + 5, 276, 22), selection, _labelStyle);
        for (int i = 0; i < route.Map.Length; i++)
        {
            var row = route.Map[i];
            int top = y + 28 + i * 47;
            if (route.Destination == i + 1) GUI.Box(new Rect(x + 5, top, 290, 44), string.Empty);
            GUI.Label(new Rect(x + 12, top, 120, 22), row.Title, row.Current ? _litStyle : row.CanSail ? _labelStyle : _disabledLabelStyle);
            GUI.Label(new Rect(x + 155, top, 60, 22), "火把", row.Torch ? _litStyle : _disabledLabelStyle);
            GUI.Label(new Rect(x + 212, top, 82, 22), row.LighthouseLabel, row.Lighthouse ? _litStyle : _disabledLabelStyle);
            for (int j = 0; j < row.Markers.Length; j++)
            {
                var marker = row.Markers[j];
                GUI.Label(new Rect(x + 12 + j * 70, top + 21, 70, 22), marker.Name, marker.Lit ? _litStyle : _disabledLabelStyle);
            }
        }
    }

    [HideFromIl2Cpp]
    private void EnsureStyles()
    {
        if (_labelStyle is not null) return;
        const int maxFontCandidates = 32;
        _stage = "skin";
        var skin = GUI.skin;
        var label = new GUIStyle(skin.label);
        _stage = "font";
        var font = label.font;
        if (font == null) font = skin.font;
        if (font == null || !font.HasCharacter('战'))
        {
            // 首次建样式才回退：原生仍返回全部已加载字体的数组，只检查前 32 个候选。
            _stage = "font-search";
            var fonts = Resources.FindObjectsOfTypeAll<Font>();
            for (var i = 0; i < Math.Min(fonts.Length, maxFontCandidates); i++)
            {
                _stage = "font-check";
                var candidate = fonts[i];
                if (candidate == null || !candidate.HasCharacter('战')) continue;
                font = candidate;
                break;
            }
        }
        _stage = "label-style";
        if (font != null) label.font = font;
        var disabledLabel = new GUIStyle(label);
        disabledLabel.normal.textColor = new Color(.63f, .66f, .70f);
        _litStyle = new GUIStyle(label);
        _litStyle.normal.textColor = new Color(1f, .82f, .36f);
        _disabledLabelStyle = disabledLabel;
        _labelStyle = label;
    }
}
