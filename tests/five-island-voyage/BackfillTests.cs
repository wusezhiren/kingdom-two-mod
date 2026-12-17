using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using KingdomThreeIslands.Campaigns;
using Entry = KingdomThreeIslands.Campaigns.SiteInventory.Entry;
using Primary = KingdomThreeIslands.Campaigns.BlockInventory.Primary;
using static KingdomThreeIslands.Models.FiveIslandBackfill;
using Layout = KingdomThreeIslands.Models.FiveIslandLayout;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

internal static class BackfillTests
{
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception($"Backfill: {label}");
    }

    internal static void Run(V start, V.Context owner)
    {
        var frame = new B.Frame(80, 2);
        var ground = new B.Span(-280, 530);
        Check(frame.TryEdges(ground, 400, new(-195, 210), B.EdgeSpace.Level, out var local)
            && local == new B.Span(-180, 200), "ground and width clipping");
        Check(frame.TryEdges(ground, 400, new(-310, 500), B.EdgeSpace.World, out var world)
            && world == local, "edge coordinate conversion");
        Check(!frame.TryEdges(ground, 400, new(-195, 210), B.EdgeSpace.Unknown, out _)
            && !new B.Frame(0, 0).TryEdges(ground, 400, local, B.EdgeSpace.Level, out _), "unknown terrain frame");
        Check(frame.TryEdges(ground, 400, new(-170, 170), B.EdgeSpace.Level, out var narrowed)
            && narrowed == new B.Span(-170, 170), "native edge clipping");
        // 合成场景：左右边界不对称，营地不在原点，障碍重叠且顺序不固定。
        var edges = new B.Span(-183, 217);
        const float center = 12;
        B.Span[] obstacles = { new(39, 54), new(-45, -33), new(48, 61), new(-26, -20) };
        foreach (int second in new[] { 2, 3 })
        {
            var game = start;
            foreach (int island in new[] { 1, second, 5 - second, 4, 5 })
            {
                if (island != 1) game = game.Sail(owner, game.Current, island, true, V.Outcome.Arrived);
                var points = Layout.Generate(game, island).Points;
                var sites = points.ToDictionary(p => p.Id, p => (B.Site)new B.Pending(-1.25f, p.Width * 2.5f));
                Check(TryPlan(game, owner, island, edges, center, obstacles, sites, out var plan)
                    && plan.Length == points.Length, "complete first visit");
                var translated = obstacles.Select(o => new B.Span(80 + (o.Left - center) * 2, 80 + (o.Right - center) * 2));
                Check(TryPlan(game, owner, island, local, 0, translated.Select(frame.ToLocal).ToArray(), sites, out var scaled)
                    && scaled.Select(x => x.Anchor + center).SequenceEqual(plan.Select(x => x.Anchor)), "same anchors after transform");
                Check(TryPlan(game, owner, island, edges, center, obstacles.Reverse().ToArray(), sites, out var replay)
                    && plan.SequenceEqual(replay), "scene enumeration order");
                var occupied = obstacles.ToList();
                foreach (var item in plan)
                {
                    var b = item.Bounds;
                    Check(b.Left == item.Anchor - 1.25f && b.Right - b.Left == item.Point.Width * 2.5f, "anchor");
                    Check(b.Left >= edges.Left + 16 && b.Right <= edges.Right - 16 &&
                        (item.Point.X > 0 ? b.Left >= center + 22 : b.Right <= center - 22), "safe edges");
                    Check(occupied.All(o => b.Left >= o.Right + 0.5f || b.Right <= o.Left - 0.5f), "overlap");
                    occupied.Add(b);
                }
                Check(plan.OrderBy(i => i.Bounds.Left).Select(i => i.Point).SequenceEqual(points), "outer gates");
                var saved = plan.Select(p => new Entry(SiteInventory.Key(owner.RunId, island, p.Point.Id),
                    p.Point.Item.Id, p.Anchor, p.Bounds)).Reverse().ToArray();
                bool Rebuild(V run, Entry[] rows, out B.Placement[] batch) =>
                    TryRebuild(run, owner, island, edges, center, obstacles, sites, rows, out batch);
                Check(Rebuild(game, saved, out var batch) && batch.OrderBy(p => p.Anchor).SequenceEqual(plan.OrderBy(p => p.Anchor)),
                    "whole manifest rebuilt without enumeration order");
                var first = saved[0];
                foreach (var bad in new[] { first with { Key = first.Key + ":other" }, first with { Item = "wrong" },
                    first with { Anchor = first.Anchor + 1 }, first with { Bounds = saved[1].Bounds }, saved[1] })
                    Check(!Rebuild(game, saved.Skip(1).Append(bad).ToArray(), out var partial) && partial.Length == 0,
                        "bad final row must not produce partial batch");
                VerifyRestore(Layout.Generate(game, island), owner.RunId, island, edges, center, obstacles, plan);
                Check(!TryPlan(game, owner, island, new(-183, 51), center, obstacles, sites, out var failed)
                    && failed.Length == 0, "no partial plan on blocked right shore");

                foreach (var item in plan)
                    sites[item.Point.Id] = new B.Present(item.Bounds);
                var target = plan.First(a => a.Point.Id == "core.camp:1");
                sites[target.Point.Id] = new B.Pending(-1.25f, target.Point.Width * 2.5f);
                Check(TryPlan(game, owner, island, edges, center, obstacles, sites, out var repair)
                    && repair.Single() == target, "only restore confirmed missing site");
                sites[target.Point.Id] = new B.Present(target.Bounds);
                var returning = game;
                V.OpenBonus(ref returning, owner, island);
                Check(!TryPlan(returning, owner, island, edges, center, obstacles, sites, out _), "opened chest still present");
                sites["core.chest:1"] = new B.Pending(-1, 2);
                const string left = "core.portal:left:1", right = "core.portal:right:1";
                if (island > 1)
                {
                    sites[left] = new B.Removed();
                    Check(!TryPlan(returning, owner, island, edges, center, obstacles, sites, out _), "missing gate without evidence");
                    returning = returning.RecordPortalDestroyed(owner, island, right).RecordPortalDestroyed(owner, island, left);
                    Check(ReferenceEquals(returning, returning.RecordPortalDestroyed(owner, island, left)) &&
                        !returning.At(island).ObjectiveMet, "duplicate regular portal cannot clear cave");
                    Check(!TryPlan(returning, owner, island, edges, center, obstacles, sites, out _), "destroyed gate still present");
                    sites[right] = new B.AwaitingTemplate();
                }
                var away = island == 1 ? second : 1;
                returning = returning.Sail(owner, island, away, true, V.Outcome.Arrived)
                    .Sail(owner, away, island, true, V.Outcome.Arrived);
                foreach (var bad in new[] { "", "core.camp:1", "core.portal:right:99", right + "/" + left, left + "/" + left })
                {
                    var snapshot = returning.Capture();
                    snapshot.Islands[island - 1] = returning.At(island) with { DestroyedPortals = bad };
                    try { V.Restore(owner, snapshot); throw new Exception("Accepted malformed portal history"); }
                    catch (ArgumentException) { }
                }
                Check(TryPlan(V.Restore(owner, returning.Capture()), owner, island, edges, center, obstacles, sites,
                    out var again) && again.Length == 0, "return after destruction and chest release");
                sites = points.ToDictionary(p => p.Id, p => Retired(returning.At(island), p)
                    ? (B.Site)new B.Removed() : new B.Pending(-1.25f, p.Width * 2.5f));
                var live = saved.Where(r => r.Item != "core.chest" && !r.Key.EndsWith("/" + left) && !r.Key.EndsWith("/" + right)).ToArray();
                Check(Rebuild(returning, live, out var rebuilt) && rebuilt.Length == live.Length &&
                    !Rebuild(returning, saved, out _) && !Rebuild(game, live, out _), "confirmed removals only");
                sites[target.Point.Id] = new B.Pending(0, float.NaN);
                Check(!TryPlan(game, owner, island, edges, center, obstacles, sites, out _), "invalid size");
                sites.Remove(target.Point.Id);
                Check(!TryPlan(game, owner, island, edges, center, obstacles, sites, out _), "unknown site");
            }
        }
        try
        {
            TryPlan(start, owner with { UiSlot = 2 }, 1, edges, center, obstacles,
                new Dictionary<string, B.Site>(), out _);
            throw new Exception("Backfill accepted foreign context");
        }
        catch (ArgumentException) { }
        Console.WriteLine("PASS: synthetic backfill, 2 routes x 5 islands, partial repair and return");
    }

    private static void VerifyRestore(CampaignLayout layout, Guid run, int island, B.Span edges, float center,
        B.Span[] obstacles, B.Placement[] plan)
    {
        var rows = plan.Select(p => new Entry(SiteInventory.Key(run, island, p.Point.Id), p.Point.Item.Id,
            p.Anchor, p.Bounds)).ToArray();
        bool Accept(Entry[] saved, Entry[] observed, params string[] removed)
        {
            bool ok = SiteInventory.TryRestore(layout, run, island, saved, observed, removed.ToHashSet(), edges,
                center, obstacles, out var states);
            Check(states.Count == (ok ? rows.Length : 0), "no partial inventory");
            return ok;
        }
        Check(Accept(rows, rows.Reverse().ToArray()), "restored objects in arbitrary order");
        var chest = rows.Single(r => r.Item == "core.chest");
        var subset = BlockInventory.Select(layout);
        var primaries = rows.Where(r => subset.Points.Any(p => p.Item.Id == r.Item))
            .Select(r => new Primary(r, "fixture/" + r.Item, 0, r.Item == "core.merchant" ? true : null,
                r == chest ? Layout.DiamondBonus(island) : null,
                BlockInventory.HasOffer(r.Item) ? new(3, true, 1) : null,
                r.Item is "core.stone" or "core.iron" ? 2.5f : null)).ToArray();
        bool Valid(Primary[] saved, Primary[] actual, bool opened = false) =>
            BlockInventory.Matches(subset, run, island, opened, saved, actual, edges, center, obstacles);
        Check(Valid(primaries, primaries.Reverse().ToArray()), "primary inventory");
        foreach (var entry in primaries)
        {
            void Reject(Primary bad)
            {
                var wrong = primaries.Select(r => r == entry ? bad : r).ToArray();
                Check(!Valid(wrong, wrong), "invalid or wrong component payload: " + entry.Site.Item);
            }
            if (entry.Payment is { } offer)
            {
                Reject(entry with { Payment = null });
                Reject(entry with { Payment = offer with { Price = -1 } });
                Reject(entry with { Payment = offer with { Currency = 2 } });
                Check(!Valid(primaries, primaries.Select(r => r == entry ? r with { Payment = new(1, false, 0) } : r).ToArray()),
                    "changed currency or price");
            }
            else Reject(entry with { Payment = new(1, false, 0) });
            if (entry.Cooldown.HasValue)
            {
                Reject(entry with { Cooldown = null });
                Reject(entry with { Cooldown = float.PositiveInfinity });
                Reject(entry with { Cooldown = -1 });
            }
            else Reject(entry with { Cooldown = 0 });
        }
        var links = primaries.Select((p, i) => new BlockInventory.Link(p, $"native-{i}")).ToArray();
        var objects = links.Reverse().Select(l => new BlockInventory.ObjectRef(l.NativeId, l.Row.Prefab,
            l.Row.Site.Anchor + l.Row.Offset)).ToArray();
        Check(BlockInventory.TryBind(links, objects, out var bound) && bound.SequenceEqual(primaries.Reverse()),
            "native ID join across reversed order");
        var camps = objects.Where(o => o.Prefab == "fixture/core.camp").ToArray();
        foreach (var bad in new[] { camps[0] with { NativeId = "" }, camps[0] with { NativeId = "foreign" },
            camps[0] with { Prefab = "other" }, camps[1], camps[0] with { X = camps[1].X } })
            Check(!BlockInventory.TryBind(links, objects.Select(o => o == camps[0] ? bad : o).ToArray(), out var partial)
                && partial.Length == 0, "native ID collision, drift or wrong prefab");
        Check(!BlockInventory.TryBind(links.Skip(1).ToArray(), objects, out _) &&
            !BlockInventory.TryBind(links.Select(l => l with { NativeId = "same" }).ToArray(), objects, out _) &&
            !BlockInventory.TryBind(links.Select(l => l with { Row = primaries[0] }).ToArray(), objects, out _),
            "missing or duplicated site links");
        var survivors = primaries.Where(p => p.Site != chest).ToArray();
        Check(Valid(survivors, survivors, true) && !Valid(survivors, survivors) && !Valid(primaries, primaries, true),
            "native chest existence follows voyage");
        var reward = primaries.Single(p => p.Site == chest);
        foreach (var corrupt in new[] { reward with { Gems = reward.Gems + 1 }, reward with { Offset = 1000 },
            reward with { Offset = float.NaN }, reward with { Prefab = "" }, reward with { HasSpawned = false } })
        {
            var invalid = survivors.Append(corrupt).ToArray();
            Check(!Valid(invalid, invalid), "invalid native payload even if copied back");
        }
        Check(!Valid(primaries, survivors.Append(reward with { Prefab = "other" }).ToArray()) &&
              !Valid(primaries, survivors.Append(reward with { Offset = 0.5f }).ToArray()), "changed primary binding");
        if (primaries.Any(r => r.HasSpawned.HasValue))
            Check(!Valid(primaries, primaries.Select(r => r.HasSpawned.HasValue ? r with { HasSpawned = false } : r).ToArray()),
                "merchant state reset");
        var remaining = rows.Where(r => r != chest).ToArray();
        Check(Accept(remaining, remaining, chest.Key) && !Accept(remaining, remaining) &&
            !Accept(remaining, rows, chest.Key) && !Accept(rows, remaining) && !Accept(rows, rows, chest.Key),
            "removed chest needs independent evidence and no surviving object");
        Check(!SiteInventory.TryRestore(layout, run, island, remaining, remaining,
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { chest.Key.ToUpperInvariant() },
            edges, center, obstacles, out _), "exact removed key even with foreign comparer");
        var camp = rows.First(r => r.Item == "core.camp");
        var second = rows.Last(r => r.Item == "core.camp");
        foreach (var invalid in new[] {
            camp with { Key = SiteInventory.Key(Guid.NewGuid(), island, "core.camp:1") },
            camp with { Key = SiteInventory.Key(run, island + 1, "core.camp:1") },
            camp with { Item = "core.merchant" }, second, camp with { Anchor = float.NaN },
            camp with { Bounds = second.Bounds }, camp with { Bounds = obstacles[0] }
        })
        {
            var wrong = rows.Select(row => row == camp ? invalid : row).ToArray();
            Check(!Accept(wrong, wrong) && !Accept(rows, wrong), "foreign, corrupt or conflicting objects");
        }
        Check(!Accept(rows, rows.Select(row => row == camp ? row with { Anchor = row.Anchor + 1 } : row).ToArray()),
            "restored anchor drift");
        Check(!Accept(rows, rows.Select(row => row == camp ? row with { Bounds = row.Bounds with { Right = row.Bounds.Right - .25f } } : row).ToArray()),
            "restored footprint drift");
    }
}
