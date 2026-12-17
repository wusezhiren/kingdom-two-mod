using KingdomThreeIslands.Models;
using Command = KingdomThreeIslands.Models.FiveIslandControls.Action;
using Budget = KingdomThreeIslands.Models.FiveIslandWaveBudget;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Presenters;

// 诊断入口每次 F8 前进一站，不派发原生航行或保存。
internal sealed class FiveIslandRoutePreview
{
    private static readonly int[][] Routes = { new[] { 1, 3, 1, 2, 4, 1, 5 }, new[] { 1, 2, 3, 4, 5, 1, 5 } };
    private readonly V.Context owner;
    private readonly string confirmKey;
    internal string DifficultyName { get; }
    internal int Current => game.Current;
    private int route, step;
    internal int Destination { get; private set; }
    internal bool Manual => Destination != 0;
    internal string Selection => Destination switch
    {
        0 => "选岛演示 · 金色为已点亮或解锁",
        4 when !game.CanSail(4) && game.Current != 4 => "4 岛锁定：先登过 1、2、3 岛",
        5 when !game.CanSail(5) && game.Current != 5 => "5 岛锁定：先登上 4 岛",
        _ when Destination == game.Current => $"当前在 {Destination} 岛 · 左右选择目的地",
        _ => $"{Destination} 岛 · {(game.At(Destination).Visited ? "返航" : "首访")} · {confirmKey} / LT 确认"
    };
    private V game;
#if ISLAND_SCENE_DRILL
    internal V Voyage => game;
    internal V.Context Owner => owner;
#endif
    internal string[] Lines { get; private set; } = Array.Empty<string>();
    internal sealed record Marker(string Name, bool Lit);
    internal sealed record MapRow(string Title, bool Current, bool CanSail, bool Torch, bool Lighthouse,
        string LighthouseLabel, Marker[] Markers);
    internal MapRow[] Map { get; private set; } = Array.Empty<MapRow>();

    internal static MapRow[] Project(V voyage) => Enumerable.Range(1, V.Count).Select(n =>
    {
        var island = voyage.At(n);
        bool here = voyage.Current == n;
        var status = here ? "当前" : n > voyage.FurthestUnlocked ? "锁定" : island.Visited ? "返航" : "可选";
        var markers = FiveIslandLayout.Collectibles(n).Select(p =>
            new Marker(p.Default.Label, ((int)island.Unlocked & p.Marker) != 0)).ToArray();
        string tower = island.AwaitingLighthouse ? "待确认" : island.LighthouseTech switch
        {
            V.LighthouseTier.Wood => "木灯塔", V.LighthouseTier.Stone => "石灯塔",
            V.LighthouseTier.Iron => "铁灯塔", _ => "灯塔"
        };
        if (island.AwaySince.HasValue && island.Lighthouse) tower += "?";
        return new MapRow($"{n} 岛 · {status}", here, voyage.CanSail(n), island.Visited,
            island.Lighthouse && !island.AwaitingLighthouse, tower, markers);
    }).ToArray();

    internal FiveIslandRoutePreview(long seed, int? menuDifficulty = null)
    {
        DifficultyName = menuDifficulty switch { 0 => "和平", 1 => "容易", null or 2 => "正常", 3 => "艰难", 4 => "诅咒",
            _ => throw new ArgumentOutOfRangeException(nameof(menuDifficulty)) };
        confirmKey = menuDifficulty.HasValue ? "空格" : "F8";
        owner = new(V.ModeId, Guid.NewGuid(), 1, seed, $"preview-{menuDifficulty ?? 2}");
        game = Begin();
        Render();
    }

    private V Begin() => V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));

    internal void Navigate(Command command)
    {
        if (command is Command.Monarch or Command.Artifact)
        {
            int cursor = Manual ? Destination : game.Current;
            int delta = command == Command.Monarch ? -1 : 1;
            Destination = (cursor - 1 + delta + V.Count) % V.Count + 1;
            Lines[0] = $"手动试航 · 已登岛 {game.VisitedCount} / {V.Count}";
            return;
        }
        if (command != Command.Mount || !Manual || !game.CanSail(Destination)) return;
        game = game.Sail(owner, game.Current, Destination, true, V.Outcome.Arrived);
        Render();
    }

    internal void Next()
    {
        if (Manual)
        {
            // 手动试航与固定演示互不串进度。回到同一地图种子下的演示起点。
            Destination = step = 0;
            game = Begin();
            Render();
            return;
        }
        if (++step == Routes[route].Length)
        {
            route = 1 - route;
            step = 0;
            game = Begin();
        }
        else
        {
            // 仅演示：离开二岛时模拟已解锁猫车，第二条路线同时演示灯塔。
            if (game.Current == 2) game = game.ObserveMap(owner, 2, FiveIslandLayout.Available(2) & FiveIslandLayout.Site.Mount)
                .ObserveLighthouse(owner, 2, route == 1 ? V.LighthouseTier.Wood : V.LighthouseTier.None);
            game = game.Sail(owner, game.Current, Routes[route][step], true, V.Outcome.Arrived);
        }
        Render();
    }

    private void Render()
    {
        Map = Project(game);
        var visit = game.At(game.Current);
        var layout = FiveIslandLayout.Generate(game, game.Current);
        var tech = visit.Facility switch { V.Technology.Stone => "石器点", V.Technology.Iron => "铁器点", _ => "无科技点" };
        var chest = layout.Points.Single(p => p.Diamonds > 0);
        var sample = Budget.Calculate(game, new(owner, game.Current, Budget.Window.Night, 0, 12, 8));
        Lines = new[] {
            Manual ? $"手动试航 · 已登岛 {game.VisitedCount} / {V.Count}" : $"路线 {route + 1}：{string.Join(" → ", Routes[route].Take(step + 1))}",
            $"{game.Current} 号岛 · {tech} · 开放至 {game.FurthestUnlocked} 岛",
            $"普通怪 {visit.OrdinaryPercent}% · {(visit.Mixed ? "混编" : "不混编")} · 宝箱 {chest.X:+0;-0} 格",
            "坐骑：" + string.Join("、", layout.Points.Where(p => p.Item.Kind == "mount").Select(p => $"{p.Label} {p.X:+0;-0}")),
            $"示例：左12→{sample.Left}  右8→{sample.Right}  合计20→{sample.Total}"
        };
    }
}
