namespace KingdomThreeIslands.Models;

/// <summary>管理确定性周期血月与拆门反扑状态。</summary>
public sealed class BloodMoonModel
{
    private readonly int _reignSeed;
    private int _completedPeriodicBloodMoons;
    private bool _pendingRetaliation;
    private int _nextDay;
    private int _currentDay;
    private SeasonType _currentSeason;

    /// <summary>创建战役周期状态。</summary>
    public BloodMoonModel(int reignSeed = 1) => _reignSeed = reignSeed;
    public int NextPeriodicBloodMoonDay => _nextDay;
    public int CurrentDay => _currentDay;
    public BloodMoonType TonightMoonType { get; private set; }
    public bool PendingRetaliationBloodMoon => _pendingRetaliation;
    public SeasonType CurrentSeason => _currentSeason;

    /// <summary>同步游戏存档中的日序和季节。</summary>
    public void Synchronize(int currentDay, SeasonType season)
    {
        _currentDay = Math.Max(0, currentDay);
        _currentSeason = season;
    }

    /// <summary>为新岛或新周期安排稳定可复现的血月日期。</summary>
    public void Schedule(int islandIndex, int currentDay, int minDays, int maxDays)
    {
        var low = Math.Max(1, Math.Min(minDays, maxDays));
        var high = Math.Max(low, Math.Max(minDays, maxDays));
        var seed = HashCode.Combine(_reignSeed, Math.Clamp(islandIndex, 0, 2), _completedPeriodicBloodMoons);
        var random = new Random(seed);
        _nextDay = currentDay + random.Next(low, high + 1);
    }

    /// <summary>记录拆门反扑请求。</summary>
    public void NotifyPortalDestroyed() => _pendingRetaliation = true;

    /// <summary>消费拆门请求，并按需更新当晚血月类型。</summary>
    public void ConsumePendingRetaliation(bool markTonightRetaliation = true)
    {
        _pendingRetaliation = false;
        if (markTonightRetaliation) TonightMoonType = BloodMoonType.Retaliation;
    }

    /// <summary>清理上一份战役的日期、周期和待处理反扑。</summary>
    public void ResetRuntimeForNewCampaign()
    {
        _completedPeriodicBloodMoons = 0;
        _pendingRetaliation = false;
        _nextDay = 0;
        _currentDay = 0;
        _currentSeason = default;
        TonightMoonType = BloodMoonType.None;
    }

    /// <summary>每日清晨推进本次运行时的日序。</summary>
    public int AdvanceDay() => ++_currentDay;

    /// <summary>判定当晚血月，并在周期血月后推进下一轮日期。</summary>
    public BloodMoonType EvaluateDay(int islandIndex, int currentDay, int minDays, int maxDays, bool retaliate = true)
    {
        var periodic = _nextDay > 0 && currentDay >= _nextDay;
        TonightMoonType = _pendingRetaliation && retaliate ? BloodMoonType.Retaliation : periodic ? BloodMoonType.Periodic : BloodMoonType.None;
        if (retaliate) ConsumePendingRetaliation(false);
        _currentDay = Math.Max(_currentDay, currentDay);
        if (periodic)
        {
            _completedPeriodicBloodMoons++;
            Schedule(islandIndex, currentDay + 1, minDays, maxDays);
        }
        return TonightMoonType;
    }

    /// <summary>返回距下一次周期血月的非负天数。</summary>
    public int DaysUntilNext(int currentDay) => _nextDay <= 0 ? 0 : Math.Max(0, _nextDay - currentDay);
}
