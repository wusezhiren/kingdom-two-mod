namespace KingdomThreeIslands.Core;

// Compile against the game interfaces only. This assembly has no entry point.
internal static partial class ProfileDrill
{
    private static string stage = "";
    private static void Note(string message) => throw new NotSupportedException(stage);
    private sealed partial class ActiveStart
    {
        internal ActiveStart(ThorPuzzleEvidence? restored) => storedPuzzle = restored;
        private sealed record Placement(bool Ready, bool Failed, string Stage);
        private Placement? artifacts => null;
        private IntPtr level => IntPtr.Zero;
        private bool SessionBound() => false;
        internal bool ThorClaimPending => throw new NotSupportedException();
        private bool ThorEquipped() => throw new NotSupportedException();
        private GlobalSaveData Guard() => throw new NotSupportedException();
    }
}
