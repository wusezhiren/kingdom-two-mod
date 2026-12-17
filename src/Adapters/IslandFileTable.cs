namespace KingdomThreeIslands.Adapters;

// The game fills fileProps during initialization. An empty replacement loses the precomputed names.
internal static class IslandFileTable
{
    internal static bool MatchesV35(out string reason)
    {
        reason = "guard";
        try
        {
            if (Level.isGenerating || IslandSaveData.isSavingGame || IslandSaveData.poppingObjectsToScene ||
                typeof(IslandSaveData).Module.ModuleVersionId != new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858") ||
                GlobalSaveData.filename != "global-v35") return false;
            reason = "table";
            var table = IslandSaveData.fileProps;
            if (table == null || table.Count < 110) return false;
            var version = table._version;
            var count = table.Count;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < 110; i++)
                {
                    int index = pass == 0 ? i : 109 - i;
                    int slot = index / 11, land = index % 11;
                    reason = "lookup";
                    var actual = IslandSaveData.GetFilePropsForLand(slot, land, 0).filename;
                    if (actual != FormattableString.Invariant($"island-v35-c{slot}-l{land}"))
                    {
                        reason = string.IsNullOrEmpty(actual) ? "missing" : "mismatch";
                        return false;
                    }
                }
                reason = "changed";
                if (IslandSaveData.fileProps?.Pointer != table.Pointer || table._version != version ||
                    table.Count != count || GlobalSaveData.filename != "global-v35" || Level.isGenerating ||
                    IslandSaveData.isSavingGame || IslandSaveData.poppingObjectsToScene) return false;
            }
            reason = "ok";
            return true;
        }
        catch (Exception) { return false; }
    }
}
