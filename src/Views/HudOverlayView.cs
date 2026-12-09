using KingdomThreeIslands.Models;
using KingdomThreeIslands.Core;
using UnityEngine;

namespace KingdomThreeIslands.Views;

/// <summary>使用纯 IMGUI 绘制状态快照，不访问游戏业务对象。</summary>
public sealed class HudOverlayView
{
    private readonly ModLocalizer _localizer;
    private static GUIStyle? _labelStyle;
    private bool _loggedStyleFailure;
    private bool _loggedFirstDraw;
    private bool _loggedFirstSplitscreenDraw;
    private bool _loggedFirstSplitscreenP2Draw;

    public HudOverlayView(ModLocalizer localizer) => _localizer = localizer;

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
            var resourcesLabel = state.InfiniteResourcesEnabled ? "  [F10 " + _localizer.Get("hud.resources") + "]" : string.Empty;
            GUI.backgroundColor = new Color(0.05f, 0.06f, 0.07f, 0.92f);
            GUI.Box(ScaledRect(12, state.IsSplitscreen ? 10 : 12, 420, state.IsSplitscreen ? 172 : 176, scale), string.Empty);
            GUI.backgroundColor = Color.white;
            GUI.Label(ScaledRect(22, 18, 398, 26, scale), _localizer.Get("hud.day_island", state.Calendar.TotalDay,
                state.Calendar.IslandIndex + 1, FormatSeason(state.Calendar.Season), state.Calendar.DaysUntilBloodMoon), labelStyle);
            GUI.Label(ScaledRect(22, 43, 398, 26, scale), _localizer.Get("hud.economy", state.Economy.Coins,
                state.Economy.Gems, state.Economy.Bank, state.Economy.EstimatedInterest, resourcesLabel), labelStyle);
            GUI.Label(ScaledRect(22, 68, 398, 26, scale), _localizer.Get("hud.population", state.Economy.Civilians,
                state.Economy.Craftsmen, state.Economy.Archers, state.Economy.Farmers, state.Economy.Knights), labelStyle);
            GUI.Label(ScaledRect(22, 93, 398, 26, scale), _localizer.Get("hud.military", state.Economy.Spearmen,
                state.Economy.Berserkers, state.Steed.Current.ToString("0"), state.Steed.Maximum.ToString("0"), SteedStatus(state.Steed)), labelStyle);
            GUI.Label(ScaledRect(22, 118, 398, 26, scale), _localizer.Get("hud.castle_tech", state.Calendar.CastleLevel,
                TranslateTechAge(state.Calendar.TechAgeLabel)), labelStyle);
            if (state.Calendar.Tonight != BloodMoonType.None)
            {
                GUI.color = new Color(1f, 0.45f, 0.45f, 1f);
                GUI.Label(ScaledRect(22, 143, 398, 26, scale), _localizer.Get("hud.warning", FormatBloodMoon(state.Calendar.Tonight)), labelStyle);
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
                    GUI.Label(ScaledRect(x, y, 180, 26, scale), _localizer.Get("hud.poi", isLeft ? "◄" : "►",
                        TranslatePoi(marker.Label), marker.Distance.ToString("0")), labelStyle);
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

    private void DrawPlayerTwo(PlayerTwoHudViewData p2, bool showPoi, float origin, float scale, GUIStyle style)
    {
        GUI.backgroundColor = new Color(0.05f, 0.06f, 0.07f, 0.92f);
        GUI.Box(ScaledRectOffset(12, 0, 320, 58, scale, origin), string.Empty);
        GUI.backgroundColor = Color.white;
        GUI.Label(ScaledRectOffset(22, 6, 300, 26, scale, origin), _localizer.Get("hud.player_two", p2.Coins, p2.Gems), style);
        var steed = p2.Steed;
        var stamina = p2.HasSteed
            ? _localizer.Get("hud.steed", steed.Current.ToString("0"), steed.Maximum.ToString("0"), SteedStatus(steed))
            : _localizer.Get("hud.steed_none");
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
                _localizer.Get("hud.poi", isLeft ? "◄" : "►", TranslatePoi(marker.Label), marker.Distance.ToString("0")), style);
        }
    }

    private void DrawAbility(AbilitySlotSnapshot slot, float x, float y, float width, float scale, float origin,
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

    private string FormatSeason(SeasonType season) => _localizer.Get(season switch
    {
        SeasonType.Spring => "season.spring",
        SeasonType.Summer => "season.summer",
        SeasonType.Autumn => "season.autumn",
        SeasonType.Winter => "season.winter",
        _ => "season.spring"
    });

    private string FormatBloodMoon(BloodMoonType bloodMoon) => _localizer.Get(bloodMoon switch
    {
        BloodMoonType.Periodic => "bloodmoon.red",
        BloodMoonType.Retaliation => "bloodmoon.green",
        _ => "bloodmoon.blue"
    });

    private string FormatAbilityLabel(AbilitySlotSnapshot slot)
    {
        var fallbackName = slot.Slot switch
        {
            AbilitySlotType.CharacterQ => _localizer.Get("ability.character"),
            AbilitySlotType.SteedW => _localizer.Get("ability.steed"),
            _ => _localizer.Get("ability.artifact")
        };
        var slotName = string.IsNullOrWhiteSpace(slot.AbilityName) ? fallbackName : TranslateAbilityName(slot.AbilityName);
        var status = !slot.IsEquipped ? _localizer.Get("ability.empty") : slot.IsActive ? _localizer.Get("ability.active") :
            slot.CooldownRemaining <= 0.05f ? _localizer.Get("ability.ready") : _localizer.Get("ability.cooldown", slot.CooldownRemaining.ToString("0.0"));
        return _localizer.Get("ability.label", slot.KeyLabel, slotName, status);
    }

    private string SteedStatus(SteedStaminaViewData steed) => steed.IsPanting ? _localizer.Get("steed.panting") :
        steed.IsRecovering ? _localizer.Get("steed.recovering") : string.Empty;

    private string TranslateTechAge(string value) => value switch
    {
        "无" => _localizer.Get("tech.none"),
        "木" => _localizer.Get("tech.wood"),
        "石" => _localizer.Get("tech.stone"),
        "铁" => _localizer.Get("tech.iron"),
        _ => value
    };

    private string TranslateAbilityName(string value) => value switch
    {
        "冰霜" => _localizer.Get("ability.frost"),
        "蝠群" => _localizer.Get("ability.bats"),
        "战吼" => _localizer.Get("ability.war_cry"),
        "幻象" => _localizer.Get("ability.illusion"),
        "扇翅" => _localizer.Get("ability.wing_blast"),
        "喷火" => _localizer.Get("ability.fire_breath"),
        "冲锋" => _localizer.Get("ability.charge"),
        "烈焰" => _localizer.Get("ability.flame"),
        "撞击" => _localizer.Get("ability.ram"),
        "疾驰" => _localizer.Get("ability.sprint"),
        "产币" => _localizer.Get("ability.coin_drop"),
        "雷锤" => _localizer.Get("ability.thors_hammer"),
        "号角" => _localizer.Get("ability.horn"),
        "海拉" => _localizer.Get("ability.hel"),
        "洛基" => _localizer.Get("ability.loki"),
        "锻锤" => _localizer.Get("ability.hephaestus_hammer"),
        "神杖" => _localizer.Get("ability.hermes_staff"),
        "神弓" => _localizer.Get("ability.artemis_bow"),
        "蛇盾" => _localizer.Get("ability.medusa_shield"),
        "日杖" => _localizer.Get("ability.staff_of_ra"),
        "亡书" => _localizer.Get("ability.book_of_dead"),
        "连枷" => _localizer.Get("ability.flail"),
        "月杖" => _localizer.Get("ability.scepter"),
        "神器" => _localizer.Get("ability.artifact"),
        _ => value
    };

    private string TranslatePoi(string value) => value switch
    {
        "雕像" => _localizer.Get("poi.statue"),
        "坐骑" => _localizer.Get("poi.steed"),
        "宝箱" => _localizer.Get("poi.chest"),
        "力量之石" => _localizer.Get("poi.power_stone"),
        "神器" => _localizer.Get("poi.artifact"),
        "君主雕像" => _localizer.Get("poi.ruler_statue"),
        "换君主神龛" => _localizer.Get("poi.ruler_shrine"),
        "贤者小屋" => _localizer.Get("poi.hermit"),
        "采石场" => _localizer.Get("poi.quarry"),
        "铁矿场" => _localizer.Get("poi.iron_mine"),
        _ => value
    };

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
