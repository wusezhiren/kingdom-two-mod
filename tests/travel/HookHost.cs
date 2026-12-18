using HarmonyLib;
using KingdomThreeIslands.Adapters;
using Identity = KingdomThreeIslands.Models.FiveIslandResumeIdentity.Identity;
using V = KingdomThreeIslands.Models.FiveIslandVoyage;

namespace KingdomThreeIslands.Core;

// Compile-only host. No plugin startup, Harmony installation or game access in this test project.
internal static partial class ProfileDrill
{
    private static Harmony Hooks => throw new NotSupportedException();
    private static ActiveStart? activeStart => null;
    private static bool failed = true;
    private static void PauseTravelSaves() => throw new NotSupportedException();
    private static void RejectTrip(string reason) => throw new NotSupportedException();
    private static void Note(string message) => throw new NotSupportedException();
    private sealed partial class ActiveStart
    {
        internal FiveIslandTravel? Travel => null;
        private Identity? id => null;
        private IntPtr row => IntPtr.Zero;
        private V? voyage;
        private byte[]? progressDigest;
        private GlobalSaveData Guard() => throw new NotSupportedException();
    }
}
