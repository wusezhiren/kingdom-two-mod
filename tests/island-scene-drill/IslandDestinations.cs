#if LEVEL_OBSERVATION && AUTO_SCENE_DRILL
using KingdomThreeIslands.Adapters;

namespace KingdomThreeIslands.Core;

internal sealed partial class IslandSceneDrill
{
    // Check the original name resolver, not an inferred format. No file or save API is used.
    private void CheckIslandDestinations()
    {
        stage = "island-names-guard";
        if (Level.isGenerating || IslandSaveData.poppingObjectsToScene || IslandSaveData.isSavingGame ||
            typeof(IslandSaveData).GetMethod(nameof(IslandSaveData.GetFilePropsForLand))?.MetadataToken != 0x06008075)
            throw new InvalidOperationException();
        if (!IslandFileTable.MatchesV35(out var reason))
        {
            stage = "island-names-" + reason;
            throw new InvalidDataException();
        }
        log.LogInfo("Island names PASS slots=10 lands=11 distinct=110 resolutions=220 tableStable=true writeAllowed=false");
    }
}
#endif
