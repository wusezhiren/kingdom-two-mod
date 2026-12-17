using BepInEx.Logging;
using HarmonyLib;
using KingdomThreeIslands.Patches;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace KingdomThreeIslands.Core;

// Native panels in an isolated, non-interactive canvas. No menu lifecycle, no live EventSystem selection.
internal sealed class NativeSlotView(ManualLogSource log, GlobalSaveData? restart) : IDisposable
{
    private GameObject? root;
    private static Transform? isolation;
    private static bool AllowSelection(GameObject __0) =>
        isolation == null || __0 == null || !__0.transform.IsChildOf(isolation);
    private UI.SaveSlotsMenu? menu;
    private readonly int[] targets = [0, 2, 4, 6, 8, 9, 0, 9, 0];
    private int step = -1;
    internal bool Finished => step >= targets.Length;
    private readonly (IntPtr Pointer, int Id)[] panels = new (IntPtr, int)[10];
    private IntPtr list;
    private int version;
    private bool SamePanels()
    {
        if (menu == null || revision != CampaignProbePatches.SelectionRevision) return false;
        var current = menu._saveDataPanels;
        if (current == null || current.Pointer != list || current._version != version || current.Count != panels.Length)
            return false;
        for (int i = 0; i < panels.Length; i++)
        {
            var panel = current[i];
            if (panel == null || panels[i] != (panel.Pointer, panel.GetInstanceID()) ||
                !CampaignProbePatches.MatchesSetup(menu, panel, i)) return false;
        }
        return current._version == version && revision == CampaignProbePatches.SelectionRevision;
    }

    internal bool Mapped => Finished && mappedSlots == 1023 && SamePanels() && menu!._scrollRect.SelectedIndex == 0 &&
        MenuProbeSnapshot.TryReadViewport(menu, out var viewport, out _, out _) &&
        MenuProbeSnapshot.TryReadSlot(menu._saveDataPanels[0], viewport, out var text, out _) == true &&
        CampaignProbePatches.SlotNumber(text) == "1" && CampaignProbePatches.SelectionRevision == revision;
    private int mappedSlots;
    private long due;
    private PanelContent[]? readbackContents;
    private float lastX;
    private int stableFrames;
    private string stage = "source";
    private readonly long revision = CampaignProbePatches.SelectionRevision;
    private void Note(string text) => CampaignProbePatches.TryLog(log, LogLevel.Info, "Slot view copy " + text);

    internal void Tick()
    {
        if (step >= targets.Length || Environment.TickCount64 < due) return;
        try
        {
            if (CampaignProbePatches.SelectionRevision != revision) throw new InvalidOperationException();
            if (step == -1)
            {
                Build();
                step = 0;
                due = Environment.TickCount64 + 900;
                return;
            }
            var scroll = menu!._scrollRect;
            if (stage != "sample")
            {
                stage = "scroll";
                scroll.SetToIndex(targets[step], false);
                stableFrames = 0;
                lastX = float.NaN;
                due = Environment.TickCount64 + (step is 6 or 7 ? 70 : 1000);
                stage = "sample";
                return;
            }
            if (step is not (6 or 7))
            {
                float x = scroll.content.anchoredPosition.x;
                stableFrames = !scroll.IsAnimating && Math.Abs(x - lastX) < .01f ? stableFrames + 1 : 0;
                lastX = x;
                if (stableFrames < 3 && Environment.TickCount64 - due < 1500) return;
                if (stableFrames < 3) throw new TimeoutException();
            }
            int budget = 10;
            var sample = CampaignProbePatches.ReadSlotMenu(menu, ref budget);
            Note($"step={step} target={targets[step]} selected={scroll.SelectedIndex} x={scroll.content.anchoredPosition.x:F0} " + sample);
            if (!SamePanels() || scroll.SelectedIndex != targets[step] || !MenuProbeSnapshot.TryReadViewport(menu, out var bounds, out _, out _))
                throw new InvalidDataException();
            for (int i = 0; i < 10; i++)
            {
                var panel = menu._saveDataPanels[i];
                var visible = MenuProbeSnapshot.TryReadSlot(panel, bounds, out var text, out _);
                if (visible == null || (visible == false && i == targets[step])) throw new InvalidDataException();
                if (visible == false) continue;
                if (CampaignProbePatches.SlotNumber(text) != (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))
                    throw new InvalidDataException();
                if (readbackContents != null && Content(panel) != readbackContents[i]) throw new InvalidDataException();
                mappedSlots |= 1 << i;
            }
            stage = "next";
            step++;
            if (step == targets.Length)
            {
                if (!Mapped) throw new InvalidDataException();
                Note("finished");
            }
        }
        catch (Exception e)
        {
            Note($"failed stage={stage} error={e.GetType().Name}");
            Dispose();
        }
    }

