#pragma warning disable CS0649
namespace KingdomThreeIslands.Core;

internal static partial class ProfileDrill
{
    private static ActiveStart? activeStart;
    private static bool failed;
    private static int restoreThread = Environment.CurrentManagedThreadId;
    private static List<string> messages = [];
    private static void Note(string s) => messages.Add(s);
    private sealed class Route
    {
        public bool Pending;
        public (int Current, int VisitedCount, bool Completed) Current = (1, 1, false);
        public bool MatchesSession() => true;
    }
    private sealed class Controls { public bool Active = true; public int Requests; }
    private sealed partial class ActiveStart
    {
        private object? payment, verifiedControls;
        private int step = 5, iceCasts = 2;
        private bool testStopped, restarting, watchingIce, automatic = true, thorVerified = true;
        private IntPtr level = new(1);
        private Player? tester;
        private Route Travel = new();
        private Controls controls = new();
        private (bool Claimed, int ThorPlayer) placedArtifacts = (true, 1);
        private bool SessionBound() => true;
        private bool ThorEquipped() => true;
    }
}
