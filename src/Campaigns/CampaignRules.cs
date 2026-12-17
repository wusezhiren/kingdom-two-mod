namespace KingdomThreeIslands.Campaigns;

// Prerequisites are indexed by destination; rewards and difficulty by order of discovery.
internal sealed class CampaignRules
{
    internal sealed record Visit(int Percent, bool Mixed, string? Facility);
    private readonly int[][] prerequisites;
    private readonly Visit[] visits;
    internal int Start { get; }
    internal int Count => visits.Length;

    internal CampaignRules(int start, int[][] requires, Visit[] visits)
    {
        Start = start;
        prerequisites = requires;
        this.visits = visits;
        if (requires.Length != Count || start < 1 || start > Count || requires[start - 1].Length != 0 ||
            requires.Any(row => row.Any(i => i < 1 || i > Count) || row.Distinct().Count() != row.Length))
            throw new InvalidDataException("Invalid start or island prerequisites");

        var reachable = new HashSet<int>();
        while (reachable.Count < Count)
        {
            int before = reachable.Count;
            for (int i = 1; i <= Count; i++)
                if (Unlocked(i, reachable.Contains)) reachable.Add(i);
            if (before == reachable.Count) throw new InvalidDataException("Circular island prerequisites");
        }
    }

    internal Visit At(int rank) => visits[rank - 1];
    internal bool Unlocked(int number, Func<int, bool> visited) =>
        number >= 1 && number <= Count && prerequisites[number - 1].All(visited);

    internal bool ValidHistory(IReadOnlyList<int> ranks)
    {
        if (ranks.Count != Count || ranks[Start - 1] != 1) return false;
        var seen = new HashSet<int>();
        for (int i = 1; i <= Count; i++)
        {
            int rank = ranks[i - 1];
            if (rank == 0) continue;
            if (rank < 1 || !seen.Add(rank) || !Unlocked(i, n => ranks[n - 1] > 0 && ranks[n - 1] < rank)) return false;
        }
        return seen.Max() == seen.Count;
    }
}
