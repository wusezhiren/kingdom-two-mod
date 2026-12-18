#if PRIVATE_BLOCK_DRILL
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KingdomThreeIslands.Core;

// ThorPlayer is the local player number (1 or 2), never a save index.
// Preserve the canonical v4 bytes of older unclaimed receipts.
internal sealed record ArtifactEvidence(ArtifactEvidence.Site Thor, ArtifactEvidence.Site Ra,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ThorPlayer = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ArtifactEvidence.Cargo? RaCargo = null)
{
    internal sealed record Site(string PrefabHash, int Position, int Lock);
    internal sealed record Cargo(Site Left, Site Right, Site Statue);
    internal const string RaRoot = "Prefabs/Buildings and Interactive/egypt/Quests/RaLand/";
    internal const string SitePath = RaRoot + "RaSiteObject", MirrorPath = RaRoot + "MirrorOfRaObject",
        StatuePath = RaRoot + "StatueOfRaObject";
    internal static bool IsCargo(string? path) => path is MirrorPath or StatuePath;
    private static float X(Site site) => BitConverter.Int32BitsToSingle(site.Position);

    // This receipt describes an intact site. Never synthesize missing cargo from
    // the initial layout when an object has already been carried or delivered.
    internal bool Intact()
    {
        if (RaCargo is not { Left: { } left, Right: { } right, Statue: { } statue }) return false;
        var sites = new[] { Thor, Ra, left, right, statue };
        return sites.All(s => s != null && float.IsFinite(X(s))) && sites.Select(X).Distinct().Count() == 5 &&
            X(left) < X(right) && Ra.Lock is 0 or 1 && Ra == Observe(SitePath, X(Ra), Ra.Lock) &&
            left == Observe(MirrorPath, X(left), 0) && right == Observe(MirrorPath, X(right), 0) &&
            statue == Observe(StatuePath, X(statue), 0) &&
            sites.Select(s => s.PrefabHash).Distinct().Count() == 4;
    }

    internal Site? FindCargo(string? path, float x)
    {
        if (RaCargo == null || !IsCargo(path) || !float.IsFinite(x)) return null;
        var candidate = Observe(path!, x, 0);
        return candidate == RaCargo.Left || candidate == RaCargo.Right || candidate == RaCargo.Statue ? candidate : null;
    }
    internal bool Claimed => ThorPlayer != null;
    private bool ValidLocks => Ra.Lock is 0 or 1 && (Claimed ?
        ThorPlayer is 1 or 2 && Thor.Lock == 2 : Thor.Lock is 0 or 1);

    internal ArtifactEvidence Claim(int player, ThorPuzzleEvidence solved, ThorPuzzleEvidence taken,
        int status, int p1, int p2)
    {
        if (!ValidLocks || Claimed || solved.State != 1 || taken.State != 2 || !taken.SamePuzzle(solved))
            throw new InvalidDataException();
        var next = this with { Thor = Thor with { Lock = status }, ThorPlayer = player };
        if (!next.Equipment(status, p1, p2)) throw new InvalidDataException();
        return next;
    }

    internal bool Equipment(int status, int p1, int p2) => ValidLocks && status == Thor.Lock &&
        (Claimed ? p1 == (ThorPlayer == 1 ? 1 : 0) && p2 == (ThorPlayer == 2 ? 1 : 0) :
            p1 != 1 && p2 != 1);

    // During native pickup the player field may be written before its appearance.
    // Restore may repair None to the receipt owner, but must never steal an item
    // from a conflicting saved selection or overwrite the other player's choice.
    internal static bool OwnerCanBeRecorded(int player, int p1, int p2) =>
        player is 1 or 2 && (player == 1 ? (p1 is 0 or 1) && p2 == 0 : (p2 is 0 or 1) && p1 == 0);

    internal static bool OwnerRecorded(int player, int p1, int p2) =>
        player is 1 or 2 && p1 == (player == 1 ? 1 : 0) && p2 == (player == 2 ? 1 : 0);

    internal bool OwnerRecorded(int p1, int p2) =>
        Claimed && OwnerRecorded(ThorPlayer!.Value, p1, p2);
    internal bool? Identify(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        return hash == Thor.PrefabHash ? true : hash == Ra.PrefabHash ? false : null;
    }

    internal bool Matches(bool hammer, string template, string path, float x, int state,
        string? uniqueId, string? parent, bool create)
    {
        return create && !string.IsNullOrWhiteSpace(uniqueId) && string.IsNullOrEmpty(parent) &&
            template == path && Identify(path) == hammer && float.IsFinite(x) && ValidLocks && state is 0 or 1 or 2 &&
            Observe(template, x, state) == (hammer ? Thor : Ra);
    }

