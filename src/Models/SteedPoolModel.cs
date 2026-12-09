using KingdomThreeIslands.Core;

namespace KingdomThreeIslands.Models;

/// <summary>按岛屿和坐骑类型决定刷新池的替换顺序。</summary>
public sealed class SteedPoolModel
{
    public const int Island2TargetFeaturedCount = 4;

    private static readonly SteedType[] BasicHorsePriority =
    {
        SteedType.HorseStamina, SteedType.HorseBurst, SteedType.HorseFast, SteedType.P1Default, SteedType.P2Default
    };

    private static readonly SteedType[] FeaturedSteedPriority =
    {
        SteedType.Stag, SteedType.P1Griffin, SteedType.Lizard, SteedType.Unicorn, SteedType.Bear
    };

    private static readonly IReadOnlyList<SteedType> SandboxIsland1FeaturedSteeds =
        Array.AsReadOnly(new[] { SteedType.Stag, SteedType.P1Griffin, SteedType.Lizard,
            SteedType.Unicorn, SteedType.Bear, SteedType.P1Warhorse });

    public static IReadOnlyList<SteedType> GetSandboxFeaturedSteeds() => SandboxIsland1FeaturedSteeds;

    public static string ResolveAbilityDisplayName(string? nativeTypeName) => nativeTypeName switch
    {
        nameof(PushAttackSteedAbility) => "扇翅",
        nameof(SpitSteedAbility) => "喷火",
        nameof(ChargeAttackSteedAbility) => "冲锋",
        nameof(ChargeFireSteedAbility) => "烈焰",
        nameof(RunningAttackSteedAbility) => "撞击",
        nameof(SpeedBoostSteedAbility) => "疾驰",
        nameof(DropCoinsSteedAbility) => "产币",
        _ => "坐骑"
    };

    public static SteedType Canonicalize(SteedType type) => type switch
    {
        SteedType.P2Stag => SteedType.Stag,
        SteedType.P2Griffin => SteedType.P1Griffin,
        SteedType.P2Warhorse => SteedType.P1Warhorse,
        SteedType.P2Wolf => SteedType.P1Wolf,
        SteedType.P2Kelpie => SteedType.Kelpie,
        SteedType.P2Reindeer_Norselands => SteedType.Reindeer_Norselands,
        _ => type
    };

    public static bool ShouldRestrictToBasicHorses(int islandIndex) =>
        ShouldRestrictToBasicHorses(islandIndex, RuntimeServices.IsIsland1SandboxEnabled);

    public static bool ShouldRestrictToBasicHorses(int islandIndex, bool enableIsland1Sandbox) =>
        islandIndex == 0 && !enableIsland1Sandbox;

    public static bool ShouldConcentrateSandboxSteeds(int islandIndex) =>
        ShouldConcentrateSandboxSteeds(islandIndex, RuntimeServices.IsIsland1SandboxEnabled);

    public static bool ShouldConcentrateSandboxSteeds(int islandIndex, bool enableIsland1Sandbox) =>
        islandIndex == 0 && enableIsland1Sandbox;

    public static bool ShouldConcentrateFeaturedSteeds(int islandIndex) => islandIndex == 1;

    public static bool IsIsland1BasicSteed(SteedType type) => Array.IndexOf(BasicHorsePriority, type) >= 0;

    public static bool IsFeaturedSteed(SteedType type) => type is not (SteedType.INVALID or SteedType.Total) &&
        Enum.IsDefined(type) && !IsIsland1BasicSteed(type);

    public SteedType? SelectIsland1Replacement(IEnumerable<SteedType> available, ISet<SteedType> alreadyPlaced)
    {
        var availableTypes = available.ToHashSet();
        SteedType? fallback = null;
        foreach (var type in BasicHorsePriority)
        {
            if (!availableTypes.Contains(type)) continue;
            if (!alreadyPlaced.Contains(type)) return type;
            fallback ??= type;
        }

        return fallback;
    }

    public IReadOnlyList<SteedType> SelectIsland2MissingFeatured(ISet<SteedType> alreadyPlaced,
        IEnumerable<SteedType> available, int targetCount = Island2TargetFeaturedCount)
    {
        var placed = alreadyPlaced.Where(IsFeaturedSteed).Select(Canonicalize).ToHashSet();
        var missing = new List<SteedType>();
        if (placed.Count >= targetCount) return missing;

        var availableTypes = available.Where(IsFeaturedSteed).Select(Canonicalize).ToList();
        var availableSet = availableTypes.ToHashSet();
        foreach (var type in FeaturedSteedPriority.Concat(availableTypes))
        {
            if (!availableSet.Contains(type) || !placed.Add(type)) continue;
            missing.Add(type);
            if (placed.Count >= targetCount) break;
        }

        return missing;
    }
}
