#if PRIVATE_BLOCK_DRILL
using System.Text.Json;

namespace KingdomThreeIslands.Core;

// Only for the caller's already authenticated Thor object. No resource lookup,
// mutation, purchase, solution or reward. Shape checked by tests/thor-puzzle/metadata.ps1.
internal sealed class ThorPuzzleEvidence
{
    internal readonly record struct Pillar(int Index, int StateCount);
    private readonly int[]? signs;
    internal int State { get; }
    internal bool HasPillars => signs is { Length: > 0 };
    internal ReadOnlySpan<int> Signs => signs;

    private ThorPuzzleEvidence(int state, int[]? values) => (State, signs) = (state, values);

    private static int Integer(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number))
            throw new InvalidDataException();
        return number;
    }

    // Missing component and state-only records were accepted by older receipts.
    // Neither supplies evidence that the full puzzle survived a restart.
    internal static ThorPuzzleEvidence? FromComponents(JsonElement componentData2, bool allowLegacy = false,
        bool claimed = false)
    {
        if (componentData2.ValueKind != JsonValueKind.Array) throw new InvalidDataException();
        ThorPuzzleEvidence? result = null;
        foreach (var component in componentData2.EnumerateArray())
        {
            if (component.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
            string? type = null;
            JsonElement data = default;
            foreach (var property in component.EnumerateObject())
            {
                if (property.NameEquals("type"))
                {
                    if (type != null || property.Value.ValueKind != JsonValueKind.String)
                        throw new InvalidDataException();
                    type = property.Value.GetString();
                }
                else if (property.NameEquals("data"))
                {
                    if (data.ValueKind != JsonValueKind.Undefined) throw new InvalidDataException();
                    data = property.Value;
                }
            }
            if (string.IsNullOrEmpty(type)) throw new InvalidDataException();
            if (type != "ThorPuzzleSaveData") continue;
            if (result != null || data.ValueKind != JsonValueKind.String) throw new InvalidDataException();
            result = Read(data.GetString()!, allowLegacy, claimed);
        }
        if (result == null && (!allowLegacy || claimed)) throw new InvalidDataException();
        return result;
    }

    internal static ThorPuzzleEvidence Read(string json, bool allowLegacy = false, bool claimed = false)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException();
        try
        {
            using var parsed = JsonDocument.Parse(json);
            if (parsed.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
            int? state = null;
            int[]? indices = null;
            foreach (var property in parsed.RootElement.EnumerateObject())
            {
                if (property.NameEquals("state") && state == null)
                {
                    state = Integer(property.Value);
                    continue;
                }
                if (!property.NameEquals("pillarsData") || indices != null ||
                    property.Value.ValueKind != JsonValueKind.Array) throw new InvalidDataException();
                indices = new int[property.Value.GetArrayLength()];
                int offset = 0;
                foreach (var pillar in property.Value.EnumerateArray())
                {
                    if (pillar.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
                    var fields = pillar.EnumerateObject();
                    if (!fields.MoveNext() || !fields.Current.NameEquals("CurrentSignIndex"))
                        throw new InvalidDataException();
                    int index = Integer(fields.Current.Value);
                    if (fields.MoveNext() || index < 0) throw new InvalidDataException();
                    indices[offset++] = index;
                }
            }
            // ThorPuzzleState.NotSolved=0, Solved=1, HammerTaken=2.
            // An empty array cannot substantiate any per-pillar comparison.
            if ((claimed ? state != 2 : state is not (0 or 1)) ||
                indices is { Length: 0 } || indices == null && (claimed || !allowLegacy))
                throw new InvalidDataException();
            return new(state.Value, indices);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            // Native payload fragments do not belong in diagnostics.
            throw new InvalidDataException();
        }
    }

    internal static ThorPuzzleEvidence Live(int state, int[] signs)
    {
        if (state is < 0 or > 2 || signs.Length == 0 || signs.Any(n => n < 0))
            throw new InvalidDataException();
        return new(state, signs.ToArray());
    }

    internal bool SamePuzzle(ThorPuzzleEvidence? other) =>
        HasPillars && other != null && Signs.SequenceEqual(other.Signs);

    internal bool Follows(ThorPuzzleEvidence? previous) => previous == null ||
        State >= previous.State && (previous.State == 0 || !previous.HasPillars || SamePuzzle(previous));

    // Native RetrieveData supplies the ordered sequence. A Unity scene query has
    // no guaranteed relationship to this order. Check each distinct scene pillar
    // against its own state table, preserving repeated signs in the comparison.
    internal bool Matches(int state, ReadOnlySpan<int> nativeSigns, ReadOnlySpan<Pillar> scene)
    {
        if (!HasPillars || State != state || scene.Length != Signs.Length || !Signs.SequenceEqual(nativeSigns))
            return false;
        var counts = new Dictionary<int, int>();
        foreach (int sign in Signs) counts[sign] = counts.GetValueOrDefault(sign) + 1;
        foreach (var pillar in scene)
        {
            if (pillar.Index < 0 || pillar.Index >= pillar.StateCount ||
                !counts.TryGetValue(pillar.Index, out int remaining) || remaining == 0) return false;
            counts[pillar.Index] = remaining - 1;
        }
        return true;
    }
}
#endif
