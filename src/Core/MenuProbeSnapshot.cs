using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace KingdomThreeIslands.Core;

internal enum StorageBackend { Unknown, DotNetAgent, DummyAgent, PS4SaveManager, SwitchManager, Other }

/// <summary>只观察指定菜单的 UI，不以可见性推断输入或存档路由。</summary>
internal static class MenuProbeSnapshot
{
    // 只读已赋值的静态字段。托管包装类型是 IAgent，不能用它判断原生实现。
    internal static StorageBackend ReadBackend()
    {
        var agent = Filer.agent;
        if (agent is null) return StorageBackend.Unknown;
        var klass = IL2CPP.il2cpp_object_get_class(IL2CPP.Il2CppObjectBaseToPtrNotNull(agent));
        GC.KeepAlive(agent);
        if (klass == IntPtr.Zero) return StorageBackend.Unknown;
        var name = Marshal.PtrToStringUTF8(IL2CPP.il2cpp_class_get_name(klass));
        if (string.IsNullOrEmpty(name)) return StorageBackend.Unknown;
        var owner = IL2CPP.il2cpp_class_get_declaring_type(klass);
        if (owner != IntPtr.Zero)
        {
            var filer = IL2CPP.GetIl2CppClass("Assembly-CSharp.dll", "", "Filer");
            if (filer == IntPtr.Zero) return StorageBackend.Unknown;
            if (owner != filer) return StorageBackend.Other;
            return name switch
            {
                "DotNetAgent" => StorageBackend.DotNetAgent,
                "DummyAgent" => StorageBackend.DummyAgent,
                _ => StorageBackend.Other
            };
        }
        return Marshal.PtrToStringUTF8(IL2CPP.il2cpp_class_get_namespace(klass)) switch
        {
            null => StorageBackend.Unknown,
            "" when name == "PS4SaveManager" => StorageBackend.PS4SaveManager,
            "" when name == "SwitchManager" => StorageBackend.SwitchManager,
            _ => StorageBackend.Other
        };
    }

    // 当前 Interop 的 Engagement 无法满足单例基类的泛型约束，不能加载。
    internal static string ReadFlow() =>
        $"program={ReadState(() => ProgramDirector.state.ToString())}; " +
        $"loader={ReadState(ReadLoader)}; engagement=unavailable (unsupported probe); " +
        $"game={ReadState(ReadGame)}; timeScaleZero={ReadState(() => (Time.timeScale == 0f).ToString())}";

    private static string ReadState(Func<string> read)
    {
        try { return read(); }
        catch (Exception ex) { return $"unknown ({ex.GetType().Name})"; }
    }

    private static string ReadLoader()
    {
        var loader = Loader._Inst;
        return loader == null ? "unavailable" :
            $"[splash={loader.isShowingSplashScreens}, demoFlag={loader._isDemo}]";
    }

    private static string ReadGame()
    {
        var managers = Managers._Inst;
        var game = managers == null ? null : managers.game;
        if (game == null) return "unavailable";
        var intro = game._introSequence;
        return $"[state={game.state}, activeAndEnabled={game.isActiveAndEnabled}, playable={game.InPlayableState}, " +
            $"introComponent={(intro == null ? "unavailable" : intro.isActiveAndEnabled.ToString())}, " +
            $"inputDeviceIdentified={game._inputDeviceIdentified}, continueButtonPressed={game._continueButtonPressed}]";
    }

    internal static string ReadMenu(Menu menu, out bool slotsClosed)
    {
        var active = menu.isActiveAndEnabled;
        var slots = Visibility(menu.saveSlotsMenu);
        slotsClosed = IsClosed(slots);
        return $"menuMode={(active ? "active component candidate" : "inactive component metadata only")}; " +
            $"mainMenu={Visibility(menu.mainMenu)}; mainButtons={Visibility(menu.mainButtons)}; " +
            $"saveSlotsMenu={slots}; openPanel={Visibility(menu._openPanel)}; " +
            $"{ReadButton(nameof(menu.campaignButton), menu.campaignButton, active)}; " +
            $"{ReadButton(nameof(menu.newGamebutton), menu.newGamebutton, active)}; " +
            $"{ReadButton(nameof(menu.continueButton), menu.continueButton, active)}";
    }

