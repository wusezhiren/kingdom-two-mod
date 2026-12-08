using KingdomThreeIslands.Config;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using KingdomThreeIslands.Patches;
using KingdomThreeIslands.Views;
using UnityEngine;

namespace KingdomThreeIslands.Presenters;

/// <summary>处理快捷键并协调遥测模型与 HUD 视图。</summary>
public sealed class HudPresenter
{
    private readonly ModConfig _config;
    private readonly HudTelemetryModel _telemetry;
    private readonly AbilitySlotManager _abilities;
    private readonly HudOverlayView _view = new();
    private bool _hudVisible = true;
    private bool _poiVisible = true;
    private HudViewState _state = new();

    /// <summary>创建 HUD 协调器。</summary>
    public HudPresenter(ModConfig config, HudTelemetryModel telemetry, AbilitySlotManager abilities) { _config = config; _telemetry = telemetry; _abilities = abilities; }
    /// <summary>轮询键盘并更新 HUD 状态。</summary>
    public void Update()
    {
        try
        {
            if (Input.GetKeyDown(_config.ToggleHudKey.Value)) _hudVisible = !_hudVisible;
            if (Input.GetKeyDown(_config.TogglePoiKey.Value)) _poiVisible = !_poiVisible;
            var canUseAbilityInput = _state.IsInGameplay && Time.timeScale > 0.001f && _telemetry.CanPlayerUseAbilities();
            var triggeredRuler = _abilities.TryTrigger(AbilitySlotType.CharacterQ, Time.time,
                canUseAbilityInput && Input.GetKeyDown(_config.SlotQKey.Value));
            if (triggeredRuler) _telemetry.InvalidateAbilitiesCache();
            if (_abilities.TryTrigger(AbilitySlotType.SteedW, Time.time, canUseAbilityInput && Input.GetKeyDown(_config.SlotWKey.Value)))
                _telemetry.InvalidateAbilitiesCache();

            // 经典君主与合成神器共用当前骑手的动画器，同帧输入时优先处理 Q。
            if (canUseAbilityInput && Input.GetKeyDown(_config.SlotEKey.Value) &&
                (!triggeredRuler || !CampaignPatches.IsClassicBiomeActive()) &&
                _abilities.TryTrigger(AbilitySlotType.ArtifactE, Time.time, true))
                _telemetry.InvalidateAbilitiesCache();
            var hudVisible = _hudVisible && _config.EnableHud.Value;
            _state = _telemetry.Capture(_poiVisible, hudVisible);
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("HudPresenter.Update", $"Could not refresh the HUD this frame ({exception.GetType().Name}).");
        }
    }
    /// <summary>将纯状态快照交给视图绘制。</summary>
    public void OnGUI() { if (_hudVisible && _config.EnableHud.Value) _view.Draw(_state, _config.HudScale.Value, LogDiagnostic); }

    private static void LogDiagnostic(string message) => RuntimeServices.Log?.LogInfo(message);
}
