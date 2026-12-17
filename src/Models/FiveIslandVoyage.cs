using System;
using System.Linq;
using System.Text.Json.Serialization;
using Site = KingdomThreeIslands.Models.FiveIslandLayout.Site;

namespace KingdomThreeIslands.Models;

// 岛号为显示号 1..5；与原生索引、存档写入权限无关。
internal sealed class FiveIslandVoyage
{
    internal const string ModeId = "kingdomthreeislands.independent-five-island";
    internal const int Count = 5;

    // 基线标识由外部核对，不能由难度显示名推断。RunId 区分同种子重开。
    internal sealed record Context(string Mode, Guid RunId, int UiSlot, long Seed, string CursedBaseline);
    internal enum Technology { Wood, Stone, Iron }
    // 对应原版 TechnologyAge，不能直接转换从 Wood=0 开始的战役科技枚举。
    internal enum LighthouseTier { None = 0, Wood = 1, Stone = 2, Iron = 3 }
    internal sealed record Island(int FirstVisit, bool ObjectiveMet, string State)
    {
        public bool Visited => FirstVisit != 0;
        // 默认值不改变 v2 老测试档的字节表示，便于严格读回校验。
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Site Unlocked { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Lighthouse { get; init; }
        // 老试航只有亮灭，不能推断材质。离岛时保留最后观测值供地图参考。
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public LighthouseTier? LighthouseTech { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool AwaitingLighthouse { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool BonusReleased { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int CollectedMask { get; init; }
        // Point IDs cannot contain '/'. Canonical order keeps duplicate callbacks and reloads idempotent.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DestroyedPortals { get; init; }
        internal bool PortalDestroyed(string id) => DestroyedPortals?.Split('/').Contains(id, StringComparer.Ordinal) == true;
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? AwaySince { get; init; }
        internal bool Mixed => Visited && FiveIslandLayout.Rules.At(FirstVisit).Mixed;
        internal int OrdinaryPercent => Visited ? FiveIslandLayout.Rules.At(FirstVisit).Percent : 0;
        internal Technology? Facility => !Visited ? null : FiveIslandLayout.Rules.At(FirstVisit).Facility switch
        {
            "core.stone" => Technology.Stone, "core.iron" => Technology.Iron, _ => null
        };
    }
    internal sealed record Progress(Technology Purchased, string DifficultyRules);
    internal enum Outcome { Unknown, Cancelled, Failed, Arrived }
    internal enum CampaignVerdict { Unknown, Continuing, Completed }
    internal sealed record Snapshot(Context Owner, int Current, Island[] Islands, Progress Progress,
        CampaignVerdict Verdict)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? ArrivalDay { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? ContentDigest { get; init; }
    }

    // 只在一次已确认的返航中产生。读取快照不重发，具体衰败由原版按岛和对象处理。
    internal readonly record struct ReturnInterval(int Island, double LastPlayedDay, double ArrivalDay)
    {
        internal double DaysAway => ArrivalDay - LastPlayedDay;
    }

    private readonly Snapshot data;
    internal long Seed => data.Owner.Seed;
    internal int Current => data.Current;
    internal double? ArrivalDay => data.ArrivalDay;
    internal int VisitedCount => data.Islands.Count(i => i.Visited);
    private bool Unlocked(int number) => FiveIslandLayout.Rules.Unlocked(number, n => At(n).Visited);
    internal int FurthestUnlocked => Enumerable.Range(1, Count).Last(Unlocked);
    internal Island At(int number) { CheckIsland(number); return data.Islands[number - 1]; }
    internal bool CanSail(int number) => !Completed && number != Current && Unlocked(number);
    internal bool ReadyToSettle => !Completed && data.Islands.All(i => i.ObjectiveMet);
    internal bool Completed => data.Verdict == CampaignVerdict.Completed;
    internal Snapshot Capture() => data with { Islands = data.Islands.ToArray() };

    private FiveIslandVoyage(Snapshot snapshot) => data = snapshot;

    private static void CheckIsland(int number)
    {
        if (number is < 1 or > Count)
            throw new ArgumentOutOfRangeException(nameof(number), number, "Expected island 1..5");
    }

    private static void CheckContext(Context active, Context owner, Progress progress)
    {
        if (active is not { Mode: ModeId, UiSlot: 1 } || active.RunId == Guid.Empty || active != owner)
            throw new ArgumentException("Unknown or mismatched five-island campaign");
        ArgumentNullException.ThrowIfNull(progress);
        if (string.IsNullOrWhiteSpace(active.CursedBaseline) || progress.DifficultyRules != active.CursedBaseline)
            throw new ArgumentException("Unconfirmed difficulty rules");
    }

    internal static FiveIslandVoyage Start(Context active, int initialIsland, Progress progress)
    {
        CheckIsland(initialIsland);
        if (initialIsland != 1) throw new ArgumentException("Campaign starts on island 1");
        var islands = Enumerable.Range(1, Count).Select(i => new Island(i == 1 ? 1 : 0, false, "")).ToArray();
        return Restore(active, new Snapshot(active, initialIsland, islands, progress, CampaignVerdict.Continuing)
            { ContentDigest = FiveIslandLayout.Content.Digest });
    }

    // 重载仅接受与当前外部身份匹配的完整快照，不把重载模拟成一次到达。
    internal static FiveIslandVoyage Restore(Context active, Snapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        CheckContext(active, snapshot.Owner, snapshot.Progress);
        if (!FiveIslandLayout.Matches(snapshot.ContentDigest)) throw new ArgumentException("Campaign content changed");
        CheckIsland(snapshot.Current);
        if (snapshot.Islands is not { Length: Count })
            throw new ArgumentException("Expected exactly five island records");
        var islands = snapshot.Islands.ToArray();
        if (islands.Any(i => i is null || i.State is null || (i.ObjectiveMet && !i.Visited)) ||
            !islands[snapshot.Current - 1].Visited)
            throw new ArgumentException("Invalid island history");
        if (snapshot.ArrivalDay is double day && (!double.IsFinite(day) || day < 0))
            throw new ArgumentException("Invalid arrival day");
        for (int i = 0; i < Count; i++)
        {
            var island = islands[i];
            bool away = snapshot.ArrivalDay.HasValue && island.Visited && i + 1 != snapshot.Current;
            if (island.AwaySince.HasValue != away || (island.AwaySince is double left &&
                (!double.IsFinite(left) || left < 0 || left > snapshot.ArrivalDay)))
                throw new ArgumentException("Invalid island departure day");
            if (island.LighthouseTech is { } tier && (!island.Visited || (uint)tier > (uint)LighthouseTier.Iron ||
                island.Lighthouse != (tier != LighthouseTier.None)) ||
                island.AwaitingLighthouse && (i + 1 != snapshot.Current || !snapshot.ArrivalDay.HasValue))
                throw new ArgumentException("Invalid lighthouse observation");
            int allowedDrops = island.BonusReleased ? (1 << FiveIslandLayout.DiamondBonus(i + 1)) - 1 : 0;
            if ((island.CollectedMask & ~allowedDrops) != 0)
                throw new ArgumentException("Unknown or unreleased bonus drop");
            if (island.DestroyedPortals is { } destroyed)
            {
                var ids = destroyed.Split('/');
                if (!island.Visited || ids.Length > 512 || !ids.SequenceEqual(ids.Distinct().OrderBy(id => id, StringComparer.Ordinal)) ||
                    ids.Any(id => !FiveIslandLayout.IsSmallPortal(i + 1, id)))
                    throw new ArgumentException("Invalid destroyed portal history");
            }
            if ((!island.Visited && (island.Lighthouse || island.Unlocked != Site.None || island.BonusReleased)) ||
                (island.Unlocked & ~FiveIslandLayout.Available(i + 1)) != 0)
                throw new ArgumentException("Invalid island discoveries");
        }
        // 首访序号必须是连续前缀，只有 2、3 号岛可以交换先后。
        if (!FiveIslandLayout.Rules.ValidHistory(islands.Select(i => i.FirstVisit).ToArray()))
            throw new ArgumentException("Invalid first visits");
        if (snapshot.Progress.Purchased != Technology.Wood && !islands.Any(i => i.Facility == snapshot.Progress.Purchased))
            throw new ArgumentException("Technology facility not reached");
        if (snapshot.Verdict is not (CampaignVerdict.Continuing or CampaignVerdict.Completed) ||
            (snapshot.Verdict == CampaignVerdict.Completed && !islands.All(i => i.ObjectiveMet)))
            throw new ArgumentException("Invalid campaign verdict");
        return new FiveIslandVoyage(snapshot with { Islands = islands });
    }

    // 外部航线确认不能替代出发前的解锁和首访顺序检查；已访问岛之间不要求相邻。
    internal FiveIslandVoyage Sail(Context active, int from, int to, bool? routeConfirmed,
        Outcome outcome)
        => Cross(active, from, to, routeConfirmed, outcome, null, null, out _);

    internal FiveIslandVoyage SailAt(Context active, int from, int to, bool? routeConfirmed, Outcome outcome,
        double departureDay, double arrivalDay, out ReturnInterval? returning)
        => Cross(active, from, to, routeConfirmed, outcome, departureDay, arrivalDay, out returning);

    private FiveIslandVoyage Cross(Context active, int from, int to, bool? routeConfirmed, Outcome outcome,
        double? departureDay, double? arrivalDay, out ReturnInterval? returning)
    {
        returning = null;
        CheckContext(active, data.Owner, data.Progress);
        CheckIsland(from);
        CheckIsland(to);
        if (from != Current || !CanSail(to) || routeConfirmed != true || outcome != Outcome.Arrived)
            throw new InvalidOperationException("No confirmed crossing from the current island");
        // 旧的无时钟试航只能在首次出航前切换；不能猜测已经离开的岛的时间。
        if (data.ArrivalDay.HasValue != arrivalDay.HasValue && (data.ArrivalDay.HasValue || VisitedCount > 1))
            throw new InvalidOperationException("Missing campaign clock history");
        var next = Capture() with { Current = to, ArrivalDay = arrivalDay };
        if (departureDay is double departure && arrivalDay is double arrival)
        {
            if (!double.IsFinite(departure) || !double.IsFinite(arrival) ||
                departure < (data.ArrivalDay ?? 0) || arrival < departure)
                throw new ArgumentOutOfRangeException(nameof(departureDay), "Invalid crossing days");
            next.Islands[from - 1] = At(from) with { AwaySince = departure, AwaitingLighthouse = false };
            next.Islands[to - 1] = At(to) with { AwaySince = null, AwaitingLighthouse = At(to).Visited };
        }
        if (!At(to).Visited) next.Islands[to - 1] = At(to) with { FirstVisit = VisitedCount + 1 };
        var result = Restore(active, next);
        if (At(to).AwaySince is double last && arrivalDay is double now)
            returning = new ReturnInterval(to, last, now);
        return result;
    }

    // 仅在原生付款确认后记录购买。航行与设施分配不依赖付款。
    internal FiveIslandVoyage RecordPurchase(Context active, Technology purchased)
    {
        CheckContext(active, data.Owner, data.Progress);
        if (Completed || At(Current).Facility != purchased || (int)purchased != (int)data.Progress.Purchased + 1)
            throw new InvalidOperationException("Unavailable technology purchase");
        return new FiveIslandVoyage(data with { Progress = data.Progress with { Purchased = purchased } });
    }

    internal void RequireActiveIsland(Context active, int island)
    {
        CheckContext(active, data.Owner, data.Progress);
        if (Completed || island != Current) throw new InvalidOperationException("Inactive island");
    }

    // 累积已解锁点位。灯塔是当前状态，允许后续观察到损坏；迟到的异岛事件拒绝。
    internal FiveIslandVoyage ObserveMap(Context active, int island, Site newlyUnlocked, bool? lighthouse = null)
    {
        RequireActiveIsland(active, island);
        var old = At(island);
        var next = Capture();
        next.Islands[island - 1] = old with {
            Unlocked = old.Unlocked | newlyUnlocked, Lighthouse = lighthouse ?? old.Lighthouse,
            LighthouseTech = lighthouse.HasValue ? null : old.LighthouseTech
        };
        return Restore(active, next);
    }

    // 由当前岛完成衰败后的场景反馈。普通返航与失冠继承由原生 ApplyBoat 分别处理。
    internal FiveIslandVoyage ObserveLighthouse(Context active, int island, LighthouseTier tier)
    {
        RequireActiveIsland(active, island);
        var next = Capture();
        next.Islands[island - 1] = At(island) with {
            Lighthouse = tier != LighthouseTier.None, LighthouseTech = tier, AwaitingLighthouse = false
        };
        return Restore(active, next);
    }

    // Only a confirmed destruction of a bound regular portal can retire its placement.
    internal FiveIslandVoyage RecordPortalDestroyed(Context active, int island, string id)
    {
        RequireActiveIsland(active, island);
        if (!FiveIslandLayout.IsSmallPortal(island, id)) throw new ArgumentException("Unknown regular portal");
        var old = At(island);
        if (old.PortalDestroyed(id)) return this;
        var ids = old.DestroyedPortals?.Split('/') ?? Array.Empty<string>();
        var next = Capture();
        next.Islands[island - 1] = old with {
            DestroyedPortals = string.Join("/", ids.Append(id).OrderBy(key => key, StringComparer.Ordinal))
        };
        return Restore(active, next);
    }

    // 同一战役的两个玩家共享一个进度引用。只在原子提交成功后返回新增掉落或拾取结果。
    internal static int OpenBonus(ref FiveIslandVoyage current, Context active, int island)
    {
        return ChangeBonus(ref current, active, island, 0) ? FiveIslandLayout.DiamondBonus(island) : 0;
    }

    // 0 起算的掉落编号在本战役、本岛内稳定。只列出箱子中尚未首次拾取的额外钻石。
    internal IEnumerable<int> PendingDrops(int island)
    {
        var state = At(island);
        return state.BonusReleased ? Enumerable.Range(0, FiveIslandLayout.DiamondBonus(island))
            .Where(index => (state.CollectedMask & (1 << index)) == 0) : Enumerable.Empty<int>();
    }

    internal static bool CollectBonus(ref FiveIslandVoyage current, Context active, int island, int index)
    {
        if (index < 0 || index >= FiveIslandLayout.DiamondBonus(island))
            throw new ArgumentOutOfRangeException(nameof(index));
        return ChangeBonus(ref current, active, island, 1 << index);
    }

    private static bool ChangeBonus(ref FiveIslandVoyage current, Context active, int island, int bit)
    {
        while (true)
        {
            var previous = Volatile.Read(ref current);
            previous.RequireActiveIsland(active, island);
            var old = previous.At(island);
            if (bit == 0 ? old.BonusReleased : !old.BonusReleased || (old.CollectedMask & bit) != 0) return false;
            var next = previous.Capture();
            next.Islands[island - 1] = old with { BonusReleased = true, CollectedMask = old.CollectedMask | bit };
            if (ReferenceEquals(Interlocked.CompareExchange(ref current, new FiveIslandVoyage(next), previous), previous))
                return true;
        }
    }

    // 岛状态为不透明值，不模拟衰败、继承、炸弹或回清流程。
    internal FiveIslandVoyage ObserveIsland(Context active, int island, string state, bool objectiveMet)
    {
        CheckIsland(island);
        if (Completed || island != Current)
            throw new InvalidOperationException("Observation is not for the current island");
        var next = Capture();
        var old = At(island);
        next.Islands[island - 1] = old with { ObjectiveMet = old.ObjectiveMet || objectiveMet, State = state };
        return Restore(active, next);
    }

    // 唯一的结算事件：外部明确给出的全战役判定，绝不用单岛目标或访问数量代替。
    internal FiveIslandVoyage Settle(Context active, CampaignVerdict externalVerdict)
    {
        CheckContext(active, data.Owner, data.Progress);
        if (!ReadyToSettle || externalVerdict != CampaignVerdict.Completed)
            throw new InvalidOperationException("No new confirmed campaign completion");
        return new FiveIslandVoyage(data with { Verdict = externalVerdict });
    }
}
