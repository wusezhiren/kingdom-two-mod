using HarmonyLib;
using KingdomThreeIslands.Core;
using SplashScreenVideoPlayer = Assets.Scripts.UI.SplashScreenVideoPlayer;

namespace KingdomThreeIslands.Patches;

/// <summary>跳过启动时主菜单前的 Logo/片头动画，方便反复重启测试。</summary>
[HarmonyPatch(typeof(Loader), nameof(Loader._ShowSplashScreen))]
internal static class StartupSplashSkipPatch
{
    private static void Prefix(ref float __1, ref float __2)
    {
        if (RuntimeServices.Config?.SkipStartupSplash.Value != true) return;
        // 显示时长与淡入淡出都归零，整段 Logo 序列立即结束，不改变协程结构。
        __1 = 0f;
        __2 = 0f;
    }
}

/// <summary>若当前平台仍会播放启动视频，则允许任意输入立即跳过。</summary>
[HarmonyPatch(typeof(SplashScreenVideoPlayer), nameof(SplashScreenVideoPlayer.ShouldAllowSplashVideoSkip))]
internal static class StartupVideoSkipPatch
{
    private static bool Prefix(ref bool __result)
    {
        if (RuntimeServices.Config?.SkipStartupSplash.Value != true) return true;
        __result = true;
        return false;
    }
}
