using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Attributes;
using KingdomThreeIslands.Adapters;
using UnityEngine;
using Viewport = KingdomThreeIslands.Hud.HudLayout.Viewport;

namespace KingdomThreeIslands.Hud;

[BepInPlugin("com.kingdom.campaignhud", "Kingdom Campaign HUD", "1.3.1")]
public sealed class HudPlugin : BasePlugin
{
    private CampaignOverlay? overlay;

    public override void Load()
    {
        var visible = Config.Bind("Display", "ShowOnStart", true,
            "Show the transparent population, map and ability overlay during gameplay. F6 toggles the overlay.").Value;
        overlay = AddComponent<CampaignOverlay>();
        overlay.StartHud(Log, visible);
    }

    public override bool Unload()
    {
        if (overlay != null)
        {
            overlay.StopHud();
            UnityEngine.Object.Destroy(overlay);
        }
        overlay = null;
        return true;
    }
}

public sealed class CampaignOverlay : MonoBehaviour
{
    private readonly HudController hud = new();
    public CampaignOverlay(IntPtr ptr) : base(ptr) { }

    [HideFromIl2Cpp]
    internal void StartHud(ManualLogSource source, bool visible) => hud.StartHud(source, visible);
    [HideFromIl2Cpp]
    internal void StopHud() => hud.StopHud();
    public void OnDestroy() => hud.StopHud();
    public void OnDisable() => hud.ResetView();
    public void Update() => hud.Update();
    public void OnGUI() => hud.OnGUI();
}

internal sealed class HudController
{
    private readonly HudLayout layout = new();
    private ManualLogSource? log;
    private (string Label, float X)[] points = [];
    private string[] population = [];
    private (int Scene, int Level) world;
    private long scanDue, frameDue;
    private bool failed, reported;
    private string? lastStage;
    private HudLayout.Map? first, second;
    private CampaignCooldowns.Slot[] primary = [], secondary = [];
    private CampaignPlayerStatus.Snapshot primaryStatus, secondaryStatus;
    private CampaignPlayerStatus.MountSample primaryMount, secondaryMount;
    private bool primaryPad, secondaryPad;
    private string calendar = "";
    private Viewport viewport;
    private GUIStyle? style;
    private GUIStyle? barStyle;
    private string leftArrow = "<", rightArrow = ">";
    private Font? fallback;

    internal void StartHud(ManualLogSource source, bool visible)
    {
        log = source;
        if (visible) layout.Toggle();
        log.LogInfo($"Campaign HUD ready. F6 panel, F7 map, Shift+F7 next page. ShowOnStart={visible}");
    }

    internal void StopHud()
    {
        log = null;
        ResetView();
        style = null;
        barStyle = null;
        if (fallback != null) UnityEngine.Object.Destroy(fallback);
        fallback = null;
    }

    internal void ResetView()
    {
        points = [];
        population = [];
        first = second = null;
        primary = secondary = [];
        primaryStatus = secondaryStatus = default;
        primaryMount = secondaryMount = default;
        primaryPad = secondaryPad = false;
        world = default;
        scanDue = frameDue = 0;
        layout.ResetPage();
    }

    private void Unavailable(string operation, Exception error)
    {
        ResetView();
        if (!failed) log?.LogWarning($"Campaign HUD unavailable stage={operation} method={error.TargetSite?.Name} error={error.GetType().Name} detail={error.Message.Replace('\r', ' ').Replace('\n', ' ')}");
        failed = true;
        frameDue = Environment.TickCount64 + 2500;
    }

