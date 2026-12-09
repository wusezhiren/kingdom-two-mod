using KingdomThreeIslands.Config;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using KingdomThreeIslands.Patches;
using KingdomThreeIslands.Views;
using UnityEngine;

namespace KingdomThreeIslands.Presenters;

/// <summary>处理快捷键并协调遥测模型与 HUD 视图。</summary>
public sealed class HudPresenter : IModPresenter
{
    private readonly ModConfig _config;
    private readonly HudTelemetryModel _telemetry;
    private readonly AbilitySlotManager _abilities;
    private readonly HudOverlayView _view;
    private bool _hudVisible = true;
    private bool _poiVisible = true;
    private bool _infiniteResourcesEnabled;
    private float _nextQBlockedLog;
    private string? _lastQBlockedSignature;
    private HudViewState _state = new();

    /// <summary>创建 HUD 协调器。</summary>
    public HudPresenter(ModConfig config, HudTelemetryModel telemetry, AbilitySlotManager abilities, ModLocalizer localizer)
    {
        _config = config;
        _telemetry = telemetry;
        _abilities = abilities;
        _view = new HudOverlayView(localizer);
    }
    /// <summary>轮询键盘并更新 HUD 状态。</summary>
    public void Update()
    {
        try
        {
            if (Input.GetKeyDown(_config.ToggleHudKey.Value))
            {
                _hudVisible = !_hudVisible;
                LogDiagnostic($"HUD toggled: visible={_hudVisible && _config.EnableHud.Value}");
            }
            if (Input.GetKeyDown(_config.TogglePoiKey.Value)) _poiVisible = !_poiVisible;
            if (Input.GetKeyDown(_config.InfiniteResourcesKey.Value))
            {
                _infiniteResourcesEnabled = !_infiniteResourcesEnabled;
                LogDiagnostic($"Infinite resources toggled: enabled={_infiniteResourcesEnabled}");
            }

            var hudVisible = _hudVisible && _config.EnableHud.Value;
            _state = _telemetry.Capture(_poiVisible, hudVisible, _infiniteResourcesEnabled);
            var abilityTime = Time.timeSinceLevelLoad;
            var canUseAbilityInput = _state.IsInGameplay && Time.timeScale > 0.001f && _telemetry.CanPlayerUseAbilities();
            var triggeredRuler = false;
            if (Input.GetKeyDown(_config.SlotQKey.Value))
            {
                triggeredRuler = _abilities.TryTrigger(AbilitySlotType.CharacterQ, abilityTime, canUseAbilityInput);
                if (triggeredRuler)
                {
                    _lastQBlockedSignature = null;
                    _telemetry.InvalidateAbilitiesCache();
                }
                else LogQBlocked(canUseAbilityInput);
            }
            if (_abilities.TryTrigger(AbilitySlotType.SteedW, abilityTime, canUseAbilityInput && Input.GetKeyDown(_config.SlotWKey.Value)))
                _telemetry.InvalidateAbilitiesCache();

            // 经典君主与合成神器共用当前骑手的动画器，同帧输入时优先处理 Q。
            if (canUseAbilityInput && Input.GetKeyDown(_config.SlotEKey.Value) &&
                (!triggeredRuler || !CampaignPatches.IsClassicBiomeActive()) &&
                _abilities.TryTrigger(AbilitySlotType.ArtifactE, abilityTime, true))
                _telemetry.InvalidateAbilitiesCache();
        }
        catch (Exception exception)
        {
            RuntimeServices.Interop?.WarnOnce("HudPresenter.Update", $"Could not refresh the HUD this frame ({exception.GetType().Name}).");
        }
    }
    /// <summary>将纯状态快照交给视图绘制。</summary>
    public void OnGUI() { if (_hudVisible && _config.EnableHud.Value) _view.Draw(_state, _config.HudScale.Value, LogDiagnostic); }

    private void LogQBlocked(bool canInput)
    {
        var now = Time.unscaledTime;
        if (now < _nextQBlockedLog) return;
        var handler = _abilities.GetHandler(AbilitySlotType.CharacterQ);
        var status = (handler as GameAbilitySlotHandler)?.ReadRulerDiagnostics(Time.timeSinceLevelLoad) ?? default;
        var state = $"inGameplay={_state.IsInGameplay} canInput={canInput} hasHandler={handler is not null} alive={status.Alive} active={status.Active} canActivate={status.CanActivate} canCancel={status.CanCancel}";
        var cooldownAnimation = status.CooldownAnimationOver?.ToString() ?? "unknown";
        var signature = $"{state} cooling={status.CooldownRemaining > 0.001f} cdAnimOver={cooldownAnimation}";
        if (signature == _lastQBlockedSignature) return;
        _lastQBlockedSignature = signature;
        _nextQBlockedLog = now + 3f;
        LogDiagnostic(FormattableString.Invariant($"Ability Q blocked: {state} cdRem={status.CooldownRemaining:0.00} cdAnimOver={cooldownAnimation}"));
    }

    private static void LogDiagnostic(string message) => RuntimeServices.Log?.LogInfo(message);
}
