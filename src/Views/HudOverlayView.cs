using KingdomThreeIslands.Models;
using UnityEngine;

namespace KingdomThreeIslands.Views;

/// <summary>使用纯 IMGUI 绘制状态快照，不访问游戏业务对象。</summary>
public sealed class HudOverlayView
{
    private static GUIStyle? _labelStyle;
    private bool _loggedStyleFailure;
    private bool _loggedFirstDraw;
    private bool _loggedFirstSplitscreenDraw;
    private bool _loggedFirstSplitscreenP2Draw;

    /// <summary>根据 HUD 状态绘制日历、经济、技能与点位信息。</summary>
    public void Draw(HudViewState state, float scale, Action<string>? onDiagnostic = null)
    {
        if (Event.current is { type: not EventType.Repaint }) return;
        if (!state.IsInGameplay || state.Abilities.Count == 0) return;
        if (!TryEnsureStyles())
        {
            if (!_loggedStyleFailure)
            {
                _loggedStyleFailure = true;
                var skin = GUI.skin;
                onDiagnostic?.Invoke($"HUD styles unavailable: skinMissing={skin == null} labelMissing={skin == null || skin.label == null}");
            }
            return;
        }

        scale = Math.Clamp(scale, 0.5f, 2f);
        var viewportHeight = Screen.height * 0.5f - 10f;
        var labelStyle = _labelStyle!;
        var virtualBottom = Screen.height / scale;
        if (state.IsSplitscreen)
        {
            if (viewportHeight <= 0f || Screen.width <= 0) return;
            var effectiveScale = Math.Min(scale, Math.Clamp(viewportHeight / 280f, 0.55f, Math.Max(0.55f, scale)));
            // 窄窗口需要容纳三列，低窗口需要容纳主面板与冷却槽。
            scale = Math.Min(effectiveScale, Math.Min(Screen.width / 822f, viewportHeight / 216f));
            virtualBottom = viewportHeight / scale;
        }
        var prevFontSize = labelStyle.fontSize;
        var prevMatrix = GUI.matrix;
        var prevDepth = GUI.depth;
        var prevContent = GUI.contentColor;
        var prevColor = GUI.color;
        var prevBackground = GUI.backgroundColor;
        try
        {
            GUI.matrix = Matrix4x4.identity;
            GUI.depth = -1000;
            GUI.contentColor = Color.white;
            GUI.color = Color.white;
            if (state.IsSplitscreen)
                labelStyle.fontSize = Math.Max(1, Mathf.RoundToInt(prevFontSize * scale));
            var resourcesLabel = state.InfiniteResourcesEnabled ? "  [F10无限资源/耐力]" : string.Empty;
            GUI.backgroundColor = new Color(0.05f, 0.06f, 0.07f, 0.92f);
            GUI.Box(ScaledRect(12, state.IsSplitscreen ? 10 : 12, 420, state.IsSplitscreen ? 172 : 176, scale), string.Empty);
            GUI.backgroundColor = Color.white;
            GUI.Label(ScaledRect(22, 18, 398, 26, scale), $"第{state.Calendar.TotalDay}天 | 第{state.Calendar.IslandIndex + 1}岛 | {FormatSeason(state.Calendar.Season)} | 血月倒计时 {state.Calendar.DaysUntilBloodMoon}天", labelStyle);
            GUI.Label(ScaledRect(22, 43, 398, 26, scale), $"金币 {state.Economy.Coins}  宝石 {state.Economy.Gems}  银行 {state.Economy.Bank} (+{state.Economy.EstimatedInterest}){resourcesLabel}", labelStyle);
            GUI.Label(ScaledRect(22, 68, 398, 26, scale), $"平民 {state.Economy.Civilians}  工匠 {state.Economy.Craftsmen}  弓手 {state.Economy.Archers}  农夫 {state.Economy.Farmers}  骑士 {state.Economy.Knights}", labelStyle);
            GUI.Label(ScaledRect(22, 93, 398, 26, scale), $"长矛 {state.Economy.Spearmen}  狂战 {state.Economy.Berserkers}  坐骑 {state.Steed.Current:0}/{state.Steed.Maximum:0} {(state.Steed.IsPanting ? "喘息" : state.Steed.IsRecovering ? "恢复中" : "")}", labelStyle);
            GUI.Label(ScaledRect(22, 118, 398, 26, scale), $"主城 {state.Calendar.CastleLevel}级 | 科技 {state.Calendar.TechAgeLabel}", labelStyle);
            if (state.Calendar.Tonight != BloodMoonType.None)
            {
                GUI.color = new Color(1f, 0.45f, 0.45f, 1f);
                GUI.Label(ScaledRect(22, 143, 398, 26, scale), $"警告：今晚{FormatBloodMoon(state.Calendar.Tonight)}来袭", labelStyle);
                GUI.color = Color.white;
            }

            var slotX = state.IsSplitscreen ? 12f : 22f;
            var slotY = state.IsSplitscreen ? Math.Max(188f, virtualBottom - 32f) : virtualBottom - 42f;
            foreach (var slot in state.Abilities)
            {
                DrawAbility(slot, slotX, slotY, 128f, scale, 0f, labelStyle);
                slotX += 136f;
            }

            if (state.IsSplitscreen && state.PlayerTwo.IsAvailable)
            {
                var p2OriginPx = Mathf.Ceil(Screen.height * 0.5f + 10f);
                if (p2OriginPx + 92f * scale <= Screen.height)
                {
                    DrawPlayerTwo(state.PlayerTwo, state.ShowPoi, p2OriginPx, scale, labelStyle);
                    if (!_loggedFirstSplitscreenP2Draw)
                    {
                        _loggedFirstSplitscreenP2Draw = true;
                        onDiagnostic?.Invoke($"HUD splitscreen P2 first draw: screen={Screen.width}x{Screen.height} originY={p2OriginPx} scale={scale}");
                    }
                }
            }

            if (state.ShowPoi)
            {
                var leftRow = 0;
                var rightRow = 0;
                var count = Math.Min(6, state.PointsOfInterest.Count);
                for (var i = 0; i < count; i++)
                {
                    var marker = state.PointsOfInterest[i];
                    var isLeft = marker.DeltaX < 0;
                    var x = isLeft ? (state.IsSplitscreen ? 442f : 12f) : Screen.width / scale - 190f;
                    var y = state.IsSplitscreen ? 10f + (isLeft ? leftRow++ : rightRow++) * 24f : (isLeft ? 196 : 8) + i * 25;
                    GUI.Label(ScaledRect(x, y, 180, 26, scale), $"{(isLeft ? "◄" : "►")} {marker.Label} {marker.Distance:0}米", labelStyle);
                }
            }
        }
        finally
        {
            labelStyle.fontSize = prevFontSize;
            GUI.matrix = prevMatrix;
            GUI.depth = prevDepth;
            GUI.contentColor = prevContent;
            GUI.color = prevColor;
            GUI.backgroundColor = prevBackground;
        }

        if (state.IsSplitscreen && !_loggedFirstSplitscreenDraw)
        {
            _loggedFirstSplitscreenDraw = true;
            onDiagnostic?.Invoke($"HUD splitscreen first draw: screen={Screen.width}x{Screen.height} viewportHeight={viewportHeight} scale={scale} abilities={state.Abilities.Count} poi={state.PointsOfInterest.Count}");
        }
        if (!_loggedFirstDraw)
        {
            _loggedFirstDraw = true;
            var font = _labelStyle?.font;
            var cjkSupported = font?.HasCharacter('天') ?? false;
            onDiagnostic?.Invoke($"HUD first draw: screen={Screen.width}x{Screen.height} scale={scale} font={font?.name ?? "default"} cjkSupported={cjkSupported} abilities={state.Abilities.Count} poi={state.PointsOfInterest.Count}");
        }
    }