    private static string ReadButton(string field, Button? button, bool menuActive)
    {
        if (button == null) return $"{field}=unavailable";
        var active = button.gameObject.activeInHierarchy;
        var metadata = $"name={Quote(button.name)}, activeInHierarchy={active}, interactable={button.interactable}";
        if (!menuActive || !button.isActiveAndEnabled)
        {
            var candidates = new List<string>();
            ReadLabels(button.transform, candidates, 0, metadataOnly: true);
            return $"{field}=[{metadata}, inactive candidate metadata only, storedTextCandidates={Labels(candidates)}]";
        }

        var visibility = Visibility(button.gameObject);
        var screenRect = "unknown";
        if (TryScreenRect(button.transform.TryCast<RectTransform>(), button.targetGraphic, out var rect))
            screenRect = FormattableString.Invariant($"({rect.xMin:F0},{rect.yMin:F0},{rect.width:F0},{rect.height:F0})");
        var labels = new List<string>();
        if (visibility == "visible-by-canvas-group")
            ReadLabels(button.transform, labels, 0, metadataOnly: false);
        return $"{field}=[{metadata}, visibility={visibility}, screenRect={screenRect}, " +
            $"labelCandidates={Labels(labels)}; not rendering proof]";
    }

    private static string Labels(List<string> labels) => labels.Count == 0 ? "unknown" : string.Join(",", labels);

    private static void ReadLabels(Transform node, List<string> labels, int depth, bool metadataOnly)
    {
        // 仅检查按钮子树：两层、每节点至多四个子项、最多三个标签。
        if (labels.Count >= 3) return;
        var text = node.GetComponent<Text>();
        if (text != null && (metadataOnly || (VisibleText(text) && Visibility(node.gameObject) == "visible-by-canvas-group" &&
            TryScreenRect(text.rectTransform, text, out var bounds) && OverlapsScreen(bounds))))
        {
            var value = text.text;
            if (!string.IsNullOrWhiteSpace(value)) labels.Add(Quote(value));
        }
        if (depth >= 2) return;
        for (var i = 0; i < Math.Min(node.childCount, 4) && labels.Count < 3; i++)
        {
            var child = node.GetChild(i);
            if (metadataOnly || child.gameObject.activeInHierarchy) ReadLabels(child, labels, depth + 1, metadataOnly);
        }
    }

    internal static bool TryReadViewport(UI.SaveSlotsMenu menu, out Rect bounds, out string status, out bool closed)
    {
        bounds = default;
        status = Visibility(menu.gameObject);
        closed = IsClosed(status);
        if (status != "visible-by-canvas-group") return false;
        var scroll = menu._scrollRect;
        var viewport = scroll == null ? null : scroll.viewport;
        if (viewport != null && Visibility(viewport.gameObject) == "visible-by-canvas-group" &&
            TryScreenRect(viewport, viewport.GetComponent<Graphic>(), out bounds) && OverlapsScreen(bounds)) return true;
        status = "viewport visibility unknown";
        return false;
    }

    // false 仅表示未通过可见检查，缺少组件或不能确认坐标时返回 null。
    internal static bool? TryReadSlot(SaveDataPanel? panel, Rect viewport, out string? label, out bool clipped)
    {
        label = null;
        clipped = false;
        if (panel == null) return null;
        var status = Visibility(panel.gameObject);
        if (status != "visible-by-canvas-group") return IsClosed(status) ? false : null;
        var slotNum = panel.SlotNum;
        var text = slotNum == null ? null : slotNum.TextComponent;
        var visible = CheckText(text);
        if (visible != true) return visible;
        status = Visibility(text!.gameObject);
        if (status != "visible-by-canvas-group") return IsClosed(status) ? false : null;
        if (!TryScreenRect(text.rectTransform, text, out var bounds)) return null;
        static ProbeSampling.Bounds Edges(Rect rect) => new(rect.xMin, rect.yMin, rect.xMax, rect.yMax);
        var fits = Edges(bounds).Fits(Edges(viewport), Screen.width, Screen.height, out clipped);
        if (fits != true) return fits;
        label = text.text;
        return !string.IsNullOrWhiteSpace(label);
    }

