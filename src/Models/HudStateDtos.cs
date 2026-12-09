namespace KingdomThreeIslands.Models;

/// <summary>定义能力槽类型。</summary>
public enum AbilitySlotType { CharacterQ = 0, SteedW = 1, ArtifactE = 2 }
/// <summary>定义季节类型。</summary>
public enum SeasonType { Spring, Summer, Autumn, Winter }
/// <summary>定义当晚血月类型。</summary>
public enum BloodMoonType { None, Periodic, Retaliation }

/// <summary>技能槽的纯数据快照。</summary>
public readonly struct AbilitySlotSnapshot
{
    public AbilitySlotType Slot { get; init; }
    public string KeyLabel { get; init; }
    public string AbilityName { get; init; }
    public bool IsEquipped { get; init; }
    public bool IsActive { get; init; }
    public float CooldownTotal { get; init; }
    public float CooldownRemaining { get; init; }
    public float NormalizedProgress { get; init; }
}

/// <summary>坐骑耐力显示数据。</summary>
public readonly struct SteedStaminaViewData { public float Current { get; init; } public float Maximum { get; init; } public bool IsRecovering { get; init; } public bool IsPanting { get; init; } }
/// <summary>日历、血月及主城进度显示数据。</summary>
public readonly struct CalendarBloodMoonViewData
{
    public CalendarBloodMoonViewData() { }

    public int TotalDay { get; init; }
    public int IslandIndex { get; init; }
    public SeasonType Season { get; init; }
    public int DaysUntilWinter { get; init; }
    public int DaysUntilBloodMoon { get; init; }
    public BloodMoonType Tonight { get; init; }
    public int CastleLevel { get; init; }
    public string TechAgeLabel { get; init; } = "无";
    public bool IsWorkshopUnlocked { get; init; }
}
/// <summary>经济与人口显示数据。</summary>
public readonly struct EconomyPopulationViewData { public int Coins { get; init; } public int Gems { get; init; } public int Bank { get; init; } public int EstimatedInterest { get; init; } public int Civilians { get; init; } public int Craftsmen { get; init; } public int Workers { get; init; } public int Archers { get; init; } public int Farmers { get; init; } public int Spearmen { get; init; } public int Berserkers { get; init; } public int Knights { get; init; } }
/// <summary>点位相对玩家的方位数据。</summary>
public readonly struct PoiMarkerViewData { public string Label { get; init; } public float DeltaX { get; init; } public float Distance { get; init; } }
/// <summary>分屏第二位玩家的独立统计。</summary>
public readonly struct PlayerTwoHudViewData
{
    public PlayerTwoHudViewData() { }

    public bool IsAvailable { get; init; }
    public int Coins { get; init; }
    public int Gems { get; init; }
    public bool HasSteed { get; init; }
    public SteedStaminaViewData Steed { get; init; }
    public AbilitySlotSnapshot RulerAbility { get; init; }
    public AbilitySlotSnapshot SteedAbility { get; init; }
    public IReadOnlyList<PoiMarkerViewData> PointsOfInterest { get; init; } = Array.Empty<PoiMarkerViewData>();
}

/// <summary>视图使用的完整 HUD 快照。</summary>
public sealed class HudViewState
{
    public bool IsInGameplay { get; init; }
    public bool IsSplitscreen { get; init; }
    public PlayerTwoHudViewData PlayerTwo { get; init; }
    public bool InfiniteResourcesEnabled { get; init; }
    public bool ShowPoi { get; init; }
    public SteedStaminaViewData Steed { get; init; }
    public CalendarBloodMoonViewData Calendar { get; init; }
    public EconomyPopulationViewData Economy { get; init; }
    public IReadOnlyList<AbilitySlotSnapshot> Abilities { get; init; } = Array.Empty<AbilitySlotSnapshot>();
    public IReadOnlyList<PoiMarkerViewData> PointsOfInterest { get; init; } = Array.Empty<PoiMarkerViewData>();
}
