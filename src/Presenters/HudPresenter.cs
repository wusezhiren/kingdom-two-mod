using KingdomThreeIslands.Config;
using KingdomThreeIslands.Models;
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
        if (Input.GetKeyDown(_config.ToggleHudKey.Value)) _hudVisible = !_hudVisible;
        if (Input.GetKeyDown(_config.TogglePoiKey.Value)) _poiVisible = !_poiVisible;
        _abilities.TryTrigger(AbilitySlotType.CharacterQ, Time.unscaledTime, _config.EnableExperimentalSlotTrigger.Value && Input.GetKeyDown(_config.SlotQKey.Value));
        _abilities.TryTrigger(AbilitySlotType.SteedW, Time.unscaledTime, _config.EnableExperimentalSlotTrigger.Value && Input.GetKeyDown(_config.SlotWKey.Value));
        _abilities.TryTrigger(AbilitySlotType.ArtifactE, Time.unscaledTime, _config.EnableExperimentalSlotTrigger.Value && Input.GetKeyDown(_config.SlotEKey.Value));
        _state = _telemetry.Capture(_poiVisible);
    }
    /// <summary>将纯状态快照交给视图绘制。</summary>
    public void OnGUI() { if (_hudVisible && _config.EnableHud.Value) _view.Draw(_state, _config.HudScale.Value); }
}
