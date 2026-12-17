using KingdomThreeIslands.Campaigns;
using KingdomThreeIslands.Models;
using B = KingdomThreeIslands.Campaigns.PlacementPlanner;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

internal static class CampaignContentTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static string Read(string name)
    {
        if (name == "core") return FiveIslandLayout.Embedded(name);
        using var stream = typeof(CampaignContentTests).Assembly.GetManifestResourceStream($"example.{name}.json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static void Invalid(string name, string json)
    {
        try { _ = new CampaignContent(file => file == name ? json : Read(file)); }
        catch (InvalidDataException) { return; }
        throw new Exception($"Accepted invalid {name}");
    }

    internal static void Run(V start, V.Context owner)
    {
        var example = new CampaignContent(Read);
        Check(example.Rules.Count == 2 && example.Rules.Start == 2 && !example.Rules.Unlocked(1, _ => false)
            && example.Rules.Unlocked(1, n => n == 2) && example.Rules.ValidHistory(new[] { 2, 1 })
            && !example.Rules.ValidHistory(new[] { 1, 2 }) && example.Rules.At(2).Mixed, "two-island rules");
        var tundra = CampaignLayout.Generate(example, 43, 2, _ => null);
        Check(tundra.Points.Single(p => p.Marker == 32).Item.Key == "AuroraElk", "DLC mount");
        var harbor = CampaignLayout.Generate(example, 43, 1, _ => null);
        var registry = new TemplateRegistry();
        int reads = 0;
        registry.Register("building", "core.camp", () => { reads++; return new(-1, 5); });
        registry.Register("artifact", "aurora.prism", () => new(0, 3));
        var states = harbor.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.AwaitingTemplate());
        Check(!registry.TryMeasure(harbor, states, out var none, out var missing) && none.Count == 0 && reads == 0
            && missing is "pier:1" or "hill:1", "missing module before any measurement");
        registry.Register("signal", "aurora.beacon", () => new(-3, 6));
        try { registry.Register("signal", "aurora.beacon", () => null); throw new Exception("Duplicate binding"); }
        catch (ArgumentException) { }
        Check(registry.TryMeasure(harbor, states, out var measured, out _) && reads == 1, "measure repeated template once");
        Check(B.TryPlan(harbor, new(-150, 150), 0, Array.Empty<B.Span>(), measured, out var plan)
            && plan.Length == 5 && plan.Single(p => p.Point.Id == "hill:1").Bounds is var bounds && bounds.Right - bounds.Left == 6,
            "new content kind uses measured width");
        foreach (var placement in plan) states[placement.Point.Id] = new B.Present(placement.Bounds);
        states["pier:1"] = new B.Removed();
        Check(new TemplateRegistry().TryMeasure(harbor, states, out measured, out _) &&
            B.TryPlan(harbor, new(-150, 150), 0, Array.Empty<B.Span>(), measured, out var again) && again.Length == 0,
            "no template requests on return");
        Invalid("harbor", """{"sites":[{"item":"aurora.nope"}]}""");
        Invalid("harbor", """{"sites":[{"item":"core.camp"},{"item":"core.camp"}]}""");
        Invalid("harbor", """{"sites":[{"item":"core.camp","count":2,"count":1}]}""");
        Invalid("harbor", """{"sites":[{"item":"core.camp","marker":2},{"item":"aurora.elk","marker":2}]}""");
        Invalid("harbor", """{"sites":[{"id":"tech","choices":["core.camp","aurora.elk"]}]}""");
        Invalid("campaign", Read("campaign").Replace("\"core\"", "\"../core\""));
        Invalid("rules", Read("rules").Replace("[[2], []]", "[[1], []]"));

        var snapshot = start.Capture();
        Check(V.Restore(owner, snapshot with { ContentDigest = null }).Current == 1, "legacy default v2");
        try { V.Restore(owner, snapshot with { ContentDigest = example.Digest }); throw new Exception("Foreign campaign digest"); }
        catch (ArgumentException) { }
        var dir = Path.Combine(Path.GetTempPath(), "opencode", "ktc-island-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var original = FiveIslandLayout.Embedded("island3");
            File.WriteAllText(Path.Combine(dir, "island3.json"), original.Replace("\"sites\": [", "\"sites\": [{\"item\":\"extras.potion-house\"},"));
            var custom = FiveIslandLayout.Load(dir);
            Check(custom.Digest != snapshot.ContentDigest && custom.Island(3).Any(s => s.Default.Id == "extras.potion-house") &&
                !FiveIslandLayout.Content.Island(3).Any(s => s.Default.Id == "extras.potion-house"), "one-file override, isolated catalog");
            FiveIslandLayout.Configure(dir);
            foreach (var previous in new[] { snapshot, snapshot with { ContentDigest = null } })
            {
                try { V.Restore(owner, previous); throw new Exception("Accepted a different layout after reconfiguration"); }
                catch (ArgumentException) { }
            }
            var active = owner with { RunId = Guid.NewGuid() };
            var game = V.Start(active, 1, snapshot.Progress).Sail(active, 1, 3, true, V.Outcome.Arrived);
            var layout = FiveIslandLayout.Generate(game, 3);
            var potion = layout.Points.Single(p => p.Item.Id == "extras.potion-house");
            var pending = layout.Points.ToDictionary(p => p.Id, _ => (B.Site)new B.AwaitingTemplate());
            var templates = new TemplateRegistry();
            foreach (var item in layout.Points.Select(p => p.Item).Distinct())
                if (item.Kind != "reward") templates.Register(item.Kind, item.Key, () => new B.Pending(-1, item.Width * 2));
            Check(!FiveIslandBackfill.TryPlan(game, active, 3, new(-200, 200), 0, Array.Empty<B.Span>(), pending,
                out var incomplete, templates) && incomplete.Length == 0, "unbound reward blocks first visit");
            Check(V.OpenBonus(ref game, active, 3) == 4, "configured island reward");
            var returned = game.Sail(active, 3, 1, true, V.Outcome.Arrived).Sail(active, 1, 3, true, V.Outcome.Arrived);
            var reloaded = V.Restore(active, returned.Capture());
            Check(reloaded.Capture().ContentDigest == custom.Digest &&
                FiveIslandBackfill.TryPlan(reloaded, active, 3, new(-200, 200), 0, Array.Empty<B.Span>(), pending,
                    out var restored, templates) && restored.Single(p => p.Point.Id == potion.Id).Point == potion &&
                restored.All(p => p.Point.Diamonds == 0), "custom island return skips released rewards before template lookup");
        }
        finally { Directory.Delete(dir, true); }
        Console.WriteLine("PASS: two-island campaign, shared pack, DLC mount, artifact and signal, registry, return, validation and override");
    }
}
