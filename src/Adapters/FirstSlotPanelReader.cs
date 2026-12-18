using System.Reflection;
using HarmonyLib;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Patches;
using Evidence = KingdomThreeIslands.Core.FirstSlotPanelEvidence;
using RequestPanel = KingdomThreeIslands.Core.FirstSlotRequestTrace.Panel;

namespace KingdomThreeIslands.Adapters;

// ProfileDrill 专用。SaveDataPanel 只保留索引，故在其原生读取期间核对实际返回对象。
// 不调用 ResetUI、TryGetCampaign、SetToIndex 或任何保存方法，不替换结果。
internal sealed class FirstSlotPanelReader : IDisposable
{
    private static FirstSlotPanelReader? active;
    private static int installThread;
    private readonly Evidence evidence = new(typeof(SaveDataPanel).Module.ModuleVersionId, Guid.NewGuid());
    private UI.SaveSlotsMenu? owner;
    private GlobalSaveData? root;
    private long revision, batch;
    private int visible;
    internal string Reason => evidence.Reason ?? "unavailable";

    internal static bool TryInstall()
    {
        try
        {
            if (installThread != 0 || typeof(SaveDataPanel).Module.ModuleVersionId !=
                new Guid("d964f0cf-e7b4-4161-8518-7b10090e5858")) return false;
            var reset = AccessTools.DeclaredMethod(typeof(SaveDataPanel), nameof(SaveDataPanel.ResetUI), [typeof(bool)]);
            var lookup = AccessTools.DeclaredMethod(typeof(GlobalSaveData), nameof(GlobalSaveData.TryGetCampaign),
                [typeof(int), typeof(int), typeof(CampaignSaveData).MakeByRefType()]);
            if (reset?.MetadataToken != 0x0600A121 || lookup?.MetadataToken != 0x06007FEC ||
                reset.ReturnType != typeof(void) || lookup.ReturnType != typeof(bool) ||
                !lookup.GetParameters()[2].IsOut) return false;
            var hooks = new Harmony(PluginInfo.PLUGIN_GUID + ".profile-panel");
            void Patch(MethodInfo target, string? before, string after)
            {
                var prefix = before == null ? null : new HarmonyMethod(typeof(FirstSlotPanelReader), before);
                var postfix = new HarmonyMethod(typeof(FirstSlotPanelReader), after);
                hooks.Patch(target, prefix, postfix);
                var info = Harmony.GetPatchInfo(target);
                if (info?.Postfixes.Count != 1 || info.Postfixes[0].owner != hooks.Id ||
                    info.Postfixes[0].PatchMethod != postfix.method || info.Prefixes.Count != (prefix == null ? 0 : 1) ||
                    prefix != null && (info.Prefixes[0].owner != hooks.Id || info.Prefixes[0].PatchMethod != prefix.method) ||
                    info.Finalizers.Count != 0 || info.Transpilers.Count != 0 || info.ILManipulators.Count != 0)
                    throw new InvalidOperationException();
            }
            Patch(lookup, null, nameof(AfterLookup));
            Patch(reset, nameof(BeforeReset), nameof(AfterReset));
            installThread = Environment.CurrentManagedThreadId;
            return true;
        }
        catch (Exception) { return false; } // I/O 隔离与此可选诊断分开安装。
    }

    internal FirstSlotPanelReader()
    {
        if (installThread != Environment.CurrentManagedThreadId) evidence.Reject("install");
        else if (active != null) { active.evidence.Reject("overlap"); evidence.Reject("overlap"); }
        else active = this;
    }

    private static Evidence.Source Source(UI.SaveSlotsMenu menu, GlobalSaveData data)
    {
        var rows = data.campaigns;
        var net = NetworkBigBoss._inst;
        if (menu == null || data.Pointer != GlobalSaveData._loaded?.Pointer || data._currentChallenge != 0 ||
            net?._clientCampaignStub != null || net?._clientGlobalStub != null || rows._size != Evidence.Count ||
            rows._items.Length < Evidence.Count) throw new InvalidDataException();
        return new(data.Pointer, rows.Pointer, rows._items.Pointer, rows._version, data._currentCampaign,
            menu.Pointer, CampaignProbePatches.SelectionRevision);
    }

    private static Evidence.Panel Identify(SaveDataPanel panel) =>
        new(panel.Pointer, panel.GetInstanceID(), panel._slotIndex);