    internal static ThorPuzzleEvidence? ValidateReceipt(ArtifactEvidence? proof, JsonElement row)
    {
        if (proof != null) return proof.Validate(row);
        // A v4 checkpoint can predate placement. Dropping the receipt cannot
        // convert an already taken hammer into an unclaimed legacy checkpoint.
        if (row.TryGetProperty("itemOfPowerStatuses", out var statuses) && statuses.GetArrayLength() > 1 &&
            statuses[1].GetProperty("lockState").GetInt32() is not (0 or 1))
            throw new InvalidDataException();
        foreach (var field in new[] { "player1Appearance", "player2Appearance" })
            if (row.TryGetProperty(field, out var look) && look.TryGetProperty("rulerItem", out var item) &&
                item.GetInt32() == 1) throw new InvalidDataException();
        bool seen = false;
        foreach (var obj in row.GetProperty("_islands")[0].GetProperty("objects").EnumerateArray())
        {
            if (obj.TryGetProperty("prefabPath", out var path) &&
                path.GetString() is SitePath or MirrorPath or StatuePath) throw new InvalidDataException();
            if (obj.TryGetProperty("componentData2", out var parts) && parts.ValueKind == JsonValueKind.Array)
                foreach (var component in parts.EnumerateArray())
                    if (component.TryGetProperty("type", out var t) && t.GetString() == "ThorPuzzleSaveData")
                    {
                        if (seen) throw new InvalidDataException();
                        seen = true;
                        ThorPuzzleEvidence.Read(component.GetProperty("data").GetString()!, allowLegacy: true);
                    }
        }
        return null;
    }
    internal static Site Observe(string path, float x, int state)
    {
        if (string.IsNullOrWhiteSpace(path) || !float.IsFinite(x) || state is not (0 or 1 or 2))
            throw new InvalidDataException();
        return new(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path))),
            BitConverter.SingleToInt32Bits(x), state);
    }

    internal ThorPuzzleEvidence? Validate(JsonElement row)
    {
        ThorPuzzleEvidence? puzzle = null;
        if (Thor == null || Ra == null || Thor.PrefabHash == Ra.PrefabHash || Thor.Position == Ra.Position || !ValidLocks)
            throw new InvalidDataException();
        if (RaCargo != null && !Intact()) throw new InvalidDataException();
        var first = row.GetProperty("_islands")[0];
        if (first.GetProperty("land").GetInt32() != 0) throw new InvalidDataException();
        var states = row.GetProperty("itemOfPowerStatuses");
        int Selected(string player)
        {
            if (row.TryGetProperty(player, out var look) && look.TryGetProperty("rulerItem", out var item))
                return item.GetInt32();
            if (Claimed) throw new InvalidDataException();
            return 0;
        }
        if (!Equipment(states[1].GetProperty("lockState").GetInt32(), Selected("player1Appearance"),
                Selected("player2Appearance"))) throw new InvalidDataException();
        var objects = first.GetProperty("objects");
        var found = new Dictionary<Site, string>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var obj in objects.EnumerateArray())
        {
            string? key = obj.TryGetProperty("uniqueID", out var uid) ? uid.GetString() : null;
            if (!string.IsNullOrWhiteSpace(key)) counts[key] = counts.GetValueOrDefault(key) + 1;
            var path = obj.TryGetProperty("prefabPath", out var value) ? value.GetString() : null;
            if (RaCargo != null && path == "Prefabs/Buildings and Interactive/egypt/Quests/Quest_Egypt_Reward_StaffOfRa")
                throw new InvalidDataException();
            if (RaCargo == null && path is SitePath or MirrorPath or StatuePath) throw new InvalidDataException();
            var site = IsCargo(path)
                ? FindCargo(path, obj.GetProperty("localPosition").GetProperty("x").GetSingle()) ?? throw new InvalidDataException()
                : Identify(path) switch { true => Thor, false => Ra, null => null };
            if (site == null)
            {
                if (obj.TryGetProperty("componentData2", out var parts) &&
                    parts.ValueKind == JsonValueKind.Array && parts.EnumerateArray().Any(c =>
                        c.TryGetProperty("type", out var t) && t.GetString() == "ThorPuzzleSaveData"))
                    throw new InvalidDataException();
                continue;
            }
            var state = IsCargo(path) ? 0 : states[site == Thor ? 1 : 9].GetProperty("lockState").GetInt32();
            if (string.IsNullOrWhiteSpace(key) || !found.TryAdd(site, key) ||
                obj.GetProperty("mode").GetInt32() != 0 ||
                obj.TryGetProperty("parentObject", out var parent) && parent.ValueKind != JsonValueKind.Null &&
                    !string.IsNullOrEmpty(parent.GetProperty("linkedObjectID").GetString()) ||
                Observe(path!, obj.GetProperty("localPosition").GetProperty("x").GetSingle(), state) != site)
                throw new InvalidDataException();
            var progress = ThorPuzzleEvidence.FromComponents(obj.GetProperty("componentData2"),
                allowLegacy: true, claimed: site == Thor && Claimed);
            if (site == Thor) puzzle = progress;
            else if (progress != null) throw new InvalidDataException();
        }
        if (found.Count != (RaCargo == null ? 2 : 5) || found.Values.Any(k => counts[k] != 1)) throw new InvalidDataException();
        return puzzle;
    }
}
#endif
