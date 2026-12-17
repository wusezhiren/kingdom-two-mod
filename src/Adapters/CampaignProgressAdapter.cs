using KingdomThreeIslands.Models;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Adapters;

// Only compiled for detached drills. Callers own the synthetic record and prove its isolation.
internal static class CampaignProgressAdapter
{
    private static TechnologyAge Age(V.Technology tech) => tech switch
    {
        V.Technology.Wood => TechnologyAge.Wood,
        V.Technology.Stone => TechnologyAge.Stone,
        V.Technology.Iron => TechnologyAge.Iron,
        _ => throw new InvalidDataException()
    };

    internal static void CheckMenu(CampaignSaveData row, V voyage)
    {
        var menu = FiveIslandNativeProgress.Project(voyage);
        if (row.furthestUnlockedLand != menu.FurthestLand || row.furthestUnlockedTech != Age(menu.Purchased) ||
            row.visitedIslands?.Count != menu.Visited.Length || row.securedIslands?.Length != menu.Secured.Length ||
            menu.Visited.Where((land, index) => row.visitedIslands[index] != land).Any() ||
            menu.Secured.Where((secured, index) => row.securedIslands[index] != secured).Any()) throw new InvalidDataException();
    }

    internal static void ApplyProgress(CampaignSaveData item, FiveIslandResumeIdentity.Identity identity, V voyage)
    {
        var marker = FiveIslandNativeProgress.Encode(new(1, 0, item.challengeId, identity.Difficulty,
            voyage.Current - 1, V.Count), identity, voyage);
        var menu = FiveIslandNativeProgress.Project(voyage);
        item.maxIslands = V.Count;
        item.currentLand = voyage.Current - 1;
        item.difficultyLevel = (DifficultyData.DifficultyLevel)identity.Difficulty;
        item.furthestUnlockedLand = menu.FurthestLand;
        item.furthestUnlockedTech = Age(menu.Purchased);
        item.visitedIslands = new Il2CppSystem.Collections.Generic.List<int>();
        foreach (int land in menu.Visited) item.visitedIslands.Add(land);
        item.securedIslands = menu.Secured;
        item.customChallengeSettingsString = marker;
    }
}
