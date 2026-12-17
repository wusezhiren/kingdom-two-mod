using System.Security.Cryptography;
using System.Text.Json;
using J = System.Text.Json.JsonElement;

namespace KingdomThreeIslands.Campaigns;

// Immutable compiled data. Neither the source of the JSON nor the binding to game types is a rule.
internal sealed class CampaignContent
{
    internal sealed record Item(string Id, string Kind, string Key, string Label, int Width);
    internal sealed record Site(string Id, IReadOnlyList<Item> Options, int Side, string Suffix, int Marker, int Diamonds)
    {
        internal bool Dynamic => Options.Count > 1;
        internal Item Default => Options[0];
    }

    internal string Id { get; }
    internal string Digest { get; }
    internal CampaignRules Rules { get; }
    private readonly IReadOnlyList<Site>[] islands;
    internal IReadOnlyList<Site> Island(int number) => islands[number - 1];

    internal CampaignContent(Func<string, string> read)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        T Parse<T>(string file, Func<J, T> parse)
        {
            if (!Token(file) || !files.Add(file) || files.Count > 128)
                throw new InvalidDataException($"Invalid or duplicate file: {file}");
            try
            {
                using var doc = JsonDocument.Parse(read(file));
                hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { file, data = doc.RootElement }));
                return parse(doc.RootElement);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or
                KeyNotFoundException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                throw new InvalidDataException($"{file}.json: {ex.Message}", ex);
            }
        }

        var manifest = Parse("campaign", root => {
            Fields(root, "schema", "id", "packs", "islands", "rules");
            if (root.GetProperty("schema").GetInt32() != 1) throw new InvalidDataException("Unknown schema");
            return (Id: Text(root, "id"), Packs: Strings(root, "packs"), Islands: Strings(root, "islands"), Rules: Text(root, "rules"));
        });
        Id = manifest.Id;
        var items = new Dictionary<string, Item>(StringComparer.Ordinal);
        foreach (var pack in manifest.Packs)
        {
            foreach (var item in Parse(pack, root => ReadItems(pack, root)))
                if (!items.TryAdd(item.Id, item)) throw new InvalidDataException($"Duplicate item {item.Id}");
        }
        Item Lookup(string id) => items.TryGetValue(id, out var item) ? item : throw new InvalidDataException($"Unknown item {id}");
        Rules = Parse(manifest.Rules, root => {
            Fields(root, "start", "requires", "visits");
            var requires = root.GetProperty("requires").EnumerateArray().Select(row =>
                row.EnumerateArray().Select(n => n.GetInt32()).ToArray()).ToArray();
            var visits = root.GetProperty("visits").EnumerateArray().Select(v => {
                Fields(v, "percent", "mixed", "facility");
                var percent = v.GetProperty("percent").GetInt32();
                if (percent is < 100 or > 200) throw new InvalidDataException("Expected percent 100..200");
                return new CampaignRules.Visit(percent, v.TryGetProperty("mixed", out var m) && m.GetBoolean(),
                    v.TryGetProperty("facility", out _) ? Lookup(Text(v, "facility")).Id : null);
            }).ToArray();
            if (visits.Length != manifest.Islands.Length) throw new InvalidDataException("Expected one visit per island");
            return new CampaignRules(root.GetProperty("start").GetInt32(), requires, visits);
        });
        islands = manifest.Islands.Select(file => Parse(file, root => ReadSites(root, Lookup))).ToArray();
        Digest = Convert.ToHexString(hash.GetHashAndReset());
    }

    private static Item[] ReadItems(string pack, J root)
    {
        Fields(root, "items");
        return root.GetProperty("items").EnumerateArray().Select(row => {
            Fields(row, "id", "kind", "key", "label", "width");
            string id = Text(row, "id"), kind = Text(row, "kind");
            int width = row.GetProperty("width").GetInt32();
            if (!Token(id) || !Token(kind) || width is < 1 or > 256) throw new InvalidDataException($"Invalid item {id}");
            string full = pack + "." + id;
            return new Item(full, kind, row.TryGetProperty("key", out _) ? Text(row, "key") : full, Text(row, "label"), width);
        }).ToArray();
    }

    private static IReadOnlyList<Site> ReadSites(J root, Func<string, Item> lookup)
    {
        Fields(root, "sites");
        var sites = new List<Site>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        int markers = 0;
        foreach (var row in root.GetProperty("sites").EnumerateArray())
        {
            Fields(row, "item", "choices", "id", "count", "pairs", "marker", "diamonds");
            bool choices = row.TryGetProperty("choices", out _);
            if (choices == row.TryGetProperty("item", out _)) throw new InvalidDataException("Expected either item or choices");
            var options = choices ? Strings(row, "choices").Select(lookup).ToArray() : new[] { lookup(Text(row, "item")) };
            var item = options[0];
            string id = choices || row.TryGetProperty("id", out _) ? Text(row, "id") : item.Id;
            bool pairs = row.TryGetProperty("pairs", out var pairCount);
            int count = pairs ? pairCount.GetInt32() : Number(row, "count", 1);
            int marker = Number(row, "marker", 0), diamonds = Number(row, "diamonds", 0);
            if (id.Split('.').Any(part => !Token(part)) || count is < 1 or > 64 || (pairs && row.TryGetProperty("count", out _)) ||
                marker < 0 || (marker & (marker - 1)) != 0 || (marker & markers) != 0 || diamonds is < 0 or > 30 ||
                ((marker != 0 || diamonds != 0) && (pairs || choices || count > 1)) ||
                (choices && (pairs || count != 1 || options.Length < 2 || options.Distinct().Count() != options.Length ||
                    options.Any(o => o.Width != item.Width)))) throw new InvalidDataException($"Invalid site or marker: {id}");
            markers |= marker;
            var variants = Array.AsReadOnly(options);
            for (int side = pairs ? 0 : -1; side <= (pairs ? 1 : -1); side++)
            for (int i = 1; i <= count; i++)
            {
                var key = id + (side == 0 ? ":left" : side == 1 ? ":right" : "") + ":" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!ids.Add(key) || sites.Count >= 512) throw new InvalidDataException($"Duplicate or excessive site: {key}");
                sites.Add(new Site(key, variants, side, pairs || count > 1 ? i.ToString() : "", marker, diamonds));
            }
        }
        return sites.AsReadOnly();
    }

    private static void Fields(J row, params string[] allowed)
    {
        var seen = new HashSet<string>();
        foreach (var prop in row.EnumerateObject())
            if (!allowed.Contains(prop.Name) || !seen.Add(prop.Name)) throw new InvalidDataException($"Unknown or duplicate field: {prop.Name}");
    }

    private static bool Token(string value) => value.Length is > 0 and <= 64 &&
        value.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_');
    private static int Number(J row, string name, int fallback) => row.TryGetProperty(name, out var v) ? v.GetInt32() : fallback;
    private static string Value(J value) => value.GetString() is { Length: > 0 and <= 128 } s && !string.IsNullOrWhiteSpace(s)
        ? s : throw new InvalidDataException("Expected non-empty string");
    private static string Text(J row, string name) => Value(row.GetProperty(name));
    private static string[] Strings(J row, string name) => row.GetProperty(name).EnumerateArray().Select(Value).ToArray() is { Length: > 0 } values
        ? values : throw new InvalidDataException($"Empty {name}");
}