    private static void DrawPlayerTwo(PlayerTwoHudViewData p2, bool showPoi, float origin, float scale, GUIStyle style)
    {
        GUI.backgroundColor = new Color(0.05f, 0.06f, 0.07f, 0.92f);
        GUI.Box(ScaledRectOffset(12, 0, 320, 58, scale, origin), string.Empty);
        GUI.backgroundColor = Color.white;
        GUI.Label(ScaledRectOffset(22, 6, 300, 26, scale, origin), $"P2 | 金币 {p2.Coins}  宝石 {p2.Gems}", style);
        var steed = p2.Steed;
        var stamina = p2.HasSteed
            ? $"坐骑 {steed.Current:0}/{steed.Maximum:0} {(steed.IsPanting ? "喘息" : steed.IsRecovering ? "恢复中" : "")}"
            : "坐骑 无";
        GUI.Label(ScaledRectOffset(22, 31, 300, 26, scale, origin), stamina, style);
        DrawAbility(p2.RulerAbility, 12, 64, 156, scale, origin, style);
        if (p2.SteedAbility.IsEquipped) DrawAbility(p2.SteedAbility, 176, 64, 156, scale, origin, style);

        if (!showPoi || p2.PointsOfInterest is not { Count: > 0 } markers) return;
        var leftRow = 0;
        var rightRow = 0;
        for (var i = 0; i < Math.Min(6, markers.Count); i++)
        {
            var marker = markers[i];
            var isLeft = marker.DeltaX < 0f;
            var row = isLeft ? leftRow++ : rightRow++;
            var y = row * 24f;
            if (origin + (y + 26f) * scale > Screen.height) continue;
            var x = isLeft ? 342f : Screen.width / scale - 190f;
            GUI.Label(ScaledRectOffset(x, y, 180f, 26f, scale, origin),
                $"{(isLeft ? "◄" : "►")} {marker.Label} {marker.Distance:0}米", style);
        }
    }