    private static void BeforeReset(SaveDataPanel __instance) => Capture(__instance, false);
    private static void AfterReset(SaveDataPanel __instance) => Capture(__instance, true);
    private static void Capture(SaveDataPanel panel, bool after)
    {
        if (active?.evidence is not { Reason: null } state) return;
        if (Environment.CurrentManagedThreadId != installThread) { state.Reject("thread"); return; }
        try
        {
            var data = GlobalSaveData._loaded;
            var source = Source(panel.parentMenu, data);
            var id = Identify(panel);
            if (id.Slot is < 0 or >= Evidence.Count) { state.Reject("slot"); return; }
            if (after) state.End(source, id, data.campaigns[id.Slot]?.Pointer ?? IntPtr.Zero);
            else state.Begin(source, id);
        }
        catch (Exception) { state.Reject("reset"); }
    }

    private static void AfterLookup(GlobalSaveData __instance, int __0, int __1, CampaignSaveData __2, bool __result)
    {
        if (Environment.CurrentManagedThreadId != installThread ||
            active?.evidence is not { Reason: null, Reading: true } state) return;
        try { state.Lookup(__instance.Pointer, __0, __1, __result, __2?.Pointer ?? IntPtr.Zero); }
        catch (Exception) { state.Reject("query"); }
    }

    internal void Observe(UI.SaveSlotsMenu menu, GlobalSaveData data, long expectedRevision, long expectedBatch, int mask)
    {
        if (evidence.Reason != null) return;
        if (active != this || Environment.CurrentManagedThreadId != installThread) { evidence.Reject("inactive"); return; }
        try
        {
            var source = Source(menu, data);
            var panels = menu._saveDataPanels;
            var scroll = menu._scrollRect;
            var sample = new Evidence.Window(panels.Pointer, panels._version, CampaignProbePatches.MenuBatch(menu));
            int selected = scroll.SelectedIndex;
            if (source.Revision != expectedRevision || sample.Batch != expectedBatch ||
                !menu.isActiveAndEnabled || panels.Count != Evidence.Count || scroll._items.Count != Evidence.Count ||
                scroll.IsAnimating || !MenuProbeSnapshot.TryReadViewport(menu, out var viewport, out _, out _))
            { evidence.Reject("viewport"); return; }
            Span<Evidence.Row> rows = stackalloc Evidence.Row[Evidence.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                var panel = panels[i];
                var seen = MenuProbeSnapshot.TryReadSlot(panel, viewport, out var text, out _);
                if (seen == null || !CampaignProbePatches.MatchesSetup(menu, panel, i)) { evidence.Reject("setup"); return; }
                int? label = null;
                if (seen.Value)
                {
                    if (!int.TryParse(CampaignProbePatches.SlotNumber(text), out int number)) { evidence.Reject("label"); return; }
                    label = number;
                }
                rows[i] = new(Identify(panel), data.campaigns[i]?.Pointer ?? IntPtr.Zero, i, label);
            }
            if (source != Source(menu, data) || panels._version != sample.Version ||
                menu._saveDataPanels?.Pointer != sample.Panels || scroll.SelectedIndex != selected ||
                menu._scrollRect?.Pointer != scroll.Pointer || CampaignProbePatches.MenuBatch(menu) != sample.Batch)
            { evidence.Reject("changed"); return; }
            if (evidence.Observe(source, sample, rows, selected, mask))
                (owner, root, revision, batch, visible) = (menu, data, expectedRevision, expectedBatch, mask);
        }
        catch (Exception) { evidence.Reject("read"); }
    }

    internal bool TryConfirm(out RequestPanel panel)
    {
        panel = default;
        try
        {
            if (owner == null || root == null) return evidence.Reject("unobserved");
            Observe(owner, root, revision, batch, visible);
            return evidence.TryConfirm(out panel);
        }
        catch (Exception) { return evidence.Reject("confirm"); }
    }

    internal bool IsCurrent(RequestPanel panel)
    {
        if (Environment.CurrentManagedThreadId != installThread || active != this) return evidence.Reject("inactive");
        if (!evidence.Matches(panel, CampaignProbePatches.SelectionRevision)) return false;
        if (owner == null || root == null) return evidence.Reject("closed");
        Observe(owner, root, revision, batch, visible);
        return evidence.Matches(panel, CampaignProbePatches.SelectionRevision);
    }

    public void Dispose()
    {
        evidence.Reject("closed");
        if (active == this) active = null;
        owner = null;
        root = null;
    }
}