    private void Build()
    {
        var source = Object.FindObjectsByType<UI.SaveSlotsMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None).Single();
        if (source.gameObject.activeInHierarchy || source._scrollRect == null) throw new InvalidOperationException();
        stage = "canvas";
        root = new GameObject("IsolatedSlotView");
        root.SetActive(false);
        var rect = root.AddComponent<RectTransform>();
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        var scale = root.AddComponent<CanvasScaler>();
        scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        var originalScale = source.GetComponentInParent<CanvasScaler>(true);
        var reference = originalScale == null ? Vector2.zero : originalScale.referenceResolution;
        Note($"nativeReference={reference.x}x{reference.y}");
        scale.referenceResolution = reference.x is > 0 and < 1080 ? reference : new Vector2(640, 360);
        var group = root.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        stage = "clone";
        var clone = Object.Instantiate(source.gameObject, rect, false);
        menu = clone.GetComponent<UI.SaveSlotsMenu>();
        menu.enabled = false;
        var scroll = menu._scrollRect;
        if (scroll.Pointer == source._scrollRect.Pointer || !scroll.transform.IsChildOf(rect) ||
            !scroll.content.IsChildOf(rect) || !scroll.viewport.IsChildOf(rect)) throw new InvalidOperationException();
        foreach (var raycaster in clone.GetComponentsInChildren<GraphicRaycaster>(true)) raycaster.enabled = false;
        var cg = clone.GetComponent<CanvasGroup>();
        if (cg != null) { cg.alpha = 1; cg.blocksRaycasts = false; cg.interactable = false; }
        menu._saveDataPanels = new Il2CppSystem.Collections.Generic.List<SaveDataPanel>();
        if (!menu._backButton.transform.IsChildOf(rect)) throw new InvalidOperationException();
        var isolated = new GameObject("SlotViewEvents");
        isolated.SetActive(false);
        isolated.transform.SetParent(rect, false);
        menu._eventSystem = isolated.AddComponent<UnityEngine.EventSystems.EventSystem>();
        var templates = menu._saveSlotTemplates;
        Note($"templates={templates.Length}");
        stage = "activate";
        clone.SetActive(true);
        root.SetActive(true);
        Canvas.ForceUpdateCanvases();
        stage = "scroll init";
        if (!scroll.isActiveAndEnabled) throw new InvalidOperationException();
        scroll._items ??= new Il2CppSystem.Collections.Generic.List<RectTransform>();
        if (scroll._items.Count != 0) throw new InvalidOperationException();
        stage = "native update";
        var hooks = new Harmony("com.kingdom.threeislands.test.selection");
        try
        {
            isolation = rect;
            hooks.Patch(AccessTools.DeclaredMethod(typeof(UnityEngine.EventSystems.EventSystem), "SetSelectedGameObject",
                new[] { typeof(GameObject), typeof(UnityEngine.EventSystems.BaseEventData) }),
                prefix: new HarmonyMethod(typeof(NativeSlotView), nameof(AllowSelection)));
            menu.UpdateSlots();
        }
        finally { isolation = null; hooks.UnpatchSelf(); }
        foreach (var button in clone.GetComponentsInChildren<Button>(true)) button.enabled = false;
        Note($"panels={menu._saveDataPanels.Count} items={scroll._items.Count}");
        if (menu._saveDataPanels.Count != 10 || scroll._items.Count != 10) throw new InvalidDataException();
        list = menu._saveDataPanels.Pointer;
        version = menu._saveDataPanels._version;
        for (int i = 0; i < panels.Length; i++)
        {
            var panel = menu._saveDataPanels[i];
            panels[i] = (panel.Pointer, panel.GetInstanceID());
        }
        if (!SamePanels()) throw new InvalidDataException();
        if (restart != null) CompareReadback(restart);
        scroll.SetToIndex(9, false);
        Note("ready");
    }

    private sealed record PanelContent(bool Continue, bool Empty, string Difficulty, string Unlocked, string Completed);
    private static PanelContent Content(SaveDataPanel panel) => new(panel.ContinueGamePanel.activeSelf,
        panel.NewGamePanel.activeSelf, panel.DifficultyText.text, panel.LandsUnlockedText.text, panel.LandsCompletedText.text);

    // Only one synchronous lookup within the isolated panel's ResetUI. Do not swap the loaded singleton.
    private sealed record ReadScope(IntPtr Live, IntPtr Original, int Index, CampaignSaveData Replacement)
    {
        internal int Calls, Matches;
    }
    [ThreadStatic] private static ReadScope? reading;
    private static void PanelLookup(GlobalSaveData __instance, int __0, int __1, ref CampaignSaveData __2, bool __result)
    {
        if (reading is not { } scope) return;
        scope.Calls++;
        if (!__result || __instance.Pointer != scope.Live || __0 != scope.Index || __1 != 0 ||
            __2?.Pointer != scope.Original || ++scope.Matches != 1) return;
        __2 = scope.Replacement;
    }

    private void CompareReadback(GlobalSaveData copy)
    {
        stage = "readback binding";
        var data = GlobalSaveData._loaded;
        var list = data.campaigns;
        int version = list._version;
        if (copy.Pointer == data.Pointer || copy.campaigns.Pointer == list.Pointer || list.Count != 10 ||
            copy.campaigns.Count != 10 || reading != null || root == null || menu == null) throw new InvalidDataException();
        var before = Enumerable.Range(0, 10).Select(i => Content(menu._saveDataPanels[i])).ToArray();
        var original = Enumerable.Range(0, 10).Select(i => list[i].Pointer).ToArray();
        var after = new PanelContent[10];
        var hooks = new Harmony("com.kingdom.threeislands.test.panelreadback");
        try
        {
            isolation = root.transform;
            hooks.Patch(AccessTools.DeclaredMethod(typeof(UnityEngine.EventSystems.EventSystem), "SetSelectedGameObject",
                new[] { typeof(GameObject), typeof(UnityEngine.EventSystems.BaseEventData) }),
                prefix: new HarmonyMethod(typeof(NativeSlotView), nameof(AllowSelection)));
            hooks.Patch(AccessTools.DeclaredMethod(typeof(GlobalSaveData), nameof(GlobalSaveData.TryGetCampaign),
                new[] { typeof(int), typeof(int), typeof(CampaignSaveData).MakeByRefType() }),
                postfix: new HarmonyMethod(typeof(NativeSlotView), nameof(PanelLookup)));
            for (int i = 0; i < after.Length; i++)
            {
                var panel = menu._saveDataPanels[i];
                var row = copy.campaigns[i];
                if (!SamePanels() || !panel.transform.IsChildOf(root.transform) || original.Contains(row.Pointer) ||
                    !copy.TryGetCampaign(i, 0, out var found) || found?.Pointer != row.Pointer) throw new InvalidDataException();
                stage = "readback lookup";
                var scope = new ReadScope(data.Pointer, original[i], i, row);
                try { reading = scope; panel.ResetUI(false); }
                finally { reading = null; }
                if (scope.Calls != 1 || scope.Matches != 1)
                {
                    stage = $"readback lookup index={i} calls={scope.Calls} matched={scope.Matches}";
                    throw new InvalidDataException();
                }
                stage = "readback labels";
                after[i] = Content(panel);
                if (i > 0 && after[i] != before[i]) throw new InvalidDataException();
            }
        }
        finally { isolation = null; hooks.UnpatchSelf(); }
        stage = "readback first";
        if (!after[0].Continue || after[0].Empty || string.IsNullOrWhiteSpace(after[0].Difficulty) ||
            string.IsNullOrWhiteSpace(after[0].Unlocked) || string.IsNullOrWhiteSpace(after[0].Completed)) throw new InvalidDataException();
        stage = "readback isolation";
        if (!SamePanels() || GlobalSaveData._loaded?.Pointer != data.Pointer || data.campaigns.Pointer != list.Pointer ||
            list._version != version || original.Where((ptr, i) => list[i].Pointer != ptr ||
                !data.TryGetCampaign(i, 0, out var row) || row?.Pointer != ptr).Any()) throw new InvalidDataException();
        readbackContents = after;
        Note("readback queries=10/10 firstPopulated=true sameTailLabels=9/9 liveRefsStable=true");
    }

    public void Dispose()
    {
        mappedSlots = 0;
        step = targets.Length;
        if (root != null) { root.SetActive(false); Object.Destroy(root); }
        root = null;
        menu = null;
    }
}
