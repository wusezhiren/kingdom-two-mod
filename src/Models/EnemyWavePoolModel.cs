namespace KingdomThreeIslands.Models;

/// <summary>描述当前波次及其可以使用的敌怪预制体。</summary>
public readonly record struct WavePoolContext(
    int IslandIndex,
    int DaysOnIsland,
    int TotalDay,
    WaveType WaveType,
    bool IsBloodMoon,
    bool IsRetaliation,
    bool SpawnOnBothSides,
    Func<EnemyType, bool> IsEnemyAvailable);

/// <summary>记录同一晚两侧共享的精英怪余量。</summary>
internal sealed class NightQuotaState
{
    public bool IsBloodMoon { get; init; }
    public bool FirstSideProcessed { get; set; }
    public int Boss;
    public int BossWithStealer;
    public int Crusher;
    public int Stealer;
}

/// <summary>按岛屿、天数与波次类型计算经典战役的敌怪阵容。</summary>
public sealed class EnemyWavePoolModel
{
    private readonly Dictionary<(int TotalDay, int IslandIndex, bool IsRetaliation), NightQuotaState> _quotas = new();
    private int? _quotaDay;
    private int? _sameDayRetaliation;

    public void ResetForIslandChange()
    {
        _quotas.Clear();
        _quotaDay = null;
        _sameDayRetaliation = null;
    }

    public void MarkSameDayRetaliationTriggered(int day) => _sameDayRetaliation = day;

    public bool HasSameDayRetaliationTriggered(int day) => _sameDayRetaliation == day;

    public bool ConsumeSameDayRetaliationFlag(int day)
    {
        var triggered = HasSameDayRetaliationTriggered(day);
        if (_sameDayRetaliation <= day) _sameDayRetaliation = null;
        return triggered;
    }

    public List<EnemyType> TransformWave(IList<EnemyType> waveTypes, in WavePoolContext ctx)
    {
        var island = ctx.IslandIndex;
        var days = ctx.DaysOnIsland;
        var result = new List<EnemyType>(waveTypes.Count);
        if (ctx.WaveType is WaveType.PortalDefence or WaveType.PortalProximity or WaveType.EventWave)
        {
            foreach (var type in waveTypes)
                if (island != 0 || !IsForbiddenOnFirstIsland(type)) result.Add(type);
            return result;
        }

        if (ctx.WaveType == WaveType.Recovery)
        {
            foreach (var type in waveTypes)
                if (IsAllowedInRecovery(type, island, days) && ctx.IsEnemyAvailable(type)) result.Add(type);
            return result;
        }

        if (ctx.WaveType is not (WaveType.Regular or WaveType.BossWave or WaveType.Retaliation))
            return new List<EnemyType>(waveTypes);

        var bloodMoon = ctx.IsBloodMoon || ctx.IsRetaliation;
        foreach (var type in waveTypes)
        {
            if (type is EnemyType.TrollMedium or EnemyType.ToughTroll or EnemyType.Squid ||
                (island > 0 && type == EnemyType.Knight))
                result.Add(type);
            else if (type == EnemyType.TrollWeak)
                result.Add(island >= 2 || (island == 1 && bloodMoon) ? EnemyType.TrollMedium : type);
        }

        if (island == 0)
        {
            if (bloodMoon)
            {
                SetCount(result, EnemyType.ToughTroll, Math.Clamp(4 + days / 2, 5, 14), int.MaxValue);
                var squids = days >= 17 ? 2 : days >= 12 || ctx.TotalDay >= 15 ? 1 : 0;
                SetCount(result, EnemyType.Squid, squids, squids);
            }
            else
            {
                if (days <= 5)
                {
                    for (var i = 0; i < result.Count; i++)
                        if (result[i] is EnemyType.ToughTroll or EnemyType.Squid) result[i] = EnemyType.TrollMedium;
                }
                else
                {
                    SetCount(result, EnemyType.ToughTroll, 1, Math.Clamp((days - 4) / 2, 1, 4));
                    SetCount(result, EnemyType.Squid, 0, 0);
                }
            }
        }
        else if (island == 1 && !bloodMoon)
        {
            SetCount(result, EnemyType.Squid, days >= 4 ? 1 : 0, days >= 2 ? Math.Clamp(days / 4, 1, 2) : 0);
            var knights = days >= 3 ? Math.Clamp((days - 1) / 3, 1, 2) : 0;
            SetCount(result, EnemyType.Knight, knights, knights);
        }
        else
        {
            var squids = island == 1 ? Math.Clamp(1 + days / 6, 1, 3) :
                bloodMoon ? Math.Clamp(2 + days / 4, 2, 4) : Math.Clamp(1 + days / 5, 1, 3);
            var knights = island == 1 ? Math.Clamp(1 + days / 5, 1, 3) :
                bloodMoon ? Math.Clamp(2 + days / 4, 2, 4) : Math.Clamp(1 + days / 4, 1, 3);
            SetCount(result, EnemyType.Squid, squids, squids);
            SetCount(result, EnemyType.Knight, knights, knights);

            if (bloodMoon)
            {
                var toughTrolls = island == 1 ? Math.Clamp(6 + days / 2, 7, 16) : Math.Clamp(10 + days / 2, 10, 22);
                SetCount(result, EnemyType.ToughTroll, toughTrolls, int.MaxValue);
            }
            else
            {
                SetCount(result, EnemyType.ToughTroll, 1, int.MaxValue);
            }

            AddNightQuota(result, ctx, bloodMoon);
        }

        return ResolveAvailableEnemies(result, ctx);
    }

