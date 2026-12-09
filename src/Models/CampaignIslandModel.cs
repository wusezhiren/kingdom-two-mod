using KingdomThreeIslands.Core;

namespace KingdomThreeIslands.Models;

/// <summary>定义战役已解锁的科技时代。</summary>
public enum TechAgeLevel { None = 0, Wood = 1, Stone = 2, Iron = 3 }

/// <summary>集中执行三岛索引、主城升级及科技解锁规则。</summary>
public sealed class CampaignIslandModel
{
    public const int MaxIslandCount = 3;
    private int _currentIslandIndex;
    private int _currentBiomeIndex = -1;
    private object? _campaignIdentity;
    public int FurthestReachedIslandIndex { get; private set; }
    public bool IsClassicCampaign { get; private set; }
    public RulerRosterModel Rulers { get; } = new();
    public ArtifactRosterModel Artifacts { get; } = new();

    /// <summary>返回限制在有效区间内的当前岛屿索引。</summary>
    public int CurrentIslandIndex => IsClassicCampaign ? Math.Clamp(_currentIslandIndex, 0, MaxIslandCount - 1) : Math.Max(0, _currentIslandIndex);
    /// <summary>设置当前岛屿索引，经典战役使用三岛范围。</summary>
    public void SetCurrentIsland(int index) => _currentIslandIndex = IsClassicCampaign
        ? Math.Clamp(index, 0, MaxIslandCount - 1)
        : Math.Max(0, index);
    public int CurrentCastleLevel { get; private set; }
    public TechAgeLevel FurthestTechAge { get; private set; }
    public bool HasStoneTech => FurthestTechAge >= TechAgeLevel.Stone;
    public bool HasIronTech => FurthestTechAge >= TechAgeLevel.Iron;
    public string TechAgeLabel => FurthestTechAge switch
    {
        TechAgeLevel.Wood => "木器",
        TechAgeLevel.Stone => "石头",
        TechAgeLevel.Iron => "铁器",
        _ => "无"
    };
    public bool IsCastleUpgradeCapped => !CanUpgradeCastleFrom(CurrentCastleLevel);
    public bool IsTopTierWorkshopUnlocked => CanUnlockStoneTierShops(CurrentCastleLevel);
    public int CurrentBiomeIndex => _currentBiomeIndex;
    public SteedPoolModel SteedPool { get; } = new();
    internal bool IsSynchronized => InteropAccessor.IsAlive(_campaignIdentity);

    public bool CanUpgradeCastleFrom(int castleLevel) => CanUpgradeCastleFrom(castleLevel, RuntimeServices.IsIsland1SandboxEnabled);

    public bool CanUpgradeCastleFrom(int castleLevel, bool enableIsland1Sandbox)
    {
        if (castleLevel >= 7) return false;
        if (castleLevel >= 4 && (!HasStoneTech || (CurrentIslandIndex == 0 && !IsSandboxIslandOne(enableIsland1Sandbox)))) return false;
        if (castleLevel >= 6 && !HasIronTech) return false;
        return true;
    }

    public bool CanUnlockStoneTierShops(int castleLevel) => CanUnlockStoneTierShops(castleLevel, RuntimeServices.IsIsland1SandboxEnabled);

    public bool CanUnlockStoneTierShops(int castleLevel, bool enableIsland1Sandbox) =>
        castleLevel >= 5 && HasStoneTech && (CurrentIslandIndex > 0 || IsSandboxIslandOne(enableIsland1Sandbox));

    private bool IsSandboxIslandOne(bool enabled) => enabled && IsClassicCampaign && CurrentIslandIndex == 0;

    public void SetCastleLevel(int level) => CurrentCastleLevel = Math.Clamp(level, 0, 7);

    public void SetFurthestTechAge(TechAgeLevel techAge) => FurthestTechAge = techAge;

    /// <summary>同步活动存档中的岛屿、生态及跨岛共享的科技。</summary>
    public void Synchronize(object? campaignIdentity, int islandIndex, int biomeIndex, TechAgeLevel furthestTechAge = TechAgeLevel.None, int furthestIslandIndex = -1, bool isClassicCampaign = false)
    {
        var campaignChanged = !InteropAccessor.SameNativeObject(_campaignIdentity, campaignIdentity);
        var nextIslandIndex = isClassicCampaign ? Math.Clamp(islandIndex, 0, MaxIslandCount - 1) : Math.Max(0, islandIndex);
        if (isClassicCampaign)
        {
            var resetClassicProgress = campaignChanged || !IsClassicCampaign;
            FurthestReachedIslandIndex = resetClassicProgress
                ? Math.Clamp(Math.Max(islandIndex, furthestIslandIndex), 0, MaxIslandCount - 1)
                : Math.Clamp(Math.Max(FurthestReachedIslandIndex, Math.Max(islandIndex, furthestIslandIndex)), 0, MaxIslandCount - 1);
            Rulers.SyncProgress(FurthestReachedIslandIndex, resetClassicProgress);
        }
        else FurthestReachedIslandIndex = Math.Max(nextIslandIndex, furthestIslandIndex);
        if (campaignChanged || !isClassicCampaign) Artifacts.Reset();
        if (campaignChanged || _currentIslandIndex != nextIslandIndex) SetCastleLevel(0);
        if (furthestTechAge != TechAgeLevel.None || campaignChanged) SetFurthestTechAge(furthestTechAge);

        IsClassicCampaign = isClassicCampaign;
        _campaignIdentity = campaignIdentity;
        _currentIslandIndex = nextIslandIndex;
        _currentBiomeIndex = biomeIndex;
    }
    /// <summary>选择配置生态或回退到主线橡木桦木生态。</summary>
    public int ResolveBiomeIndex(int requestedIndex, int oakAndBirchIndex) => requestedIndex >= 0 ? requestedIndex : oakAndBirchIndex;
}
