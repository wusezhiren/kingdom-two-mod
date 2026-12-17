using HarmonyLib;
using KingdomThreeIslands.Patches;
using System.Reflection;

namespace KingdomThreeIslands.Presenters;

// 仅在预览打开期间观察。Interop 声明不能证明所有切页都经过这些入口；
// 即使原版最终拒绝移动，也保守地丢弃预览。
internal sealed class FiveIslandPreviewLifetime
{
    private static FiveIslandPreviewLifetime? _active;
    private Harmony? _hooks;
    private long _selectionRevision;
    internal bool Attached => _hooks != null;
    internal bool TransitionObserved { get; private set; }
    internal string CloseReason { get; private set; } = "stop";
    internal FiveIslandEntryFlow Flow { get; } = new();

    internal void Refresh(IntPtr selector, int screen, IntPtr panel, bool advance, bool cancel)
    {
        // 即使切回同一面板，旧会话和同帧的下一步也必须作废。
        var revision = CampaignProbePatches.SelectionRevision;
        if (Attached && (revision != _selectionRevision || Flow.Page == FiveIslandEntryPage.Closed))
        {
            Stop("context change");
            return;
        }
        Flow.HandleKeys(selector, screen, panel, advance, cancel);
        if (Flow.Page == FiveIslandEntryPage.Closed) Stop(cancel ? "cancel" : "context change");
        else if (!Attached)
        {
            _selectionRevision = revision;
            Install();
        }
    }

    internal void LoseFocus()
    {
        Flow.SetHome(default, default, false, false);
        if (Attached) Stop("blur");
    }

    private void Install()
    {
        try
        {
            if (_active != null) throw new InvalidOperationException("Preview already attached");
            _hooks = new Harmony(PluginInfo.PLUGIN_GUID + ".preview.lifecycle");
            _active = this;
            var prefix = new HarmonyMethod(typeof(FiveIslandPreviewLifetime).GetMethod(
                nameof(BeforeTransition), BindingFlags.NonPublic | BindingFlags.Static)!);
            foreach (var name in new[] { nameof(BiomeSelect.MoveScreenVertical), nameof(BiomeSelect.CloseBiomeSelect),
                nameof(BiomeSelect.ShowBiomeSelect), nameof(BiomeSelect.ShowSkinSelect),
                nameof(BiomeSelect.ResetVariables), nameof(BiomeSelect.OnDestroy) })
            {
                var target = typeof(BiomeSelect).GetMethod(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    ?? throw new MissingMethodException(nameof(BiomeSelect), name);
                _hooks.Patch(target, prefix: prefix);
            }
        }
        catch
        {
            Stop();
            throw;
        }
    }

    // 不在原版调用栈内拆钩；立即清会话，下一次 Update 或卸载时回收。
    private static void BeforeTransition(BiomeSelect __instance)
    {
        var lifetime = _active;
        if (lifetime == null || lifetime.Flow.Page == FiveIslandEntryPage.Closed) return;
        try
        {
            lifetime.Flow.Invalidate(__instance.Pointer);
            lifetime.TransitionObserved = lifetime.Flow.Page == FiveIslandEntryPage.Closed;
        }
        catch (Exception) { lifetime.Flow.Close(); }
    }

    private bool _detachPending;

    internal void Stop() => Stop("stop");

    internal void Stop(string reason)
    {
        if (!_detachPending) CloseReason = TransitionObserved ? "native transition" : reason;
        _detachPending = true;
        Flow.Close();
        if (_active == this) _active = null;
        _hooks?.UnpatchSelf();
        _hooks = null;
        _detachPending = false;
        TransitionObserved = false;
    }
}