    private static bool IsForbiddenOnFirstIsland(EnemyType type) =>
        type is EnemyType.Crusher or EnemyType.Boss or EnemyType.KillerBoss or EnemyType.BossWithStealer
            or EnemyType.GauntletBoss or EnemyType.Knight or EnemyType.Stealer;

    private static bool IsAllowedInRecovery(EnemyType type, int island, int days) => type switch
    {
        EnemyType.TrollWeak => island < 2,
        EnemyType.TrollMedium => true,
        EnemyType.ToughTroll => island > 0 || days >= 6,
        EnemyType.Squid => island >= 2 || (island == 1 && days >= 2),
        EnemyType.Knight => island >= 2 || (island == 1 && days >= 3),
        EnemyType.Crusher => island >= 2 && days >= 4,
        EnemyType.Stealer => island >= 2 && days >= 5,
        _ => false
    };

    private static void SetCount(List<EnemyType> wave, EnemyType type, int minimum, int maximum)
    {
        var count = 0;
        wave.RemoveAll(enemy => enemy == type && ++count > maximum);
        Add(wave, type, minimum - count);
    }

    private static void Add(List<EnemyType> wave, EnemyType type, int count)
    {
        for (var i = 0; i < count; i++) wave.Add(type);
    }

    private void AddNightQuota(List<EnemyType> wave, in WavePoolContext ctx, bool bloodMoon)
    {
        if (_quotaDay != ctx.TotalDay)
        {
            _quotas.Clear();
            _quotaDay = ctx.TotalDay;
        }

        var key = (ctx.TotalDay, ctx.IslandIndex, ctx.IsRetaliation);
        if (!_quotas.TryGetValue(key, out var quota))
        {
            quota = CreateQuota(ctx, bloodMoon);
            _quotas[key] = quota;
        }
        else if (quota.IsBloodMoon != bloodMoon)
        {
            if (!bloodMoon) return;

            // 同一晚升为血月时，扣除常规波次已经分配的寄居蟹与偷冠怪。
            var regular = CreateQuota(ctx, false);
            var upgraded = CreateQuota(ctx, true);
            upgraded.Crusher -= regular.Crusher - quota.Crusher;
            upgraded.Stealer -= regular.Stealer - quota.Stealer;
            _quotas[key] = quota = upgraded;
        }

        var split = ctx.SpawnOnBothSides && !quota.FirstSideProcessed;
        var giants = quota.Boss + quota.BossWithStealer;
        var sideGiants = split ? (giants + 1) / 2 : giants;
        var carriers = Take(ref quota.BossWithStealer, sideGiants);
        Add(wave, EnemyType.BossWithStealer, carriers);
        Add(wave, EnemyType.Boss, Take(ref quota.Boss, sideGiants - carriers));
        Add(wave, EnemyType.Crusher, Take(ref quota.Crusher, split ? (quota.Crusher + 1) / 2 : quota.Crusher));
        Add(wave, EnemyType.Stealer, Take(ref quota.Stealer, split ? (quota.Stealer + 1) / 2 : quota.Stealer));
        quota.FirstSideProcessed = true;
    }

    private static NightQuotaState CreateQuota(in WavePoolContext ctx, bool bloodMoon)
    {
        var days = ctx.DaysOnIsland;
        if (!bloodMoon)
            return new NightQuotaState { Crusher = days >= 4 ? 1 : 0, Stealer = days >= 5 ? 1 : 0 };

        if (ctx.IslandIndex == 1)
            return new NightQuotaState { IsBloodMoon = true, Boss = 1, Crusher = ctx.IsRetaliation || days >= 10 ? 2 : 1 };

        var giants = 2 + (days >= 8 ? 1 : 0) + (ctx.IsRetaliation || days >= 14 ? 1 : 0);
        var carriers = giants >= 3 && (ctx.IsRetaliation || days >= 14) ? 2 : 1;
        return new NightQuotaState
        {
            IsBloodMoon = true,
            Boss = giants - carriers,
            BossWithStealer = carriers,
            Crusher = ctx.IsRetaliation ? 3 : 2,
            Stealer = ctx.IsRetaliation || days >= 10 ? 2 : 1
        };
    }

    private static int Take(ref int remaining, int limit)
    {
        var count = Math.Min(remaining, limit);
        remaining -= count;
        return count;
    }

    private static List<EnemyType> ResolveAvailableEnemies(List<EnemyType> wave, in WavePoolContext ctx)
    {
        var available = ctx.IsEnemyAvailable;
        var result = new List<EnemyType>(wave.Count);
        foreach (var type in wave)
        {
            if (available(type))
            {
                result.Add(type);
                continue;
            }

            if (type == EnemyType.BossWithStealer)
            {
                // 拆出的偷冠怪占用原携带型巨人的名额，独立偷冠怪仍按原配额生成。
                AddAvailable(EnemyType.Boss);
                AddAvailable(EnemyType.Stealer);
            }
            else if (available(EnemyType.ToughTroll))
            {
                Add(result, EnemyType.ToughTroll, type == EnemyType.Crusher && ctx.IslandIndex == 1 ? 2 : 1);
            }
        }
        return result;

        void AddAvailable(EnemyType type)
        {
            if (available(type)) result.Add(type);
            else if (available(EnemyType.ToughTroll)) result.Add(EnemyType.ToughTroll);
        }
    }
}
