using B = KingdomThreeIslands.Campaigns.PlacementPlanner;

namespace KingdomThreeIslands.Campaigns;

// Scoped to one scene. Only trusted adapter code supplies readers, never JSON.
internal sealed class TemplateRegistry
{
    private readonly Dictionary<(string Kind, string Key), Func<B.Pending?>> readers = new();

    internal void Register(string kind, string key, Func<B.Pending?> measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        if (!readers.TryAdd((kind, key), measure))
            throw new ArgumentException($"Duplicate template binding: {kind}/{key}");
    }

    internal bool TryMeasure(CampaignLayout layout, IReadOnlyDictionary<string, B.Site> states,
        out IReadOnlyDictionary<string, B.Site> measured, out string? failedSite)
    {
        measured = new Dictionary<string, B.Site>();
        failedSite = null;
        if (states.Count != layout.Points.Length) return false;
        var result = new Dictionary<string, B.Site>(StringComparer.Ordinal);
        foreach (var point in layout.Points)
        {
            failedSite = point.Id;
            if (!states.TryGetValue(point.Id, out var state) || state is null) return false;
            if (state is B.AwaitingTemplate && !readers.ContainsKey((point.Item.Kind, point.Item.Key))) return false;
            result.Add(point.Id, state);
        }
        var cache = new Dictionary<(string, string), B.Pending>();
        foreach (var point in layout.Points)
        {
            if (result[point.Id] is not B.AwaitingTemplate) continue;
            failedSite = point.Id;
            var key = (point.Item.Kind, point.Item.Key);
            if (!cache.TryGetValue(key, out var shape))
            {
                shape = readers[key]();
                if (shape == null || !float.IsFinite(shape.LeftOffset) || !float.IsFinite(shape.Width) || shape.Width <= 0)
                    return false;
                cache.Add(key, shape);
            }
            result[point.Id] = shape;
        }
        measured = result;
        failedSite = null;
        return true;
    }
}
