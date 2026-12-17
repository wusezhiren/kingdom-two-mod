using System.Security.Cryptography;
using System.Text.Json;
using KingdomThreeIslands.Models;
using Native = KingdomThreeIslands.Models.FiveIslandNativeProgress;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

internal static class NativeProgressTests
{
    internal static void Run()
    {
        for (int d = 0; d < 5; d++)
        foreach (int second in new[] { 2, 3 })
        {
            var owner = new V.Context(V.ModeId, Guid.NewGuid(), 1, 27, "fixture");
            var id = new FiveIslandResumeIdentity.Identity(owner, d, 0, "fixture", 0, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var voyage = V.Start(owner, 1, new(V.Technology.Wood, owner.CursedBaseline));
            CheckTimedReturns(voyage, id, second);
            var firstVisits = new List<int>();
            foreach (int island in new[] { 1, second, 1, 5 - second, 4, 5, 1, 5 })
            {
                if (island != voyage.Current) voyage = voyage.Sail(owner, voyage.Current, island, true, V.Outcome.Arrived);
                if (!firstVisits.Contains(island - 1)) firstVisits.Add(island - 1);
                if (island == second) voyage = voyage.RecordPurchase(owner, V.Technology.Stone);
                if (island == 4) voyage = voyage.RecordPurchase(owner, V.Technology.Iron);
                if (island == 5) voyage = voyage.ObserveIsland(owner, 5, "secured", true);
                var place = new Native.Location(1, 0, 0, d, island - 1, V.Count);
                var text = Native.Encode(place, id, voyage);
                var digest = SHA256.HashData(FiveIslandProgressDocument.Encode(id, voyage));
                var read = Native.Restore(place, id, text, digest);
                if (read == null || read.Current != island || read.VisitedCount != voyage.VisitedCount ||
                    Native.Restore(place, id with { OperationId = Guid.NewGuid() }, text, digest) != null ||
                    Native.Restore(place, id with { Generation = Guid.NewGuid() }, text, digest) != null ||
                    Native.Restore(place, id, text + " ", digest) != null || Native.Restore(place, id, text[..^1], digest) != null ||
                    Native.Restore(place, id, text, new byte[32]) != null) throw new InvalidDataException();
                var menu = Native.Project(read);
                CheckWorlds(place, id, text, digest, menu);
                var records = new Native.IslandRecord?[firstVisits.Max() + 1];
                foreach (var land in firstVisits) records[land] = new(land, land * .5);
                bool Valid(double days = 51) => Native.MatchesEmbedded(read, days, place.Land, records);
                if (!Valid() || Valid(0) || Valid(double.NaN) || Valid(double.PositiveInfinity) ||
                    Native.MatchesEmbedded(read, 51, place.Land, Array.Empty<Native.IslandRecord?>()) ||
                    Native.MatchesEmbedded(read, 51, place.Land, new Native.IslandRecord?[6])) throw new InvalidDataException();
                foreach (int land in firstVisits)
                {
                    if (land != place.Land && Native.MatchesEmbedded(read, 51, land, records)) throw new InvalidDataException();
                    var saved = records[land];
                    foreach (var bad in new Native.IslandRecord?[] { null, new((land + 1) % V.Count, 1),
                        new(land, -1), new(land, double.NaN), new(land, double.PositiveInfinity) })
                    {
                        records[land] = bad;
                        if (Valid()) throw new InvalidDataException();
                    }
                    records[land] = saved;
                }
                if (firstVisits.SequenceEqual(new[] { 0, 2 }))
                {
                    records[1] = new(1, 1);
                    if (Valid()) throw new InvalidDataException();
                }
                if (!menu.Visited.SequenceEqual(firstVisits) || menu.FurthestLand != (firstVisits.Count switch { < 3 => 2, 3 => 3, _ => 4 }) ||
                    menu.Purchased != (firstVisits.Count switch { 1 => V.Technology.Wood, < 4 => V.Technology.Stone, _ => V.Technology.Iron }) ||
                    !menu.Secured.SequenceEqual(new[] { false, false, false, false, firstVisits.Count == 5 })) throw new InvalidDataException();
                foreach (var bad in new[] { place with { UiSlot = 2 }, place with { NativeSlot = 1 },
                    place with { Challenge = 1 }, place with { Difficulty = (d + 1) % 5 },
                    place with { Land = island % 5 }, place with { IslandCount = 3 } })
                {
                    if (Native.Restore(bad, id, text, digest) != null) throw new InvalidDataException();
                    try { Native.Encode(bad, id, voyage); }
                    catch (InvalidDataException) { continue; }
                    throw new InvalidDataException();
                }
            }
        }
        Console.WriteLine("PASS timed returns: both routes x 5 difficulties, day 10 to 30, fractional and same-day, native clocks and reload");
        Console.WriteLine("PASS native progress: 5 difficulties, 2 routes, 80 stops, embedded island consistency, world payloads, header-only and partial worlds, menu fields, wrong slot, generation, request, difficulty, land, count, challenge and corrupt payload");
    }

    private static void CheckTimedReturns(V game, FiveIslandResumeIdentity.Identity id, int second)
    {
        var owner = id.Owner;
        void Cross(int to, double leave, double arrive, double? expected)
        {
            game = game.SailAt(owner, game.Current, to, true, V.Outcome.Arrived, leave, arrive, out var span);
            if (span?.DaysAway != expected || span is { } s && (s.Island != to || s.ArrivalDay != arrive))
                throw new InvalidDataException("Incorrect return interval");
            var place = new Native.Location(1, 0, 0, id.Difficulty, to - 1, V.Count);
            var digest = SHA256.HashData(FiveIslandProgressDocument.Encode(id, game));
            game = Native.Restore(place, id, Native.Encode(place, id, game), digest) ?? throw new InvalidDataException();
            if (game.ArrivalDay != arrive || game.At(to).AwaySince != null) throw new InvalidDataException();
        }
        game = game.ObserveLighthouse(owner, 1, V.LighthouseTier.Wood);
        Cross(second, 10, 10.25, null);
        var rows = new Native.IslandRecord?[second];
        rows[0] = new(0, 8, 10);
        rows[second - 1] = new(second - 1, 0);
        if (!Native.MatchesEmbedded(game, 10.25, second - 1, rows) || Native.MatchesEmbedded(game, 10, second - 1, rows))
            throw new InvalidDataException("Campaign clock drift");
        foreach (double? day in new double?[] { null, 0, 8, 10.25, double.NaN })
        {
            rows[0] = new(0, 8, day);
            if (Native.MatchesEmbedded(game, 10.25, second - 1, rows)) throw new InvalidDataException("Wrong departure day");
        }
        Cross(5 - second, 12.75, 13, null);
        Cross(1, 29.5, 30, 20);
        if (game.At(1) is not { LighthouseTech: V.LighthouseTier.Wood, AwaitingLighthouse: true })
            throw new InvalidDataException("Return lost last known lighthouse");
        game = game.ObserveLighthouse(owner, 1, V.LighthouseTier.None);
        Cross(second, 31, 31, 18.25);
        if (game.At(1) is not { Lighthouse: false, LighthouseTech: V.LighthouseTier.None, AwaitingLighthouse: false })
            throw new InvalidDataException("Destroyed lighthouse restored");
        Cross(1, 31, 31, 0);
        Cross(4, 40, 40, null);
        Cross(5, 50, 51, null);
        Cross(1, 99, 100, 60);
    }

    private static void CheckWorlds(Native.Location place, FiveIslandResumeIdentity.Identity id, string text,
        byte[] digest, Native.MenuProgress menu)
    {
        var islands = new object?[menu.Visited.Max() + 1];
        object Island(int land, int[] revisions, object[] objects) => new { land, playTimeDays = 0, savedWithRevisions = revisions, objects };
        object[] Objects(string? data) => new object[] { new { name = "scene", componentData2 = new[] { new { name = "test", type = "state", data } } } };
        object Header(int land) => Island(land, Array.Empty<int>(), Array.Empty<object>());
        byte[] Document(int slot = 0, int challenge = 0, int? tech = null) => JsonSerializer.SerializeToUtf8Bytes(new {
            _currentCampaign = slot, _currentChallenge = challenge,
            campaigns = new object[] { new { currentLand = place.Land, maxIslands = V.Count, difficultyLevel = place.Difficulty,
                challengeId = 0, customChallengeSettingsString = text, playTimeDays = 51, _islands = islands,
                furthestUnlockedLand = menu.FurthestLand, furthestUnlockedTech = tech ?? (int)menu.Purchased + 1,
                visitedIslands = menu.Visited, securedIslands = menu.Secured
            } }.Concat(Enumerable.Repeat<object?>(null, 9)) });
        void Expect(Native.EmbeddedState state)
        {
            if (Native.InspectEmbedded(Document(), id, digest) != state) throw new InvalidDataException($"Expected {state}");
        }
        foreach (var land in menu.Visited) islands[land] = Header(land);
        Expect(Native.EmbeddedState.HeadersOnly);
        foreach (var land in menu.Visited) islands[land] = Island(land, new[] { 35 }, Objects("{}"));
        Expect(Native.EmbeddedState.WorldData);
        if (islands.Length == 3 && islands[1] == null)
        {
            var empty = new { land = 0, playTimeDays = 0, lastPlayedTimeDays = 0, _islandTimePlayed = 0,
                biome = 0, lastPlayedReign = -1, repopGrassHack = false, _levelEdges = new { min = 0, max = 0 },
                savedWithRevisions = Array.Empty<int>(), objects = Array.Empty<object>() };
            islands[1] = empty;
            Expect(Native.EmbeddedState.WorldData);
            foreach (var invalid in new[] { empty with { land = 1 }, empty with { lastPlayedReign = 0 },
                empty with { savedWithRevisions = new[] { 1 } }, empty with { objects = Objects("{}") }, empty with { playTimeDays = 1 } })
            {
                islands[1] = invalid;
                Expect(Native.EmbeddedState.Invalid);
            }
            islands[1] = null;
        }
        if (Native.InspectEmbedded(Document(1), id, digest) != Native.EmbeddedState.Invalid ||
            Native.InspectEmbedded(Document(tech: (int)menu.Purchased), id, digest) != Native.EmbeddedState.Invalid ||
            Native.InspectEmbedded(Document(0, 1), id, digest) != Native.EmbeddedState.Invalid ||
            Native.InspectEmbedded(Document(), id, new byte[32]) != Native.EmbeddedState.Invalid ||
            Native.InspectEmbedded(Document(), id with { Generation = Guid.NewGuid() }, digest) != Native.EmbeddedState.Invalid)
            throw new InvalidDataException();
        foreach (var land in menu.Visited)
        {
            var saved = islands[land];
            if (menu.Visited.Length > 1)
            {
                islands[land] = Header(land);
                Expect(Native.EmbeddedState.Invalid);
            }
            foreach (var broken in new object?[] { null, new { land, playTimeDays = 1 },
                Island(land, Array.Empty<int>(), Objects("{}")), Island(land, new[] { -1 }, Objects("{}")),
                Island(land, new[] { 1 }, Array.Empty<object>()), Island(land, new[] { 1 }, Objects(null)),
                Island(land, new[] { 1 }, Objects("")), Island(land, new[] { 1 }, Objects("{}").Append(new { }).ToArray()) })
            {
                islands[land] = broken;
                Expect(Native.EmbeddedState.Invalid);
            }
            islands[land] = saved;
        }
    }
}
