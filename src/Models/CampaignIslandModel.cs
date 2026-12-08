namespace KingdomThreeIslands.Models;

/// <summary>集中执行三岛索引及第三岛科技解锁规则。</summary>
public sealed class CampaignIslandModel
{
    public const int MaxIslandCount = 3;
    private int _currentIslandIndex;
    private int _currentBiomeIndex = -1;
    private object? _campaignIdentity;

    /// <summary>返回限制在有效区间内的当前岛屿索引。</summary>
    public int CurrentIslandIndex => Math.Clamp(_currentIslandIndex, 0, MaxIslandCount - 1);
    /// <summary>设置当前岛屿索引并钳制到三岛范围。</summary>
    public void SetCurrentIsland(int index) => _currentIslandIndex = Math.Clamp(index, 0, MaxIslandCount - 1);
    /// <summary>判断第三岛是否应开放顶层工坊。</summary>
    public bool IsTopTierWorkshopUnlocked => CurrentIslandIndex == 2;
    public int CurrentBiomeIndex => _currentBiomeIndex;

    /// <summary>同步从活动存档解析出的岛屿序号及生态编号。</summary>
    public void Synchronize(object? campaignIdentity, int islandIndex, int biomeIndex)
    {
        if (campaignIdentity is not null && !ReferenceEquals(_campaignIdentity, campaignIdentity))
        {
            _campaignIdentity = campaignIdentity;
            _currentIslandIndex = 0;
        }
        _currentIslandIndex = Math.Clamp(islandIndex, 0, MaxIslandCount - 1);
        _currentBiomeIndex = biomeIndex;
    }
    /// <summary>选择配置生态或回退到主线橡木桦木生态。</summary>
    public int ResolveBiomeIndex(int requestedIndex, int oakAndBirchIndex) => requestedIndex >= 0 ? requestedIndex : oakAndBirchIndex;
}
