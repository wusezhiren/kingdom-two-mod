#if TEMPLATE_DRILL_ONLY
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using UnityEngine;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    private void CheckClassicTemplates()
    {
        stage = "template-catalog";
        var game = V.Start(fixtureOwner, 1, new(V.Technology.Wood, fixtureOwner.CursedBaseline));
        var full = FiveIslandLayout.Generate(game, 1);
        // Deliberately test a subset on synthetic terrain, never treat the rest as removed.
        var layout = full with { Points = full.Points.Where(p => p.Item.Id is "core.camp" or "core.merchant" or "core.chest").ToArray() };
        if (layout.Points.Length != 5 || layout.Points.Select(p => p.Item.Id).Distinct().Count() != 3 || Level.isGenerating)
            throw new InvalidDataException();
        var registry = new TemplateRegistry();
        LevelBlockReader.BindClassic(registry, message => log.LogInfo("Template source " + message));
        var states = layout.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.AwaitingTemplate());
        stage = "template-read";
        if (!registry.TryMeasure(layout, states, out var measured, out var missing))
        {
            stage = "template-missing-" + missing;
            throw new InvalidDataException();
        }
        foreach (var point in layout.Points)
        {
            var shape = (B.Pending)measured[point.Id];
            log.LogInfo(FormattableString.Invariant($"Template read id={point.Id} left={shape.LeftOffset} width={shape.Width}"));
        }
        stage = "template-plan";
        var edges = new B.Span(-200, 200);
        B.Span[] occupied = { new(-45, -35), new(32, 45) };
        if (!B.TryPlan(layout, edges, 0, occupied, measured, out var plan) || plan.Length != 5) throw new InvalidDataException();
        var bounds = occupied.ToList();
        foreach (var item in plan)
        {
            var size = (B.Pending)measured[item.Point.Id];
            if (Math.Abs(item.Anchor + size.LeftOffset - item.Bounds.Left) > 0.001f ||
                Math.Abs(item.Bounds.Right - item.Bounds.Left - size.Width) > 0.001f ||
                bounds.Any(b => item.Bounds.Left < b.Right && item.Bounds.Right > b.Left)) throw new InvalidDataException();
            bounds.Add(item.Bounds);
            states[item.Point.Id] = item.Point.Diamonds > 0 ? new B.Removed() : new B.Present(item.Bounds);
        }
        stage = "template-return";
        if (!new TemplateRegistry().TryMeasure(layout, states, out var restored, out _) ||
            !B.TryPlan(layout, edges, 0, occupied, restored, out var repeat) || repeat.Length != 0) throw new InvalidDataException();
        log.LogInfo("Template drill PASS native=3 planned=5 repeat=0 syntheticTerrain=true");
#if BLOCK_RESTORE_DRILL_ONLY && GATE_PUZZLE_DRILL
        CheckGateAndPuzzle(game, edges, occupied);
#endif
#if BLOCK_RESTORE_DRILL_ONLY && (!GATE_PUZZLE_DRILL || PRIVATE_BLOCK_DRILL)
        CheckBlockRestore(game, edges, occupied);
#endif
    }
}
#endif
