using KingdomThreeIslands.Models;
using UnityEngine;

namespace KingdomThreeIslands.Views;

/// <summary>使用纯 IMGUI 绘制状态快照，不访问游戏业务对象。</summary>
public sealed class HudOverlayView
{
    private static Texture2D? _whiteTexture;
    private static GUIStyle? _labelStyle;

    /// <summary>根据 HUD 状态绘制日历、经济、技能与点位信息。</summary>
    public void Draw(HudViewState state, float scale)
    {
        if (!state.IsInGameplay) return;
        EnsureStyles();
        scale = Math.Clamp(scale, 0.5f, 2f);
        GUI.color = new Color(0.05f, 0.06f, 0.07f, 0.82f);
        GUI.DrawTexture(ScaledRect(12, 12, 420, 152, scale), _whiteTexture!);
        GUI.color = Color.white;
        GUI.Label(ScaledRect(22, 18, 398, 22, scale), $"Day {state.Calendar.TotalDay} | Island {state.Calendar.IslandIndex + 1} | {state.Calendar.Season} | Blood Moon {state.Calendar.DaysUntilBloodMoon}d", _labelStyle);
        GUI.Label(ScaledRect(22, 42, 398, 22, scale), $"Coins {state.Economy.Coins}  Gems {state.Economy.Gems}  Bank {state.Economy.Bank} (+{state.Economy.EstimatedInterest})", _labelStyle);
        GUI.Label(ScaledRect(22, 66, 398, 22, scale), $"People {state.Economy.Civilians}  Crafts {state.Economy.Craftsmen}  Archers {state.Economy.Archers}  Farmers {state.Economy.Farmers}  Knights {state.Economy.Knights}", _labelStyle);
        GUI.Label(ScaledRect(22, 90, 398, 22, scale), $"Spears {state.Economy.Spearmen}  Berserkers {state.Economy.Berserkers}  Steed {state.Steed.Current:0}/{state.Steed.Maximum:0} {(state.Steed.IsPanting ? "Tired" : state.Steed.IsRecovering ? "Recovering" : "")}", _labelStyle);
        if (state.Calendar.Tonight != BloodMoonType.None) GUI.Label(ScaledRect(22, 114, 398, 22, scale), $"WARNING: {state.Calendar.Tonight.ToString().ToUpperInvariant()} BLOOD MOON TONIGHT", _labelStyle);
        var slotX = 22f;
        foreach (var slot in state.Abilities)
        {
            GUI.color = new Color(0.1f, 0.12f, 0.14f, 0.9f);
            GUI.DrawTexture(ScaledRect(slotX, Screen.height / scale - 42, 86, 24, scale), _whiteTexture!);
            GUI.color = new Color(0.24f, 0.72f, 0.52f, 1f);
            GUI.DrawTexture(ScaledRect(slotX, Screen.height / scale - 42, 86 * (1f - Math.Clamp(slot.NormalizedProgress, 0f, 1f)), 24, scale), _whiteTexture!);
            GUI.color = Color.white;
            GUI.Label(ScaledRect(slotX + 5, Screen.height / scale - 42, 80, 24, scale), $"{slot.KeyLabel} {slot.CooldownRemaining:0.0}s", _labelStyle);
            slotX += 94;
        }
        if (state.ShowPoi)
            foreach (var marker in state.PointsOfInterest.Take(6).Select((poi, index) => (poi, index)))
            {
                var x = marker.poi.DeltaX < 0 ? 12 : Screen.width / scale - 175;
                GUI.Label(ScaledRect(x, 8 + marker.index * 22, 165, 20, scale), $"{(marker.poi.DeltaX < 0 ? "◄" : "►")} {marker.poi.Label} {marker.poi.Distance:0}m", _labelStyle);
            }
    }

    private static Rect ScaledRect(float x, float y, float width, float height, float scale) => new(x * scale, y * scale, width * scale, height * scale);

    /// <summary>惰性缓存 IMGUI 样式及不可销毁纯色纹理。</summary>
    private static void EnsureStyles()
    {
        if (_whiteTexture == null)
        {
            _whiteTexture = new Texture2D(1, 1);
            _whiteTexture.SetPixel(0, 0, Color.white);
            _whiteTexture.Apply();
            _whiteTexture.hideFlags = HideFlags.HideAndDontSave;
        }
        _labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 14, richText = false };
    }
}
