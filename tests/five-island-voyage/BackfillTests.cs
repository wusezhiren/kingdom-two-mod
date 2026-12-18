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
                var layout = Layout.Generate(game, island);
                var narrow = new B.Span(-23.25f, 51.5f);
                Check(B.TryMeasureExtension(layout, edges, center, obstacles, sites, out var none) && none == default,
                    "sufficient space does not cause enlargement");
                Check(B.TryMeasureExtension(layout, narrow, center, obstacles, sites, out var gap) &&
                    gap.Left > 0 && gap.Right > 0, "separate space deficits for both shores");
                var expanded = gap.Hypothetical(narrow);
                Check(TryPlan(game, owner, island, expanded, center, obstacles, sites, out var complete) &&
                    complete.SequenceEqual(plan) &&
                    !TryPlan(game, owner, island, expanded with { Left = expanded.Left + 1 }, center, obstacles, sites, out _) &&
                    !TryPlan(game, owner, island, expanded with { Right = expanded.Right - 1 }, center, obstacles, sites, out _),
                    "smallest whole-unit extensions preserve the scene layout");
                Check(B.TryMeasureExtension(layout, narrow with { Left = edges.Left }, center, obstacles, sites, out var one) &&
                    one == new B.Extension(0, gap.Right), "do not lengthen the clear shore");
                Check(B.TryMeasureExtension(layout, narrow with { Right = edges.Right }, center, obstacles, sites, out one) &&
                    one == new B.Extension(gap.Left, 0), "left-only deficit");
                Check(TryRebuild(game, owner, island, expanded, center, obstacles, sites, saved, out var recovered) &&
                    complete.OrderBy(p => p.Point.Id, StringComparer.Ordinal).SequenceEqual(
                        recovered.OrderBy(p => p.Point.Id, StringComparer.Ordinal)), "hypothetical extension rebuilds reversed manifest");
                Check(!TryRebuild(game, owner, island, narrow, center, obstacles, sites, saved, out var declined) &&
                    declined.Length == 0 && !TryPlan(game, owner, island, narrow, center, obstacles, sites, out var original) &&
                    original.Length == 0, "actual terrain still rejects extended placements");
                Check(!TryRebuild(game, owner, island, expanded, center, obstacles.Append(plan[0].Bounds).ToArray(), sites,
                    saved, out declined) && declined.Length == 0, "new obstacle invalidates the extension");

                foreach (var item in plan)
                    sites[item.Point.Id] = new B.Present(item.Bounds);
                Check(!B.TryMeasureExtension(layout, narrow, center, obstacles, sites, out _),
                    "never lengthen a restored island");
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
        var starter = Layout.Generate(start, 1);
        VerifyStartChoice(owner);
        var singles = starter with { Points = starter.Points.Where(p => p.X < 0).Take(1).ToArray() };
        var shape = singles.Points.ToDictionary(p => p.Id, p => (B.Site)new B.Pending(-2, 10));
        Check(B.TryMeasureExtension(singles, new(-4, 1), 0, [], shape, out var shortage) &&
            shortage == new B.Extension(44, 0), "44 units on the occupied shore, no extension on the empty side");
        Check(B.TryMeasureExtension(singles, new(-MathF.BitDecrement(4f), 1), 0, [], shape, out shortage) &&
            shortage == new B.Extension(44, 0), "single-precision boundary rounds to the same usable endpoint");
        Check(B.TryMeasureExtension(singles, new(-3.99f, 1), 0, [], shape, out shortage) &&
            shortage == new B.Extension(45, 0), "fractional shortage rounds up");
        Check(!B.TryMeasureExtension(singles, new(-4, 1), 0, [new(-3e9f, -20)], shape, out shortage) &&
            shortage == default, "unrepresentable extension");
        // 树木保护区的边界不是二进制整点。沿左侧向外排布时仍须以锚点逐位还原。
        var fractional = starter.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.Pending(-28, 56));
        B.Span[] tree = [new(-80.6f, -79.4f)];
        var originalEdges = new B.Span(-200, 200);
        Check(B.TryMeasureExtension(starter, originalEdges, 10, tree, fractional, out var lengths),
            "fractional terrain clearance");
        var hypothetical = lengths.Hypothetical(originalEdges);
        Check(TryPlan(start, owner, 1, hypothetical, 10, tree, fractional, out var decimalPlan) &&
            decimalPlan.Any(p => p.Bounds.Left != MathF.Round(p.Bounds.Left)), "fractional anchors retained");
        var reversed = decimalPlan.Reverse().Select(p => new Entry(SiteInventory.Key(owner.RunId, 1, p.Point.Id),
            p.Point.Item.Id, p.Anchor, p.Bounds)).ToArray();
        Check(TryRebuild(start, owner, 1, hypothetical, 10, tree, fractional, reversed, out var exact) &&
            exact.OrderBy(p => p.Anchor).SequenceEqual(decimalPlan.OrderBy(p => p.Anchor)),
            "fractional clearance must survive exact reverse rebuild");
        Console.WriteLine("PASS: synthetic backfill, 2 routes x 5 islands, minimal extensions, reversal, partial repair and return");
    }

    private static void VerifyStartChoice(V.Context owner)
    {
        var content = Layout.Content;
        B.Span[] obstacles = [new(-41, -38), new(53, 61), new(-45, -42)];
        var spacious = new B.Span(-250, 250);
        foreach (long seed in new[] { 31L, long.MaxValue, long.MinValue })
        {
            var initial = CampaignLayout.Generate(content, seed, 1, _ => null);
            // 令首个方案的一件独有物件只能容纳在对岸，重试时模板必须跟随点位 ID。
            var large = initial.Points.First(p => p.Item.Id == "extras.thor");
            var edges = large.X < 0 ? spacious with { Left = -82 } : spacious with { Right = 82 };
            var measured = initial.Points.ToDictionary(p => p.Id,
                p => (B.Site)new B.Pending(-1.25f, p == large ? 76 : 3));
            Check(B.TryPlan(initial, spacious, 0, obstacles, measured, out var baseline) &&
                B.TryChooseStart(content, seed, spacious, 0, obstacles, measured, out var original, out var unchanged, out var count) &&
                original == seed && count == 1 && unchanged.SequenceEqual(baseline), "original valid start unchanged");
            Check(!B.TryPlan(initial, edges, 0, obstacles, measured, out _), "first candidate does not fit");
            Check(B.TryChooseStart(content, seed, edges, 0, obstacles, measured, out var chosen, out var plan, out var attempts) &&
                attempts is > 1 and <= B.StartAttemptLimit && chosen == unchecked(seed + attempts - 1),
                "bounded deterministic retry including signed wraparound");
            for (int i = 0; i < attempts - 1; i++)
                Check(!B.TryPlan(CampaignLayout.Generate(content, unchecked(seed + i), 1, _ => null), edges, 0,
                    obstacles, measured, out _), "never skip an earlier suitable seed");
            Check(B.TryChooseStart(content, seed, edges, 0, obstacles.Reverse().ToArray(),
                measured.Reverse().ToDictionary(k => k.Key, k => k.Value), out var again, out var replay, out var n,
                out var gap, out var suggestion) && gap == default && suggestion == default &&
                again == chosen && n == attempts && replay.SequenceEqual(plan), "enumeration-independent choice");
            var selected = owner with { Seed = chosen };
            var game = V.Start(selected, 1, new(V.Technology.Wood, selected.CursedBaseline));
            Check(TryPlan(game, selected, 1, edges, 0, obstacles, measured, out var fixedPlan) &&
                fixedPlan.SequenceEqual(plan) && plan.Length == initial.Points.Length, "ordinary planning uses selected seed");
            foreach (var p in plan)
            {
                var source = initial.Points.Single(i => i.Id == p.Point.Id);
                var shape = (B.Pending)measured[source.Id];
                Check(source.Item == p.Point.Item && source.Diamonds == p.Point.Diamonds && source.Marker == p.Point.Marker &&
                    p.Anchor + shape.LeftOffset == p.Bounds.Left && p.Bounds.Right - p.Bounds.Left == shape.Width &&
                    p.Bounds.Left >= edges.Left + 16 && p.Bounds.Right <= edges.Right - 16 &&
                    obstacles.All(o => p.Bounds.Left >= o.Right + 0.5f || p.Bounds.Right <= o.Left - 0.5f),
                    "site, template dimensions, clearance and rewards follow each stable key");
            }
            var rows = plan.Reverse().Select(p => new Entry(SiteInventory.Key(selected.RunId, 1, p.Point.Id),
                p.Point.Item.Id, p.Anchor, p.Bounds)).ToArray();
            foreach (int next in new[] { 2, 3 })
            {
                var returned = game.Sail(selected, 1, next, true, V.Outcome.Arrived)
                    .Sail(selected, next, 1, true, V.Outcome.Arrived);
                var reload = V.Restore(selected, returned.Capture());
                Check(reload.Seed == chosen && TryRebuild(reload, selected, 1, edges, 0, obstacles, measured, rows,
                    out var rebuilt) && rebuilt.OrderBy(p => p.Anchor).SequenceEqual(plan.OrderBy(p => p.Anchor)),
                    "selected layout survives either return and reload");
                Check(!TryRebuild(reload, selected, 1, edges, 0, obstacles.Append(plan[0].Bounds).ToArray(), measured,
                    rows, out var rejected) && rejected.Length == 0, "a changed obstacle cannot trigger reroll on reload");
            }
            Check(!B.TryChooseStart(content, seed, new(-22, 22), 0, obstacles, measured, out var failed,
                out var partial, out n) && n == B.StartAttemptLimit && failed == seed && partial.Length == 0,
                "exhaustion returns no partial layout");
            var tight = new B.Span(-22, 22);
            Check(!B.TryChooseStart(content, seed, tight, 0, obstacles, measured, out failed, out partial, out n,
                out gap, out suggestion) && gap != default && n == B.StartAttemptLimit && failed == seed &&
                partial.Length == 0, "capacity advice is never an actual placement");
            // 独立按充足地形上的占地两端计算所需整数缺口，不复用估算函数。
            var scores = Enumerable.Range(0, B.StartAttemptLimit).Select(index =>
            {
                long id = unchecked(seed + index);
                var candidate = CampaignLayout.Generate(content, id, 1, _ => null);
                Check(B.TryPlan(candidate, spacious, 0, obstacles, measured, out var batch), "reference geometry");
                int left = (int)Math.Ceiling(tight.Left - batch.Min(b => b.Bounds.Left) + 16);
                int right = (int)Math.Ceiling(batch.Max(b => b.Bounds.Right) - tight.Right + 16);
                return (id, gap: new B.Extension(left, right), cost: left + right);
            }).ToArray();
            var best = scores.First(s => s.cost == scores.Min(x => x.cost));
            Check(scores.Count(s => s.cost == best.cost) > 1 && scores.Any(s => s.cost > best.cost) &&
                suggestion == best.id && gap == best.gap, "minimal total, earliest seed wins tied costs");
            Check(B.TryChooseStart(content, suggestion, gap.Hypothetical(tight), 0, obstacles, measured, out var retested,
                out var retry, out n, out var spare, out var unused) && n == 1 && retested == suggestion &&
                retry.Length == initial.Points.Length && spare == default && unused == default,
                "suggested seed fits exactly after hypothetical enlargement");
            var advised = CampaignLayout.Generate(content, suggestion, 1, _ => null);
            Check(!B.TryPlan(advised, tight, 0, obstacles, measured, out _) &&
                !B.TryPlan(advised, (gap with { Left = gap.Left - 1 }).Hypothetical(tight), 0, obstacles, measured, out _) &&
                !B.TryPlan(advised, (gap with { Right = gap.Right - 1 }).Hypothetical(tight), 0, obstacles, measured, out _),
                "advice requires both extensions and does not fit original terrain");
            Check(!B.TryChooseStart(content, seed, tight, 0, [new(-3e9f, -20)], measured, out _, out partial, out _,
                out gap, out suggestion) && gap == default && suggestion == default && partial.Length == 0,
                "no advice when extension exceeds representable range");
            void Reject(Dictionary<string, B.Site> bad) =>
                Check(!B.TryChooseStart(content, seed, spacious, 0, obstacles, bad, out var same, out var empty, out var tried,
                    out var invalidGap, out var invalidSeed) && invalidGap == default && invalidSeed == default &&
                    same == seed && empty.Length == 0 && tried == 0, "invalid measurement or existing island has no advice");
            foreach (var invalid in new B.Site[] { new B.Removed(), new B.Present(new(32, 35)), new B.AwaitingTemplate(),
                new B.Pending(0, float.NaN), new B.Pending(-1.25f, 2) })
                Reject(new(measured) { ["core.camp:1"] = invalid });
            var wrongKey = new Dictionary<string, B.Site>(measured, StringComparer.OrdinalIgnoreCase);
            wrongKey.Remove("core.camp:1");
            Reject(wrongKey);
            wrongKey.Add("CORE.CAMP:1", measured["core.camp:1"]);
            Reject(wrongKey);
        }
        Console.WriteLine("PASS: new start, bounded seeds, minimal expansion with stable ties, exact templates and return routes");
    }

    private static void VerifyRestore(CampaignLayout layout, Guid run, int island, B.Span edges, float center,
        B.Span[] obstacles, B.Placement[] plan)
    {
        var rows = plan.Select(p => new Entry(SiteInventory.Key(run, island, p.Point.Id), p.Point.Item.Id,
            p.Anchor, p.Bounds)).ToArray();
        if (island == 5) VerifyGateAndPuzzleIds(rows);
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
                r.Item is "core.stone" or "core.iron" ? 2.5f : null,
                r.Item == "extras.cerberus" ? new(1, 2, 0, 0) : null)).ToArray();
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
            if (entry.Puzzle is { } puzzle)
            {
                Reject(entry with { Puzzle = null });
                foreach (var mask in new[] { -1, 7, 8 }) Reject(entry with { Puzzle = puzzle with { AcquiredMask = mask } });
                Reject(entry with { Puzzle = puzzle with { Attempts = -1 } });
                Reject(entry with { Puzzle = puzzle with { Spawned = -1 } });
                Check(!Valid(primaries, primaries.Select(r => r == entry ? r with { Puzzle = puzzle with { AcquiredMask = 2 } } : r).ToArray()),
                    "swapped Cerberus pillar order");
            }
            else Reject(entry with { Puzzle = new(1, 2, 0, 0) });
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

    // 只检验合成记录的关联，不把未实测的组件行为记为通过。
    private static void VerifyGateAndPuzzleIds(Entry[] rows)
    {
        var links = rows.Where(row => row.Item is "core.portal" or "extras.cerberus")
            .Select((row, i) => new BlockInventory.Link(
                new Primary(row, "fixture/" + row.Item, 0.5f, null, null), "native-" + i)).ToArray();
        Check(links.Length == 7 && links.Count(link => link.Row.Site.Item == "core.portal") == 6,
            "six gates and one Cerberus");
        static BlockInventory.ObjectRef Ref(BlockInventory.Link link) =>
            new(link.NativeId, link.Row.Prefab, link.Row.Site.Anchor + link.Row.Offset);
        var objects = links.Reverse().Select(Ref).ToArray();
        Check(BlockInventory.TryBind(links, objects, out var result) &&
            result.SequenceEqual(links.Reverse().Select(l => l.Row)), "gate IDs in reverse order");
        var gates = links.Where(link => link.Row.Site.Item == "core.portal").ToArray();
        var exchanged = links.Select(l => l == gates[0] ? l with { NativeId = gates[1].NativeId } :
            l == gates[1] ? l with { NativeId = gates[0].NativeId } : l).ToArray();
        Check(!BlockInventory.TryBind(exchanged, objects, out var partial) && partial.Length == 0,
            "swapped IDs with identical gate prefabs");
        foreach (var link in links)
        {
            var row = link.Row;
            var site = row.Site;
            foreach (var bad in new[] { row with { Offset = 1000 }, row with { Site = site with { Item = "" } },
                row with { Site = site with { Bounds = new(float.NaN, site.Bounds.Right) } },
                row with { Site = site with { Bounds = new(site.Bounds.Right, site.Bounds.Left) } } })
            {
                var wrong = links.Select(l => l == link ? l with { Row = bad } : l).ToArray();
                Check(!BlockInventory.TryBind(wrong, wrong.Select(Ref).ToArray(), out var batch) && batch.Length == 0,
                    "invalid gate or puzzle geometry mirrored in native records");
            }
        }
    }
}
