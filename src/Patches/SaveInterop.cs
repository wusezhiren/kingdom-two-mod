using System.Reflection;

namespace KingdomThreeIslands.Patches;

internal static partial class CampaignProbePatches
{
    // Only this build identity boundary is substituted in the offline registration tests.
    private static class SaveInterop
    {
        // 仅供只读诊断，不能据此推断新版本中保存请求的归属或结果。
        private static readonly Guid Build27314101 = new("deaedfce-a3b8-49fe-8532-2d16960f5b5d");
        private static readonly Guid Build27444405 = new("d964f0cf-e7b4-4161-8518-7b10090e5858");

        internal static bool Matches(Module module) =>
            module.ModuleVersionId == Build27314101 || module.ModuleVersionId == Build27444405;

        internal static bool Matches(Module module, MethodInfo serialize, MethodInfo save, MethodInfo callback, MethodInfo wrapper) =>
            serialize.Module == module && save.Module == module && callback.Module == module && wrapper.Module == module &&
            ((module.ModuleVersionId == Build27314101 &&
              serialize.MetadataToken == 0x06008047 && save.MetadataToken == 0x06007fd5 &&
              callback.MetadataToken == 0x0600e3d1 && wrapper.MetadataToken == 0x060105c1) ||
             (module.ModuleVersionId == Build27444405 &&
              serialize.MetadataToken == 0x0600806f && save.MetadataToken == 0x06007ffd &&
              callback.MetadataToken == 0x0600e402 && wrapper.MetadataToken == 0x06010626));
    }
}