    private static void DrawAbility(AbilitySlotSnapshot slot, float x, float y, float width, float scale, float origin,
        GUIStyle style)
    {
        GUI.backgroundColor = new Color(0.10f, 0.12f, 0.14f, 0.92f);
        GUI.Box(ScaledRectOffset(x, y, width, 24, scale, origin), string.Empty);
        var fillWidth = width * Math.Clamp(slot.NormalizedProgress, 0f, 1f);
        if (slot.IsEquipped && fillWidth > 0f)
        {
            GUI.backgroundColor = new Color(0.24f, 0.72f, 0.52f, 1f);
            GUI.Box(ScaledRectOffset(x, y, fillWidth, 24, scale, origin), string.Empty);
        }
        GUI.backgroundColor = Color.white;
        GUI.color = Color.white;
        GUI.Label(ScaledRectOffset(x + 4, y - 1, width - 8, 26, scale, origin), FormatAbilityLabel(slot), style);
    }

    private static Rect ScaledRectOffset(float x, float y, float width, float height, float scale, float origin) =>
        new(x * scale, origin + y * scale, width * scale, height * scale);

    private static Rect ScaledRect(float x, float y, float width, float height, float scale) => new(x * scale, y * scale, width * scale, height * scale);

    private static string FormatSeason(SeasonType season) => season switch
    {
        SeasonType.Spring => "春",
        SeasonType.Summer => "夏",
        SeasonType.Autumn => "秋",
        SeasonType.Winter => "冬",
        _ => "无"
    };

    private static string FormatBloodMoon(BloodMoonType bloodMoon) => bloodMoon switch
    {
        BloodMoonType.Periodic => "周期血月",
        BloodMoonType.Retaliation => "反扑血月",
        _ => "血月"
    };

    private static string FormatAbilityLabel(AbilitySlotSnapshot slot)
    {
        var fallbackName = slot.Slot switch
        {
            AbilitySlotType.CharacterQ => "人物",
            AbilitySlotType.SteedW => "坐骑",
            _ => "神器"
        };
        var slotName = string.IsNullOrWhiteSpace(slot.AbilityName) ? fallbackName : slot.AbilityName;
        var status = !slot.IsEquipped ? "无" : slot.IsActive ? "激活" : slot.CooldownRemaining <= 0.05f ? "就绪" : $"{slot.CooldownRemaining:0.0}秒";
        return $"{slot.KeyLabel} {slotName} {status}";
    }

    /// <summary>在 IMGUI 标签样式可用时惰性缓存样式。</summary>
    private static bool TryEnsureStyles()
    {
        var skin = GUI.skin;
        if (skin == null) return false;
        var label = skin.label;
        if (label == null) return false;
        if (_labelStyle is not null) return true;

        _labelStyle = new GUIStyle(label) { fontSize = 14, wordWrap = false };
        _labelStyle.normal.textColor = Color.white;
        try
        {
            var font = _labelStyle.font;
            if (font == null || !font.HasCharacter('天'))
            {
                var fonts = Resources.FindObjectsOfTypeAll<Font>();
                for (var i = 0; i < fonts.Length; i++)
                {
                    var candidate = fonts[i];
                    if (candidate == null || !candidate.HasCharacter('天')) continue;
                    _labelStyle.font = candidate;
                    break;
                }
            }
        }
        catch { }
        return true;
    }
}
