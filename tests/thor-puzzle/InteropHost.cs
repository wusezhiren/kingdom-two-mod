// Compile only. These surrounding session members never run or access a profile.
using HarmonyLib;
using KingdomThreeIslands.Adapters;

namespace KingdomThreeIslands.Models
{
    internal static class FiveIslandResumeIdentity
    {
        public sealed record Identity(int Difficulty);
        internal static bool Valid(Identity id) => false;
    }
    internal static class FiveIslandNativeProgress
    {
        internal sealed record Context(int Ui, int Native, int Challenge, int Difficulty, int Land, int Count);
        internal static object? Restore(Context ctx, FiveIslandResumeIdentity.Identity id, string json, byte[] digest)
            => throw new NotSupportedException();
    }
    internal sealed class FiveIslandVoyage
    {
        public const int Count = 5;
        public int Current => 0;
        public int VisitedCount => 0;
        public bool Completed => false;
        public FiveIslandVoyage Capture() => this;
        public object Owner => this;
        public void RequireActiveIsland(object owner, int current) => throw new NotSupportedException();
    }
}

namespace KingdomThreeIslands.Adapters
{
    internal static class FiveIslandArtifacts
    {
        internal static Persistent FirstIslandTemplate(bool hammer) => throw new NotSupportedException();
        internal sealed class Access(DlcType type)
        {
            public int Status => (int)type;
            internal void Request() => throw new NotSupportedException();
        }
    }
    internal static class IslandFileTable { internal static bool MatchesV35(out int result) => throw new NotSupportedException(); }
}

namespace KingdomThreeIslands.Core
{
    internal static partial class ProfileDrill
    {
        private static string stage = "";
        private static void Note(string message) => throw new NotSupportedException(stage);
        private static Harmony Hooks => throw new NotSupportedException();
        private static ActiveStart? activeStart => null;
        private static int writes => 0;
        private static int completedWrites => 0;
        private static object? trace => null;
        private static bool paired => false;
        private static bool ioPassed => false;
        private sealed record Location(bool Restore, string Scratch, string Folder, string folder)
        {
            internal bool Matches(GlobalSaveData data) => false;
        }
        private static Location fixture => throw new NotSupportedException();
        private static Location reader => fixture;
        private static Location writer => fixture;
        private static string originalFolder => "";
        private static bool failed { get; set; }
        private sealed partial class ActiveStart
        {
            private sealed record Placement(bool Ready, bool Failed, string Stage);
            private sealed record ControlState(bool Active, int Requests);
            private sealed record Trip(bool Pending, Models.FiveIslandVoyage Current)
            {
                internal bool MatchesSession() => false;
                internal bool IsReturningToFirst(CampaignSaveData first) => false;
                internal string Stage => "";
                internal bool Returning => false;
                internal Models.FiveIslandVoyage? Preview => null;
            }
            private Models.FiveIslandResumeIdentity.Identity? id => null;
            private bool restarting => false;
            private int ResumeLand => 0;
            private byte[]? progressDigest = null;
            private IntPtr row;
            private IntPtr root => default;
            private ControlState? controls => null;
            private Trip? Travel => null;
            private FiveIslandArtifactsHost? itemHosts => null;
            private int step => 0;
            private bool automatic => false;
            private int iceCasts => 0;
            private bool watchingIce => false;
            private Placement? artifacts => null;
            private IntPtr level => IntPtr.Zero;
            private bool SessionBound() => false;
            private GlobalSaveData Guard() => throw new NotSupportedException();
        }
    }
}
