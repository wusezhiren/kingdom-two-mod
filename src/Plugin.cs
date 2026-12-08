using System.IO;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using KingdomThreeIslands.Config;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Models;
using KingdomThreeIslands.Presenters;
using KingdomThreeIslands.Patches;

namespace KingdomThreeIslands;

/// <summary>插件入口，负责配置、运行时对象及 Harmony 初始化。</summary>
[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
public sealed class Plugin : BasePlugin
{
    private Harmony? _harmony;

    /// <summary>加载配置、创建常驻宿主并安装补丁。</summary>
    public override void Load()
    {
        var configPath = Path.Combine(Paths.ConfigPath, PluginInfo.PLUGIN_GUID + ".cfg");
        var config = new ModConfig(new BepInEx.Configuration.ConfigFile(configPath, true));
        if (!config.EnableMod.Value) { Log.LogInfo("Mod runtime is disabled by configuration."); return; }

        var accessor = new InteropAccessor(Log);
        var campaign = new CampaignIslandModel();
        var bloodMoon = new BloodMoonModel();
        var enemyWavePool = new EnemyWavePoolModel();
        var abilities = new AbilitySlotManager();
        var telemetry = new HudTelemetryModel(config, campaign, bloodMoon, abilities, accessor);
        var presenter = new HudPresenter(config, telemetry, abilities);
        ModRuntimeHost.Initialize(presenter);
        ArtifactAnimEventBridge.Register();
        var hostObject = new GameObject(PluginInfo.PLUGIN_NAME + " Runtime");
        hostObject.hideFlags = HideFlags.HideAndDontSave;
        UnityEngine.Object.DontDestroyOnLoad(hostObject);
        hostObject.AddComponent<ModRuntimeHost>();

        RuntimeServices.Initialize(Log, config, campaign, bloodMoon, enemyWavePool, new BerserkerModel(), new EnemyScalingModel(), abilities, accessor);
        _harmony = new Harmony(PluginInfo.PLUGIN_GUID);
        _harmony.PatchAll(typeof(Plugin).Assembly);
        Log.LogInfo("KingdomThreeIslands runtime initialized.");
    }
}
