using KingdomThreeIslands.Campaigns;

namespace KingdomThreeIslands.Models;

// The legacy discovery flags belong to this campaign, not to the content registry.
internal static class FiveIslandLayout
{
    [Flags]
    internal enum Site { None = 0, Statue = 1, Hermit = 2, SecondHermit = 4, Mount = 8, SecondMount = 16 }

    private static readonly Lazy<CampaignContent> Defaults = new(() => Load(null));
    private static CampaignContent? configured;
    internal static CampaignContent Content => configured ?? Defaults.Value;
    internal static CampaignRules Rules => Content.Rules;
    // Pre-catalog v2 saves have no digest. Never infer their layout from a future DLL's defaults.
    private const string LegacyV2 = "D52021204023543B75A17146D2DD9E929C29D93C278BEE719CBA31D28587C2A2";
    internal static bool Matches(string? digest) => (digest ?? LegacyV2) == Content.Digest;

    internal static string Embedded(string name)
    {
        using var stream = typeof(FiveIslandLayout).Assembly.GetManifestResourceStream($"five-islands.{name}.json")
            ?? throw new InvalidDataException($"Missing content file {name}.json");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static CampaignContent Load(string? directory)
    {
        string Read(string name)
        {
            if (directory == null) return Embedded(name);
            var file = Path.Combine(directory, name + ".json");
            try
            {
                using var input = File.OpenRead(file);
                if (input.Length > 1 << 20) throw new InvalidDataException("Configuration exceeds 1 MiB");
                using var reader = new StreamReader(input, new System.Text.UTF8Encoding(false, true));
                return reader.ReadToEnd();
            }
            catch (FileNotFoundException) { return Embedded(name); }
            catch (DirectoryNotFoundException) { return Embedded(name); }
        }
        var content = new CampaignContent(Read);
        Validate(content);
        return content;
    }

    // Install once at plugin startup. Never hot-swap the catalog during a voyage.
    internal static void Configure(string directory)
    {
        var next = Load(directory);
        if (configured != null && configured.Digest != next.Digest)
            throw new InvalidOperationException("Restart before switching five-island content");
        configured = next;
    }

    internal static void Validate(CampaignContent content)
    {
        var rules = content.Rules;
        if (content.Id != FiveIslandVoyage.ModeId || rules.Count != FiveIslandVoyage.Count || rules.Start != 1)
            throw new InvalidDataException("campaign.json: expected independent five-island campaign");
        // The native menu stores only a contiguous unlocked prefix; both preview routes must work.
        foreach (var second in new[] { 2, 3 })
        {
            var visited = new HashSet<int>();
            foreach (var i in new[] { 1, second, 5 - second, 4, 5 })
            {
                visited.Add(i);
                var rank = visited.Count;
                var facility = rules.At(rank).Facility;
                if (facility != (rank switch { 2 => "core.stone", 4 => "core.iron", _ => null }))
                    throw new InvalidDataException($"Invalid five-island facility at visit {rank}");
                for (int dest = 1; dest <= rules.Count; dest++)
                    if (rules.Unlocked(dest, visited.Contains) != (dest <= (rank < 3 ? 3 : rank == 3 ? 4 : 5)))
                        throw new InvalidDataException($"Incompatible five-island route to {dest}");
                var sites = content.Island(i);
                if (sites.Count(s => s.Diamonds > 0) != 1 || sites.Any(s => (s.Default.Kind == "reward") != (s.Diamonds > 0)) ||
                    sites.Count(s => s.Dynamic) > 1 || sites.Any(s => !s.Dynamic && s.Default.Kind == "tech") ||
                    sites.Any(s => s.Dynamic && s.Options.Any(o => o.Kind != "tech")) ||
                    facility != null && !sites.Any(s => s.Dynamic && s.Options.Any(o => o.Id == facility)))
                    throw new InvalidDataException($"Island {i}: expected a single reward and valid technology slot");
            }
        }
    }

    internal static int DiamondBonus(int island) => Content.Island(island).Single(p => p.Diamonds > 0).Diamonds;
    internal static bool IsSmallPortal(int island, string id) => Content.Island(island).Any(p =>
        p.Id == id && p.Side >= 0 && !p.Dynamic && p.Default is { Id: "core.portal", Kind: "portal" });
    internal static IEnumerable<CampaignContent.Site> Collectibles(int island) => Content.Island(island).Where(p => p.Marker != 0);
    internal static Site Available(int island) => (Site)Collectibles(island).Aggregate(0, (mask, site) => mask | site.Marker);

    internal static CampaignLayout Generate(FiveIslandVoyage game, int island)
    {
        var visit = game.At(island);
        return CampaignLayout.Generate(Content, game.Seed, island, _ => visit.Visited ? Rules.At(visit.FirstVisit).Facility : null);
    }
}
