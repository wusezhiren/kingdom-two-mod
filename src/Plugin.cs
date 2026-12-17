using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Patches;
using KingdomThreeIslands.Presenters;

namespace KingdomThreeIslands;

/// <summary>插件入口，仅启用阶段 0 只读探针与内存入口预览。</summary>
[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
public sealed class Plugin : BasePlugin
{
    private Harmony? _harmony;
    private Phase0ProbeDriver? _driver;
    private FiveIslandFirstSlotEntry? _entry;

    public override void Load()
    {
        if (_harmony is not null || _entry is not null) return;
        try
        {
            if (!Config.Bind("General", "EnableMod", true, "Enable phase 0 read-only campaign diagnostics.").Value)
            {
                CampaignProbePatches.TryLog(Log, LogLevel.Info, "Phase 0 campaign diagnostics disabled by configuration.");
                return;
            }

            _harmony = new Harmony(PluginInfo.PLUGIN_GUID + ".phase0.campaign-probe");
            var observeSaves = Config.Bind("Diagnostics", "EnableSaveObservation", false,
                "Observe save events without initiating saves. Disabled by default.").Value;
#if PROFILE_DRILL
            ProfileDrill.Install(Log);
            observeSaves = true;
#endif
            CampaignProbePatches.Install(_harmony, Log, observeSaves);
            _driver = AddComponent<Phase0ProbeDriver>();
            if (_driver == null) throw new InvalidOperationException("Phase 0 observer component unavailable.");
            _driver.StartObserving(Log);
            CampaignProbePatches.TryLog(Log, LogLevel.Info, "Phase 0 observer attached; waiting for first Unity tick.");
            var showLauncher = Config.Bind("General", "ShowFiveIslandLauncher", true,
                "Add the five-island preview to the native campaign carousel.").Value;
            var hotkeys = Config.Bind("General", "EnableFiveIslandLauncherHotkeys", false,
                "Legacy setting. The carousel always uses the game's own navigation controls.").Value;
            var allowPreview = Config.Bind("Diagnostics", "EnableEntryPreview", false,
                "Enable the F8/F9 in-memory preview for testing only. Does not start a campaign.").Value;
            if (showLauncher || allowPreview)
            {
                try
                {
                    Models.FiveIslandLayout.Configure(Path.Combine(Paths.ConfigPath, "KingdomThreeIslands", "five-islands"));
                }
                catch (Exception ex)
                {
                    CampaignProbePatches.TryLog(Log, LogLevel.Warning, $"Five-island content rejected: {ex.Message}");
                    return;
                }
                _entry = AddComponent<FiveIslandFirstSlotEntry>();
                if (_entry == null) throw new InvalidOperationException("Five-island preview component unavailable.");
                _entry.StartEntry(Log, showLauncher, allowPreview, hotkeys);
                CampaignProbePatches.TryLog(Log, LogLevel.Info,
                    $"Five-island launcher enabled={showLauncher}; diagnostic preview enabled={allowPreview}; campaign creation disabled.");
            }
        }
        catch (Exception ex)
        {
            var message = _harmony is null
                ? "Phase 0 diagnostics startup failed before patching"
                : Unload()
                    ? "Phase 0 diagnostics installation failed; rollback verified"
                    : "Phase 0 diagnostics installation failed; rollback failed";
            CampaignProbePatches.TryLog(Log, LogLevel.Warning, message, ex);
            return;
        }

        CampaignProbePatches.TryLog(Log, LogLevel.Info, _entry is null
            ? "Phase 0 diagnostics loaded; entry preview disabled."
            : "Phase 0 diagnostics and entry component loaded; not a playable campaign.");
    }

    private bool Attempt(string stage, Action action)
    {
        try { action(); return true; }
        catch (Exception ex)
        {
            CampaignProbePatches.TryLog(Log, LogLevel.Warning, $"Phase 0 cleanup failed: {stage}", ex);
            return false;
        }
    }

    public override bool Unload()
    {
        // &= 不短路；Destroy 延迟至帧末，Stop 失败也要先尝试禁用。
        var componentsStopped = true;
        if (_entry is { } entry)
        {
            var stopped = Attempt("preview stop", () => entry.StopEntry());
            componentsStopped &= Attempt("preview disable", () => { if (entry != null) entry.enabled = false; });
            // Keep the component and its Harmony owner reachable for the next Unload.
            var destroyed = stopped && Attempt("preview destroy", () => { if (entry != null) UnityEngine.Object.Destroy(entry); });
            if (destroyed) _entry = null;
            componentsStopped &= destroyed;
        }

        if (_driver is { } driver)
        {
            componentsStopped &= Attempt("observer stop", () => driver.StopObserving());
            componentsStopped &= Attempt("observer disable", () => { if (driver != null) driver.enabled = false; });
            var destroyed = Attempt("observer destroy", () => { if (driver != null) UnityEngine.Object.Destroy(driver); });
            if (destroyed) _driver = null;
            componentsStopped &= destroyed;
        }

        if (_harmony is null) return componentsStopped;
        try
        {
            CampaignProbePatches.Uninstall(_harmony);
            _harmony = null;
            return componentsStopped;
        }
        catch (Exception ex)
        {
            CampaignProbePatches.TryLog(Log, LogLevel.Warning, "Phase 0 diagnostics unpatch or owner verification failed", ex);
            return false;
        }
    }
}