    public void Update()
    {
        if (log == null) return;
        try
        {
            if (!Application.isFocused || ProgramDirector.state != ProgramDirector.State.RunningGame ||
                Managers._Inst?.game?.state is not (Game.State.Playing or Game.State.NetworkClientPlaying) ||
                Level.isGenerating || Time.timeScale <= 0)
            {
                if (first != null) ResetView();
                return;
            }
            bool toggle = Input.GetKeyDown(KeyCode.F6);
            if (toggle)
            {
                layout.Toggle();
                ResetView();
                log.LogInfo($"Campaign HUD panel visible={layout.Visible}");
            }
            if (!layout.Visible) return;
            bool mapKey = Input.GetKeyDown(KeyCode.F7);
            if (mapKey)
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                    layout.NextPage(Math.Max(first?.Pages ?? 1, second?.Pages ?? 1));
                else
                {
                    layout.ToggleMap();
                    points = [];
                    scanDue = 0;
                    log.LogInfo($"Campaign HUD map visible={layout.ShowMap}");
                }
            }
            long now = Environment.TickCount64;
            if (!mapKey && now < frameDue) return;
            if (!CampaignHudContext.TryRead(out var frame, out var stage))
            {
                if (lastStage != stage && !reported) log.LogInfo($"Campaign HUD waiting stage={stage}");
                lastStage = stage;
                ResetView();
                frameDue = now + 200;
                return;
            }
            var current = (frame.Scene, frame.Level);
            if (world != current)
            {
                ResetView();
                world = current;
                reported = false;
            }
            if (now >= scanDue)
            {
                scanDue = now + 2500;
                population = CampaignPopulation.Read(frame.Scene);
                if (layout.ShowMap) points = CampaignLandmarks.Read(frame.Scene);
                if (!CampaignHudContext.TryRead(out frame, out _) || (frame.Scene, frame.Level) != current)
                {
                    ResetView();
                    return;
                }
            }
            frameDue = now + 125;
            if ((second != null) != frame.SecondX.HasValue)
            {
                layout.ResetPage();
                primaryMount = secondaryMount = default;
                reported = false;
            }
            viewport = Viewport.Fit(Screen.width, Screen.height, frame.SecondX.HasValue);
            if (viewport.Scale <= 0) { ResetView(); return; }
            calendar = frame.Calendar;
            first = layout.Project(points, frame.PlayerX, viewport.Rows);
            second = frame.SecondX is float x ? layout.Project(points, x, viewport.Rows) : null;
            primary = frame.FirstPlayer != null ? CampaignCooldowns.Read(frame.FirstPlayer) : [];
            secondary = frame.SecondPlayer != null ? CampaignCooldowns.Read(frame.SecondPlayer) : [];
            primaryStatus = CampaignPlayerStatus.Read(frame.FirstPlayer, ref primaryMount);
            secondaryStatus = CampaignPlayerStatus.Read(frame.SecondPlayer, ref secondaryMount);
            primaryPad = frame.FirstPlayer != null && CampaignHudDevice.IsGamepad(frame.FirstPlayer);
            secondaryPad = frame.SecondPlayer != null && CampaignHudDevice.IsGamepad(frame.SecondPlayer);
        }
        catch (Exception error) { Unavailable("update", error); }
    }

    public void OnGUI()
    {
        if (log == null || first == null) return;
        var step = "font";
        try
        {
            if (Event.current?.type != EventType.Repaint) return;
            if (style == null || style.font == null) CreateStyle();
            if (style == null) return;
            step = "gui";
            var color = GUI.color;
            var content = GUI.contentColor;
            var matrix = GUI.matrix;
            int depth = GUI.depth;
            try
            {
                GUI.depth = -1000;
                GUI.matrix = Matrix4x4.identity;
                GUI.contentColor = Color.white;
                style.fontSize = Math.Max(1, Mathf.RoundToInt(15 * viewport.Scale));
                step = "panel";
                Draw(first, 0, second != null ? "P1  " : "", primaryStatus, primary, primaryPad);
                if (second != null) Draw(second, viewport.Height, "P2  ", secondaryStatus, secondary, secondaryPad);
            }
            finally
            {
                GUI.color = color;
                GUI.contentColor = content;
                GUI.matrix = matrix;
                GUI.depth = depth;
            }
            failed = false;
            if (!reported)
            {
                reported = true;
                log.LogInfo($"Campaign HUD drawn population={population.Length == 3} map={points.Length > 0} split={second != null} cjk={style.font != null && style.font.HasCharacter('岛')} transparent=true cooldowns={primary.Length}/{secondary.Length} gamepad={primaryPad}/{secondaryPad}");
            }
        }
        catch (Exception error) { Unavailable(step, error); }
    }

    private void CreateStyle()
    {
        var skin = GUI.skin;
        if (skin == null || skin.label == null) return;
        var font = skin.label.font ?? skin.font;
        if (font == null || !font.HasCharacter('岛'))
        {
            var fonts = Resources.FindObjectsOfTypeAll<Font>();
            for (int i = 0; i < fonts.Length; i++)
            {
                var candidate = fonts[i];
                if (candidate == null || !candidate.HasCharacter('岛')) continue;
                font = candidate;
                break;
            }
            if (font == null || !font.HasCharacter('岛'))
            {
                if (fallback == null) fallback = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 16);
                font = fallback;
            }
        }
        if (font == null) return;
        // A skin's label can carry its own normal or hover background.
        style = new GUIStyle { wordWrap = false, alignment = TextAnchor.MiddleLeft, font = font };
        (leftArrow, rightArrow) = font.HasCharacter('←') && font.HasCharacter('→') ? ("←", "→") :
            font.HasCharacter('◄') && font.HasCharacter('►') ? ("◄", "►") : ("<", ">");
        style.normal.textColor = Color.white;
        barStyle = new GUIStyle();
        barStyle.normal.background = Texture2D.whiteTexture;
    }

    private void Draw(HudLayout.Map map, int origin, string player, CampaignPlayerStatus.Snapshot status,
        CampaignCooldowns.Slot[] slots, bool pad)
    {
        float scale = viewport.Scale;
        float left = Viewport.Inset * scale, right = Screen.width - left;
        const int arrow = Viewport.Arrow, label = Viewport.Marker - arrow;
        var accent = new Color(1f, .85f, .5f);
        var ice = new Color(.62f, .9f, .88f);
        void Text(float x, int row, int width, string? value, Color color, bool alignRight = false)
        {
            if (string.IsNullOrEmpty(value)) return;
            float y = origin + (10 + row) * scale;
            float w = width * scale, h = Viewport.Line * scale;
            style!.alignment = alignRight ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            GUI.color = new Color(0, 0, 0, .85f);
            GUI.Label(new Rect(x + 1, y + 1, w, h), value, style);
            GUI.color = color;
            GUI.Label(new Rect(x, y, w, h), value, style);
        }
        Text(left, 0, 300, player + calendar, accent);
        Text(left, Viewport.Line, Viewport.Width, status.Wallet, Color.white);
        Text(left, 2 * Viewport.Line, Viewport.Width, status.Mount, ice);
        for (int i = 0; i < population.Length; i++)
            Text(left, (i + 3) * Viewport.Line, Viewport.Width, population[i], Color.white);
        int bottom = (int)(viewport.Height / scale) - (pad ? Viewport.Bottom : 36);
        for (int i = 0; i < Math.Min(3, slots.Length); i++)
        {
            var slot = slots[i];
            float x = left + (pad ? i == 2 ? 212 : 0 : 140 * i) * scale;
            int row = bottom - 10 + (pad && i == 1 ? 36 : 0);
            int width = pad ? 196 : 136;
            string key = pad ? i switch { 0 => "LB", 1 => "LT", _ => "RB" } : slot.Key;
            if (!slot.Equipped)
            {
                Text(x, row, width, $"{key} —", ice);
                continue;
            }
            if (!float.IsFinite(slot.Remaining) || !float.IsFinite(slot.Progress)) continue;
            bool ready = slot.Remaining <= .05f;
            string cooldown = ready ? "就绪" : $"{Math.Ceiling(slot.Remaining)}s";
            Text(x, row, width, $"{key} {slot.Name} {cooldown}", Color.white);
            float length = (width - 8) * scale;
            var line = new Rect(x, origin + (row + 31) * scale, length, Math.Max(1, 3 * scale));
            if (!ready)
            {
                GUI.color = new Color(.72f, .76f, .82f, .38f);
                GUI.Label(line, string.Empty, barStyle);
            }
            float fill = length * Math.Clamp(slot.Progress, 0f, 1f);
            if (fill > 0)
            {
                GUI.color = ready ? new Color(.38f, .93f, .69f) : accent;
                GUI.Label(new Rect(line.x, line.y, fill, line.height), string.Empty, barStyle);
            }
        }
        if (pad && slots.Length > 0) Text(left + 212 * scale, bottom + 26, 196, "RT 奔跑", ice);
        if (!layout.ShowMap) return;
        float mapLeft = Viewport.MapLeft * scale;
        if (map.Pages > 1) Text(left, Viewport.StatusRows * Viewport.Line, 74, $"{map.Page + 1}/{map.Pages}", ice);
        for (int i = 0; i < map.Left.Length; i++)
        {
            int y = i * Viewport.Line;
            Text(mapLeft, y, arrow, leftArrow, ice);
            Text(mapLeft + arrow * scale, y, label, map.Left[i], Color.white);
        }
        for (int i = 0; i < map.Right.Length; i++)
        {
            int y = i * Viewport.Line;
            Text(right - Viewport.Marker * scale, y, label, map.Right[i], Color.white, true);
            Text(right - arrow * scale, y, arrow, rightArrow, ice, true);
        }
    }
}
