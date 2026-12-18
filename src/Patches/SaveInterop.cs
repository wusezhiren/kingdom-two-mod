using System.Reflection;

namespace KingdomThreeIslands.Patches;

internal static partial class CampaignProbePatches
{
    // Only this build identity boundary is substituted in the offline registration tests.
    private static class SaveInterop
    {
        // 仅供只读诊断，不能据此推断新版本中保存请求的归属或结果。
        private static readonly Guid Build27444405 = new("d964f0cf-e7b4-4161-8518-7b10090e5858");

        internal static bool Matches(Module module) =>
            module.ModuleVersionId == Build27444405;

        internal static bool Matches(Module module, MethodInfo island, MethodInfo save, MethodInfo callback, MethodInfo wrapper) =>
            Matches(module) && island.Module == module && save.Module == module && callback.Module == module && wrapper.Module == module &&
            island.MetadataToken == 0x06008070 && save.MetadataToken == 0x06007ffd &&
            callback.MetadataToken == 0x0600e402 && wrapper.MetadataToken == 0x06010626;
    }
}
