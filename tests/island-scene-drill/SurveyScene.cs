#if PRIVATE_BLOCK_DRILL
using KingdomThreeIslands.Adapters;
using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    internal sealed record SurveyCase(V Run, V.Context Owner, B.Span Limits, float Center, B.Span[] Obstacles,
        IReadOnlyDictionary<string, B.Site> Measured, B.Placement[] Expected, Func<bool> Unchanged);

    // Only the copied spans enter the planner. Never change the current scene or borrow its Level for staging.
    internal bool TickSurvey(SurveyCase test, Action<string> note)
    {
        try
        {
            if (unloading != null)
            {
                if (!Released()) return false;
                stage = "release";
                if (SceneManager.GetActiveScene().handle != menu.handle || !test.Unchanged())
                    throw new InvalidDataException();
                note("isolated scene PASS staged=10 rebuilt=10 inactive=true released=true sourceStable=true");
                return true;
            }
            if (!test.Unchanged()) throw new InvalidDataException();
            int left = checked((int)MathF.Floor(test.Limits.Left)), right = checked((int)MathF.Ceiling(test.Limits.Right));
            if (stage == "start")
            {
                Create(left, right);
                return false;
            }
            if (frame == Time.frameCount) return false;
            CheckScene();
            stage = "terrain";
            if (!LevelTerrainReader.TryRead(level!, scene.handle, B.EdgeSpace.Level, out var edges) ||
                edges != new B.Span(left, right)) throw new InvalidDataException();
            if (blocks.Count == 0)
            {
                stage = "templates";
                var registry = new TemplateRegistry();
                var sources = new Dictionary<string, GameObject>();
                LevelBlockReader.BindClassic(registry, onMeasured: sources.Add);
                LevelBlockReader.BindNorse(registry, sources.Add);
                LevelBlockReader.BindEgyptian(registry, sources.Add);
                var layout = FiveIslandLayout.Generate(test.Run, 1);
                var pending = layout.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.AwaitingTemplate());
                if (!registry.TryMeasure(layout, pending, out var measured, out _) || measured.Count != 10 ||
                    measured.Any(pair => test.Measured[pair.Key] != pair.Value)) throw new InvalidDataException();
                stage = "plan";
                if (!FiveIslandBackfill.TryPlan(test.Run, test.Owner, 1, edges, test.Center, test.Obstacles,
                    measured, out var plan) || !plan.SequenceEqual(test.Expected)) throw new InvalidDataException();
                stage = "stage-blocks";
                blocks = IslandBlockStage.Create(level!.transform, scene.handle, plan, sources);
                if (blocks.Count != 10 || level.transform.childCount != 10) throw new InvalidDataException();
                frame = Time.frameCount;
                return false;
            }
            stage = "readback";
            var rows = new List<SiteInventory.Entry>();
            foreach (var item in test.Expected.Reverse())
            {
                var point = item.Point;
                var block = blocks[point.Id];
                var child = PrimaryBlockReader.Target(block, point.Item.Id);
                var shape = LevelBlockReader.ReadGeometry(block, level!.transform) ?? throw new InvalidDataException();
                var bounds = new B.Span(shape.LeftOffset, shape.LeftOffset + shape.Width);
                if (block.activeInHierarchy || child.gameObject.activeInHierarchy || block.scene.handle != scene.handle ||
                    block.transform.parent != level.transform || bounds != item.Bounds ||
                    point.Diamonds > 0 && child.GetComponent<Chest>().currencyAmount != point.Diamonds)
                    throw new InvalidDataException();
                rows.Add(new(SiteInventory.Key(test.Owner.RunId, 1, point.Id), point.Item.Id,
                    block.transform.localPosition.x, bounds));
            }
            stage = "rebuild";
            if (!FiveIslandBackfill.TryRebuild(test.Run, test.Owner, 1, edges, test.Center, test.Obstacles,
                test.Measured, rows, out var rebuilt) || !rebuilt.OrderBy(p => p.Point.Id, StringComparer.Ordinal)
                .SequenceEqual(test.Expected.OrderBy(p => p.Point.Id, StringComparer.Ordinal))) throw new InvalidDataException();
            Unload();
            if (unloading == null) throw new InvalidOperationException();
            return false;
        }
        catch (Exception error)
        {
            Fail(error);
            throw;
        }
    }
}
#endif
