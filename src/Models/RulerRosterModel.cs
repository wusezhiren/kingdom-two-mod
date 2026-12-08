namespace KingdomThreeIslands.Models;

/// <summary>定义战役中的三位可切换君主。</summary>
public enum CampaignRulerKind { Miriam = 0, Gebel = 1, Zangetsu = 2 }

/// <summary>描述君主类型及技能显示信息。</summary>
public sealed record RulerDescriptor(CampaignRulerKind Kind, MonarchType MonarchType, string ShortLabel);

/// <summary>记录经典战役到岛进度及当前君主。</summary>
public sealed class RulerRosterModel
{
    private static readonly RulerDescriptor[] Roster =
    {
        new(CampaignRulerKind.Miriam, MonarchType.Miriam, "冰霜"),
        new(CampaignRulerKind.Gebel, MonarchType.Gebel, "蝠群"),
        new(CampaignRulerKind.Zangetsu, MonarchType.Zangetsu, "战吼")
    };

    public int FurthestReachedIslandIndex { get; private set; }
    public CampaignRulerKind ActiveRuler { get; private set; } = CampaignRulerKind.Miriam;

    /// <summary>同步最高到达岛屿，并在新战役时重置选择。</summary>
    public void SyncProgress(int furthestIslandIndex, bool resetSelection)
    {
        if (resetSelection)
        {
            FurthestReachedIslandIndex = 0;
            ActiveRuler = CampaignRulerKind.Miriam;
        }
        FurthestReachedIslandIndex = Math.Clamp(Math.Max(FurthestReachedIslandIndex, furthestIslandIndex), 0, Roster.Length - 1);
    }

    public RulerDescriptor GetDescriptor(CampaignRulerKind kind) => Roster[(int)kind];

    public bool TrySyncFromMonarchType(MonarchType type)
    {
        var descriptor = Roster.FirstOrDefault(candidate => candidate.MonarchType == type);
        if (descriptor is null) return false;
        ActiveRuler = descriptor.Kind;
        return true;
    }

    internal static bool Contains(MonarchType type) => type is MonarchType.Miriam or MonarchType.Gebel or MonarchType.Zangetsu;

    public static string ResolveAbilityDisplayName(string nativeTypeName) => nativeTypeName switch
    {
        "MiriamRulerAbility" => "冰霜",
        "GebelRulerAbility" => "蝠群",
        "ZangetsuRulerAbility" => "战吼",
        "AlfredRulerAbility" => "幻象",
        _ => string.Empty
    };
}
