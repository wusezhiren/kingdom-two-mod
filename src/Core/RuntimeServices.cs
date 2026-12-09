using BepInEx.Logging;
using KingdomThreeIslands.Config;
using KingdomThreeIslands.Models;

namespace KingdomThreeIslands.Core;

/// <summary>向静态 Harmony 补丁提供运行时业务模型。</summary>
public static class RuntimeServices
{
    public static ManualLogSource? Log { get; private set; }
    public static ModConfig? Config { get; private set; }
    public static CampaignIslandModel? Campaign { get; private set; }
    public static BloodMoonModel? BloodMoon { get; private set; }
    public static EnemyWavePoolModel? EnemyWavePool { get; private set; }
    public static BerserkerModel? Berserkers { get; private set; }
    public static EnemyScalingModel? EnemyScaling { get; private set; }
    public static AbilitySlotManager? Abilities { get; private set; }
    public static InteropAccessor? Interop { get; private set; }
    public static ModProgressStore? Progress { get; private set; }
    public static ModLocalizer? Localizer { get; private set; }
    public static bool IsInGameplay { get; set; }
    internal static bool IsIsland1SandboxEnabled => Config?.EnableIsland1Sandbox.Value == true;
    internal static bool IsInfiniteResourcesEnabled { get; set; }
    public static int GameplaySceneHandle { get; private set; } = -1;

    public static void MarkGameplayScene(int sceneHandle)
    {
        IsInGameplay = true;
        GameplaySceneHandle = sceneHandle;
    }

    public static void ResetGameplayState()
    {
        IsInGameplay = false;
        IsInfiniteResourcesEnabled = false;
        GameplaySceneHandle = -1;
        EnemyWavePool?.ResetForIslandChange();
        Berserkers?.ClearSceneRuntimeState();
    }

    /// <summary>设置补丁所需的共享服务引用。</summary>
    public static void Initialize(ManualLogSource log, ModConfig config, CampaignIslandModel campaign,
        BloodMoonModel bloodMoon, EnemyWavePoolModel enemyWavePool, BerserkerModel berserkers, EnemyScalingModel enemyScaling,
        AbilitySlotManager abilities, InteropAccessor interop, ModProgressStore progress, ModLocalizer localizer)
    {
        Log = log;
        Config = config;
        Campaign = campaign;
        BloodMoon = bloodMoon;
        EnemyWavePool = enemyWavePool;
        Berserkers = berserkers;
        EnemyScaling = enemyScaling;
        Abilities = abilities;
        Interop = interop;
        Progress = progress;
        Localizer = localizer;
    }

    public static void Clear()
    {
        Log = null;
        Config = null;
        Campaign = null;
        BloodMoon = null;
        EnemyWavePool = null;
        Berserkers = null;
        EnemyScaling = null;
        Abilities = null;
        Interop = null;
        Progress = null;
        Localizer = null;
        ResetGameplayState();
    }
}
