using System.Security.Cryptography;
using System.Text.Json;
using Layout = KingdomThreeIslands.Models.FiveIslandLayout;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

internal static class LayoutBaseline
{
    // Projection of the pre-catalog v2 layout, including both technology assignments.
    internal static void Verify(V.Context owner, V.Progress progress)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (long seed in Enumerable.Range(-63, 126).Select(i => (long)i).Append(long.MinValue).Append(long.MaxValue))
        foreach (int second in new[] { 2, 3 })
        {
            var context = owner with { Seed = seed };
            var game = V.Start(context, 1, progress);
            foreach (int island in new[] { 1, second, 5 - second, 4, 5 })
            {
                if (island != 1) game = game.Sail(context, game.Current, island, true, V.Outcome.Arrived);
                var map = Layout.Generate(game, island);
                hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new {
                    island, map.Radius, points = map.Points.Select(p => new { label = p.Label, p.X, p.Width, p.Diamonds,
                        mount = p.Item.Kind == "mount" ? p.Item.Key : null, icon = p.Marker }), markers = Layout.Collectibles(island).Select(p => p.Default.Label)
                }));
            }
        }
        if (Convert.ToHexString(hash.GetHashAndReset()) != "8B399A58164964BA16A50A581D2D84694294841206B893A0E8911AD699695722")
            throw new Exception("Default layouts differ from pre-catalog v2");
        Console.WriteLine("PASS: 128 seeds x 2 routes x 5 islands match the pre-catalog baseline");
    }
}
