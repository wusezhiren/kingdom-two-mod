using System.Text.Json;

namespace KingdomThreeIslands.Core;

public sealed class ModLocalizer
{
    private readonly IReadOnlyDictionary<string, string> _fallback;
    private readonly IReadOnlyDictionary<string, string> _selected;

    public ModLocalizer(string languagesDirectory, string language, Action<string>? warning = null)
    {
        _fallback = Load(Path.Combine(languagesDirectory, "en.json"), warning);
        var fileName = language switch
        {
            "SimplifiedChinese" => "zh-Hans.json",
            "English" => "en.json",
            _ => "zh-Hans.json"
        };
        _selected = Load(Path.Combine(languagesDirectory, fileName), warning);
        Language = fileName == "en.json" ? "English" : "SimplifiedChinese";
    }

    public string Language { get; }

    public string Get(string key, params object[] arguments)
    {
        if (!_selected.TryGetValue(key, out var value) && !_fallback.TryGetValue(key, out value)) value = key;
        return arguments.Length == 0 ? value : string.Format(System.Globalization.CultureInfo.CurrentCulture, value, arguments);
    }

    private static IReadOnlyDictionary<string, string> Load(string path, Action<string>? warning)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("The language catalog root must be an object.");
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.IsNullOrWhiteSpace(property.Name) || property.Value.ValueKind != JsonValueKind.String ||
                    !entries.TryAdd(property.Name, property.Value.GetString() ?? string.Empty))
                    throw new InvalidDataException($"Invalid or duplicate translation key '{property.Name}'.");
            }
            return entries;
        }
        catch (Exception exception)
        {
            warning?.Invoke($"Could not load language catalog '{Path.GetFileName(path)}' ({exception.GetType().Name}).");
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}
