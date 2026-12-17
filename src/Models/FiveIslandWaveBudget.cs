namespace KingdomThreeIslands.Models;

// 仅计算一整波的计划，不调度事件。输入是对应难度未经扩量的主波普通怪，
// 不包括精英、高扩散单位、在场存量和召唤子怪。无法分类时不能用主波总数代替。
internal static class FiveIslandWaveBudget
{
    internal enum Window { Unknown, Night, BloodMoon, Retaliation, Tutorial, NonCombat }
    internal readonly record struct Baseline(FiveIslandVoyage.Context Owner, int Island, Window Kind,
        int WaveOrdinal, int OrdinaryLeft, int OrdinaryRight);
    internal readonly record struct Plan(long Left, long Right, bool AllowMix)
    {
        internal long Total => Left + Right;
    }

    internal static Plan Calculate(FiveIslandVoyage game, Baseline wave)
    {
        game.RequireActiveIsland(wave.Owner, wave.Island);
        if (wave.OrdinaryLeft < 0 || wave.OrdinaryRight < 0 || wave.WaveOrdinal < 0)
            throw new ArgumentOutOfRangeException(nameof(wave));
        long left = wave.OrdinaryLeft, right = wave.OrdinaryRight;
        long total = left + right;
        if (wave.Kind is Window.Tutorial or Window.NonCombat) return new(left, right, false);
        if (wave.Kind is not (Window.Night or Window.BloodMoon or Window.Retaliation))
            throw new ArgumentException("Unclassified wave", nameof(wave));
        if (total == 0) return default;

        var visit = game.At(wave.Island);
        // 整波只取整一次，再按原比例分新增量。平分余数时按原生波序轮换，不靠调用次数。
        long extra = (total * (visit.OrdinaryPercent - 100) + 50) / 100;
        long addLeft = Math.DivRem(checked(extra * left), total, out long remainder);
        if (2 * remainder > total || (2 * remainder == total && wave.WaveOrdinal % 2 == 0)) addLeft++;
        return new(left + addLeft, right + extra - addLeft, visit.Mixed);
    }
}