    private static bool VisibleText(Text? text)
    {
        try { return CheckText(text) == true && !string.IsNullOrWhiteSpace(text!.text); }
        catch (Exception) { return false; }
    }

    private static bool? CheckText(Text? text)
    {
        if (text == null) return null;
        if (!text.isActiveAndEnabled || !(text.color.a > 0.001f)) return false;
        var renderer = text.canvasRenderer;
        if (renderer == null) return null;
        if (renderer.cull) return false;
        var alpha = renderer.GetAlpha();
        var inherited = renderer.GetInheritedAlpha();
        if (!float.IsFinite(alpha) || !float.IsFinite(inherited)) return null;
        return alpha > 0.001f && inherited > 0.001f;
    }

    private static bool IsClosed(string status) => status is "inactive" or "hidden-by-canvas-group";

    private static string Visibility(CanvasGroup? group) => group == null ? "unavailable" : Visibility(group.gameObject);

    internal static bool IsLauncherVisible(CanvasGroup? root, GameObject? panel)
    {
        try
        {
            return root != null && root.isActiveAndEnabled && Visibility(root) == "visible-by-canvas-group" &&
                Visibility(panel) == "visible-by-canvas-group";
        }
        catch (Exception) { return false; }
    }

    private static string Visibility(GameObject? obj)
    {
        if (obj == null) return "unavailable";
        if (!obj.activeInHierarchy) return "inactive";
        Transform? node = obj.transform;
        if (node == null) return "unavailable";
        var alpha = 1f;
        for (var i = 0; node != null && i < 12; i++, node = node.parent)
        {
            var groups = node.GetComponents<CanvasGroup>();
            var ignoreParents = false;
            foreach (var group in groups)
            {
                if (group == null) return "unavailable";
                if (!group.isActiveAndEnabled) continue;
                var opacity = group.alpha;
                if (!float.IsFinite(opacity) || opacity < 0 || opacity > 1) return "unavailable";
                alpha *= opacity;
                ignoreParents |= group.ignoreParentGroups;
            }
            if (alpha <= 0.001f) return "hidden-by-canvas-group";
            if (ignoreParents) return "visible-by-canvas-group";
        }
        return node == null ? "visible-by-canvas-group" : "parent-chain-unconfirmed";
    }

    private static bool TryScreenRect(RectTransform? node, Graphic? graphic, out Rect bounds)
    {
        bounds = default;
        if (node == null) return false;
        var canvas = node.GetComponentInParent<Canvas>();
        var root = canvas == null ? null : canvas.rootCanvas;
        if (graphic != null)
        {
            var graphicCanvas = graphic.canvas;
            if (graphicCanvas == null || graphicCanvas.rootCanvas != root) return false;
        }
        // 只采用主屏 Overlay 坐标，不猜测相机、投影或其他显示器的坐标。
        if (root == null || !root.isActiveAndEnabled || root.renderMode != RenderMode.ScreenSpaceOverlay || root.targetDisplay != 0)
            return false;
        var rect = node.rect;
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        for (var i = 0; i < 4; i++)
        {
            var world = node.TransformPoint(new Vector3((i & 1) == 0 ? rect.xMin : rect.xMax,
                (i & 2) == 0 ? rect.yMin : rect.yMax, 0));
            var point = RectTransformUtility.WorldToScreenPoint(null, world);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        return float.IsFinite(bounds.width) && float.IsFinite(bounds.height) && bounds.width > 0 && bounds.height > 0;
    }

    private static bool OverlapsScreen(Rect rect) => rect.Overlaps(new Rect(0, 0, Screen.width, Screen.height));

    private static string Quote(string value) => $"\"{value[..Math.Min(value.Length, 80)].Replace('\r', ' ').Replace('\n', ' ')}\"";
}
