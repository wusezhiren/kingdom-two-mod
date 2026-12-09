using BepInEx.Configuration;
using UnityEngine;

namespace KingdomThreeIslands.Config;

/// <summary>集中声明可由玩家调整的模组配置。</summary>
public sealed class ModConfig
{
    public ConfigEntry<bool> EnableMod { get; }
    public ConfigEntry<int> PreferredBiomeIndexOverride { get; }
    public ConfigEntry<bool> EnableIsland1Sandbox { get; }
    public ConfigEntry<bool> SandboxStartWithGriffin { get; }
    public ConfigEntry<bool> SandboxRemoveAllForest { get; }
    public ConfigEntry<bool> SandboxPaySelfTest { get; }
    public ConfigEntry<bool> SkipStartupSplash { get; }
    public ConfigEntry<bool> EnableHud { get; }
    public ConfigEntry<KeyCode> ToggleHudKey { get; }
    public ConfigEntry<KeyCode> TogglePoiKey { get; }
    public ConfigEntry<KeyCode> InfiniteResourcesKey { get; }
    public ConfigEntry<float> TelemetryRefreshInterval { get; }
    public ConfigEntry<float> HudScale { get; }
    public ConfigEntry<int> Island1BloodMoonMinDays { get; }
    public ConfigEntry<int> Island1BloodMoonMaxDays { get; }
    public ConfigEntry<int> Island2BloodMoonMinDays { get; }
    public ConfigEntry<int> Island2BloodMoonMaxDays { get; }
    public ConfigEntry<int> Island3BloodMoonMinDays { get; }
    public ConfigEntry<int> Island3BloodMoonMaxDays { get; }
    public ConfigEntry<bool> AlwaysRetaliateOnPortalDestroyed { get; }
    public ConfigEntry<float> Island3EnemyHpMultiplier { get; }
    public ConfigEntry<KeyCode> SlotQKey { get; }
    public ConfigEntry<KeyCode> SlotWKey { get; }
    public ConfigEntry<KeyCode> SlotEKey { get; }
    public ConfigEntry<bool> EnableExperimentalSlotTrigger { get; }
    public ConfigEntry<string> Language { get; }

    /// <summary>从 BepInEx 配置文件绑定全部设置项。</summary>
    public ModConfig(ConfigFile file)
    {
        EnableMod = file.Bind("General", "EnableMod", true, "Enable the mod runtime.");
        PreferredBiomeIndexOverride = file.Bind("General", "PreferredBiomeIndexOverride", -1, "Biome index override, or -1 for the campaign default.");
        EnableIsland1Sandbox = file.Bind("Sandbox", "EnableIsland1Sandbox", true, "Expand classic island one and place the full sandbox roster there.");
        SandboxStartWithGriffin = file.Bind("Sandbox", "SandboxStartWithGriffin", true, "Start classic island one mounted on the griffin.");
        SandboxRemoveAllForest = file.Bind("Sandbox", "SandboxRemoveAllForest", true, "Remove every tree on classic island one for quick expansion.");
        SandboxPaySelfTest = file.Bind("Sandbox", "SandboxPaySelfTest", false,
            "Run one-shot real payment tests for each sandbox building type after entering island one. F9 also starts a run.");
        SkipStartupSplash = file.Bind("Startup", "SkipStartupSplash", true, "Skip the animated splash screens shown before the main menu.");
        EnableHud = file.Bind("HUD", "EnableHud", true, "Show the telemetry HUD.");
        ToggleHudKey = file.Bind("HUD", "ToggleHudKey", KeyCode.F6, "Toggle the HUD.");
        TogglePoiKey = file.Bind("HUD", "TogglePoiKey", KeyCode.F7, "Toggle point-of-interest markers.");
        InfiniteResourcesKey = file.Bind("Debug", "InfiniteResourcesKey", KeyCode.F10, "Toggle infinite coins, infinite gems, and full mount stamina in the classic campaign.");
        TelemetryRefreshInterval = file.Bind("HUD", "TelemetryRefreshInterval", 0.5f, "Low-frequency telemetry refresh interval.");
        HudScale = file.Bind("HUD", "HudScale", 1.0f, "HUD scale multiplier.");
        Island1BloodMoonMinDays = file.Bind("BloodMoon", "Island1MinDays", 8, "Minimum periodic blood moon interval on island one.");
        Island1BloodMoonMaxDays = file.Bind("BloodMoon", "Island1MaxDays", 9, "Maximum periodic blood moon interval on island one.");
        Island2BloodMoonMinDays = file.Bind("BloodMoon", "Island2MinDays", 6, "Minimum periodic blood moon interval on island two.");
        Island2BloodMoonMaxDays = file.Bind("BloodMoon", "Island2MaxDays", 7, "Maximum periodic blood moon interval on island two.");
        Island3BloodMoonMinDays = file.Bind("BloodMoon", "Island3MinDays", 4, "Minimum periodic blood moon interval on island three.");
        Island3BloodMoonMaxDays = file.Bind("BloodMoon", "Island3MaxDays", 5, "Maximum periodic blood moon interval on island three.");
        AlwaysRetaliateOnPortalDestroyed = file.Bind("BloodMoon", "AlwaysRetaliateOnPortalDestroyed", true, "Schedule retaliation after a portal is destroyed.");
        Island3EnemyHpMultiplier = file.Bind("Balance", "Island3EnemyHpMultiplier", 1.0f, "Enemy health multiplier on island three.");
        SlotQKey = file.Bind("Abilities", "SlotQKey", KeyCode.Q, "Character ability slot key.");
        SlotWKey = file.Bind("Abilities", "SlotWKey", KeyCode.W, "Steed ability slot key.");
        SlotEKey = file.Bind("Abilities", "SlotEKey", KeyCode.E, "Artifact ability slot key.");
        EnableExperimentalSlotTrigger = file.Bind("Abilities", "EnableExperimentalSlotTrigger", true,
            "Legacy setting retained for existing configurations. W and E are enabled during gameplay when ability input is available.");
        Language = file.Bind("Localization", "Language", "Auto", "HUD language: Auto, SimplifiedChinese, or English.");
    }
}
