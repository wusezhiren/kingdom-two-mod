using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

// 只借用隔离原版场景的地面与障碍。十个待排点位全部来自独立的合成战役。
internal static class ProfileIslandPlan
{
    internal static void Check(Level level, LevelWindow.Sample sample, B.Span local, Action<string> note)
    {
        string stage = "capture";
        try
        {
            var survey = ActiveIslandSurvey.Read(level, sample, local);
            var obstacles = survey.Obstacles.Select(o => o.Local).ToArray();
            stage = "layout";
            var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 31, "profile-survey");
            var game = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
            var layout = FiveIslandLayout.Generate(game, 1);
            string[] expected = { "core.camp", "core.camp", "core.camp", "core.merchant", "core.chest",
                "core.griffin", "extras.thor", "extras.ra", "core.stable", "core.archer" };
            if (!layout.Points.Select(p => p.Item.Id).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(expected.OrderBy(x => x, StringComparer.Ordinal)) ||
                layout.Points.Single(p => p.Item.Id == "core.chest").Diamonds != 3) throw new InvalidDataException();

            stage = "templates";
            var registry = new TemplateRegistry();
            LevelBlockReader.BindClassic(registry);
            LevelBlockReader.BindNorse(registry, (_, _) => { });
            LevelBlockReader.BindEgyptian(registry, (_, _) => { });
            var pending = layout.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.AwaitingTemplate());
            if (!registry.TryMeasure(layout, pending, out var measured, out _)) throw new InvalidDataException();

            stage = "stability";
            if (!survey.SameAs(ActiveIslandSurvey.Read(level, sample, local))) throw new InvalidDataException();
            stage = "plan";
            bool Fit(B.Span edges, out B.Placement[] plan) =>
                FiveIslandBackfill.TryPlan(game, owner, 1, edges, survey.Center, obstacles, measured, out plan);
            var edges = local;
            B.Extension gap = default;
            if (!Fit(local, out var plan))
            {
                stage = "hypothetical-plan";
                if (plan.Length != 0 || !B.TryMeasureExtension(layout, local, survey.Center, obstacles, measured, out gap) ||
                    gap == default) throw new InvalidDataException();
                edges = gap.Hypothetical(local);
                if (!Fit(edges, out plan)) throw new InvalidDataException();
            }

            stage = gap == default ? "rebuild" : "hypothetical-rebuild";
            var rows = plan.Reverse().Select(p => new SiteInventory.Entry(SiteInventory.Key(owner.RunId, 1, p.Point.Id),
                p.Point.Item.Id, p.Anchor, p.Bounds)).ToArray();
            if (plan.Length != expected.Length ||
                !FiveIslandBackfill.TryRebuild(game, owner, 1, edges, survey.Center, obstacles, measured, rows, out var rebuilt) ||
                !plan.OrderBy(p => p.Point.Id, StringComparer.Ordinal).SequenceEqual(rebuilt.OrderBy(p => p.Point.Id, StringComparer.Ordinal)))
                throw new InvalidDataException();
            if (gap != default)
            {
                // 同一份记录必须在原边界下被整批拒绝，不能拿估算结果代替实测场景。
                if (FiveIslandBackfill.TryRebuild(game, owner, 1, local, survey.Center, obstacles, measured, rows, out var rejected) ||
                    rejected.Length != 0) throw new InvalidDataException();
                note($"survey blocked stage=capacity measured=10 extraLeft={gap.Left} extraRight={gap.Right} hypothetical=true minimal=true planned=10 rebuilt=10 syntheticVoyage=true readOnly=true");
            }
            else note("survey PASS island=1 measured=10 planned=10 rebuilt=10 syntheticVoyage=true readOnly=true");

            // 只为尚未建立的另一场模拟新档选种子。加长建议仅供独立测试场景使用。
            stage = "start-selection";
            bool fits = B.TryChooseStart(FiveIslandLayout.Content, owner.Seed, local, survey.Center, obstacles,
                measured, out var selected, out var choices, out var attempts, out var required, out var suggested);
            if (!fits)
            {
                if (attempts != B.StartAttemptLimit || choices.Length != 0 || gap == default ||
                    required == default || (long)required.Left + required.Right > (long)gap.Left + gap.Right)
                    throw new InvalidDataException();
                selected = suggested;
                note($"start layout unavailable attempts={attempts} originalBounds=true extraLeft={required.Left} extraRight={required.Right} readOnly=true");
            }
            var fresh = owner with { Seed = selected, RunId = Guid.NewGuid() };
            var run = V.Start(fresh, 1, new(V.Technology.Wood, fresh.CursedBaseline));
            edges = required.Hypothetical(local);
            if (!fits && (FiveIslandBackfill.TryPlan(run, fresh, 1, local, survey.Center, obstacles, measured, out var rejectedPlan) ||
                rejectedPlan.Length != 0 || !FiveIslandBackfill.TryPlan(run, fresh, 1, edges, survey.Center, obstacles, measured, out choices)))
                throw new InvalidDataException();
            var items = choices.Reverse().Select(p => new SiteInventory.Entry(
                SiteInventory.Key(fresh.RunId, 1, p.Point.Id), p.Point.Item.Id, p.Anchor, p.Bounds)).ToArray();
            if (choices.Length != expected.Length || (attempts == 1) != (gap == default) ||
                !survey.SameAs(ActiveIslandSurvey.Read(level, sample, local)) ||
                !FiveIslandBackfill.TryRebuild(run, fresh, 1, edges, survey.Center, obstacles, measured, items, out var restored) ||
                !restored.OrderBy(p => p.Point.Id, StringComparer.Ordinal)
                    .SequenceEqual(choices.OrderBy(p => p.Point.Id, StringComparer.Ordinal))) throw new InvalidDataException();
            note($"start layout PASS attempts={attempts} originalBounds={(fits ? "true" : "false")} planned=10 rebuilt=10 readOnly=true");
#if PRIVATE_BLOCK_DRILL
            ProfileDrill.QueueSurvey(new(run, fresh, edges, survey.Center, obstacles, measured, choices,
                () => survey.SameAs(ActiveIslandSurvey.Read(level, sample, local))));
#endif
        }
        catch (Exception error)
        {
            note($"survey blocked stage={stage} error={error.GetType().Name} readOnly=true");
        }
    }
}
