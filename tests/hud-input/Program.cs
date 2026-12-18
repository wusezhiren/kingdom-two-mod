using BepInEx.Logging;
using KingdomThreeIslands.Hud;
using UnityEngine;
using Clock = KingdomThreeIslands.Hud.Environment;
using Context = KingdomThreeIslands.Adapters.CampaignHudContext;
using Landmarks = KingdomThreeIslands.Adapters.CampaignLandmarks;
using Population = KingdomThreeIslands.Adapters.CampaignPopulation;
using static UnityEngine.KeyCode;

var log = new ManualLogSource();
var hud = new HudController();
int checks = 0;
void Check(bool valid, string message)
{
    if (!valid) throw new InvalidOperationException(message);
    checks++;
}
static bool Has(string text) => GUI.Labels.Any(label => label.Text == text);
static bool Hidden() => GUI.Boxes.Count == 0 && GUI.Draws.Count == 0 && GUI.Bars.Count == 0 && GUI.Tracks.Count == 0;
static bool Near(float a, float b) => Math.Abs(a - b) < .01f;
static (int Context, int Population, int Landmarks) Reads() => (Context.Reads, Population.Scans.Count, Landmarks.Scans.Count);
static (Color, Color, Color, Matrix4x4, int) State() =>
    (GUI.color, GUI.backgroundColor, GUI.contentColor, GUI.matrix, GUI.depth);

void Frame(int ms = 0, KeyCode? down = null, KeyCode? held = null)
{
    Clock.TickCount64 += ms;
    Input.Down = down.HasValue ? [down.Value] : [];
    Input.Held = held.HasValue ? [held.Value] : [];
    hud.Update();
    GUI.Boxes.Clear();
    GUI.Bars.Clear();
    GUI.Tracks.Clear();
    GUI.Draws.Clear();
    var previous = State();
    Event.current.type = EventType.Layout;
    hud.OnGUI();
    if (!Hidden()) throw new InvalidOperationException("GUI drew during Layout");
    Event.current.type = EventType.Repaint;
    hud.OnGUI();
    if (previous != State()) throw new InvalidOperationException("GUI state leaked");
    if (GUI.ThrowOnDraw) return;
    if (log.Warnings.Count != 0) throw new InvalidOperationException(log.Warnings[0]);
    if (GUI.Boxes.Count != 0 || GUI.Draws.Count % 2 != 0 || GUI.Labels.Any(l =>
        l.Text is "左侧" or "右侧" || l.Text.Contains("F7") || l.Text.Contains("F6")))
        throw new InvalidOperationException("unexpected frame, title or hotkey");
    if (Context.Current.FirstPlayer == null && (GUI.Bars.Count != 0 || GUI.Tracks.Count != 0))
        throw new InvalidOperationException("unexpected background texture");
    for (int i = 0; i < GUI.Draws.Count; i += 2)
    {
        var shadow = GUI.Draws[i];
        var text = GUI.Draws[i + 1];
        if (!shadow.Shadow || text.Shadow || shadow.Text != text.Text || shadow.Align != text.Align ||
            text.Size <= 0 || text.Size != shadow.Size || shadow.Rect !=
            new Rect(text.Rect.x + 1, text.Rect.y + 1, text.Rect.width, text.Rect.height))
            throw new InvalidOperationException("missing one-pixel black shadow");
    }
}

hud.StartHud(log, false);
Landmarks.Points = Enumerable.Range(1, 11).Select(i => ($"地标{i}", (float)i)).ToArray();
Frame();
Frame(3000, F7);
Frame(3000, F7, LeftShift);
Check(Hidden() && Reads() == (0, 0, 0), "hidden panel should ignore F7 and skip all reads");
Frame(0, F6);
Check(Has("第1岛") && Has("人口 1") && Has("工匠") && Has("弓手") && Has("1/2") &&
    GUI.Labels.Count(l => l.Text == "→") == 6 && !Has("←") && Has("地标1  1 米") &&
    Has("地标6  6 米") && !Has("地标7  7 米"), "F6 show six markers");
Check(Reads() == (2, 1, 1), "one scan on opening with context recheck");
Frame(16, held: F6);
Check(Has("第1岛") && Reads() == (2, 1, 1), "holding F6 and frame throttle");
Frame(0, F7, LeftShift);
Check(Has("2/2") && Has("地标7  7 米") && Has("地标11  11 米") && !Has("地标6  6 米"), "left Shift+F7");
Frame(0, F7, RightShift);
Check(Has("1/2") && Has("地标1  1 米") && Landmarks.Scans.Count == 1, "right Shift+F7 wraps without a rescan");
Frame(0, F7);
Check(GUI.Labels.Count() == 4 && Has("工匠") && !Has("地标1  1 米"), "F7 collapse map");
Frame(2500, F7, LeftShift);
Check(Has("弓手") && !Has("→") && Landmarks.Scans.Count == 1, "collapsed map never scans landmarks");
Landmarks.Points = [("新地点", -9)];
Frame(0, F7);
Check(Has("新地点  9 米") && Landmarks.Scans.Count == 2, "expanding map reacquires landmarks immediately");
Landmarks.Points = [("野猪", 12)];
Context.Current = Context.Current with { PlayerX = -9 };
Frame(125);
Check(Has("新地点  身边") && Landmarks.Scans.Count == 2, "reproject cached points for player movement");
Frame(2375);
Check(!Has("新地点  身边") && Has("野猪  21 米") && Landmarks.Scans.Count == 3, "refresh after 2500 ms");
var before = Reads();
Frame(0, F6);
Frame(5000);
Check(Hidden() && Reads() == before, "F6 hides without background scans");
Frame(0, F6);
Check(Has("野猪  21 米") && Landmarks.Scans.Count == 4, "reopen immediately");

void Suspend(string reason, Action<bool> suspend)
{
    var prior = Reads();
    suspend(true);
    Frame(5000, F6);
    Frame(5000, F7);
    Check(Hidden() && Reads() == prior, $"{reason} must suppress input, scans and drawing");
    suspend(false);
    Frame();
    Check(Has("野猪  21 米") && Landmarks.Scans.Count == prior.Landmarks + 1, $"{reason} resume should reacquire");
}
Suspend("paused", paused => Time.timeScale = paused ? 0 : 1);
Suspend("lost focus", unfocused => Application.isFocused = !unfocused);
Suspend("menu", menu => ProgramDirector.state = menu ? ProgramDirector.State.Menu : ProgramDirector.State.RunningGame);
Suspend("generating", generating => Level.isGenerating = generating);
Suspend("game paused", paused => Managers._Inst.game.state = paused ? Game.State.Paused : Game.State.Playing);

Context.Ready = false;
Frame(125);
Check(Hidden(), "unavailable context drops previous frame");
Context.Ready = true;
Managers._Inst.game.state = Game.State.NetworkClientPlaying;
Context.Current = new(8, 102, 0, 20, "第2岛");
Landmarks.Points = [("商人", 5), ("山洞", -10), ("灯塔", 25)];
before = Reads();
Frame(200);
Check(Reads() == (before.Context + 2, before.Population + 1, before.Landmarks + 1) &&
    Landmarks.Scans[^1] == 8 && Population.Scans[^1] == 8, "split view shares one scene snapshot");
static GUI.Draw At(string text, bool bottom = false) =>
    GUI.Labels.Single(l => l.Text == text && l.Rect.y >= Screen.height / 2 == bottom);
Check(At("P2  第2岛", true).Rect.y == At("P1  第2岛").Rect.y + Screen.height / 2 &&
    At("商人  5 米").Align == TextAnchor.MiddleRight && At("商人  15 米", true).Align == TextAnchor.MiddleLeft &&
    At("山洞  10 米").Align == TextAnchor.MiddleLeft && At("灯塔  5 米", true).Align == TextAnchor.MiddleRight &&
    !Has("1/1"), "per-player side and distance");
Context.Current = Context.Current with { SecondX = null };
Frame(125);
Check(Has("第2岛") && !Has("商人  15 米"), "second player left");
Landmarks.Points = Enumerable.Range(1, 20).Select(i => ($"地点{i}", (float)i)).ToArray();
Frame(2500);
Frame(0, F7, LeftShift);
Check(Has("2/4"), "single view on a later page before rejoining");
Context.Current = Context.Current with { SecondX = 21 };
Frame(125);
Check(Has("地点1  1 米") && Has("地点20  1 米") &&
    GUI.Labels.Count(l => l.Text == "1/4") == 2, "rejoining resets both pages");
Context.Current = Context.Current with { PlayerX = 21, SecondX = 0 };
Frame(125);
Check(At("地点20  1 米").Align == TextAnchor.MiddleLeft &&
    At("地点1  1 米", true).Align == TextAnchor.MiddleRight,
    "crossing players keep their own directions");
Frame(0, F7, RightShift);
Context.Current = Context.Current with { SecondX = null };
Frame(125);
Check(Has("1/4") && Has("地点20  1 米"), "departing resets the remaining page");

Landmarks.DuringScan = () => Context.Current = new(9, 103, 0, null, "第3岛");
Frame(2500);
Check(Hidden(), "scene changed during scan");
Landmarks.DuringScan = null;
Landmarks.Points = [];
Frame();
Check(Has("第3岛") && GUI.Labels.Count() == 4 && Landmarks.Scans[^1] == 9, "discard stale landmarks and reacquire");
hud.StopHud();
before = Reads();
Frame(5000, F6);
Check(Hidden() && Reads() == before, "stopped controller should not react");
hud = new HudController();
hud.StartHud(log, true);
Frame();
Check(Has("第3岛") && Has("弓手"), "show on start");
var p1 = new Player { Status = new("金币 12  宝石 2", "坐骑体力 73/100"), Skills = [new("Q", "君主", 4.2f, .5f, true),
    new("W", "坐骑", 0, 1, false), new("E", "神器", 0, 1, true)] };
var p2 = new Player { Status = new("金币 37  宝石 4", "坐骑体力 19/100  疲惫"), Skills = [new("Q", "君主", 0, 0, false),
    new("W", "坐骑", 2, .25f, true), new("E", "神器", 8, 0, true)] };
Landmarks.Points = Enumerable.Range(1, 9).SelectMany(i =>
    new[] { ($"西{i}", -(float)i), ($"东{i}", (float)i) }).ToArray();
Context.Current = new(10, 104, 0, 0, "第4岛", p1, p2);
void CheckSkills(Player player, bool lower)
{
    int half = Screen.height / 2;
    bool pad = player.Gamepad;
    var labels = GUI.Labels.Where(l => (l.Rect.y >= half) == lower).ToArray();
    var bars = GUI.Bars.Where(b => (b.y >= half) == lower).ToArray();
    var tracks = GUI.Tracks.Where(b => (b.y >= half) == lower).ToArray();
    var calendar = At(lower ? "P2  第4岛" : "P1  第4岛", lower).Rect;
    float scale = calendar.height / 20;
    var q = At((pad ? "LB" : "Q") + (lower ? " —" : " 君主 5s"), lower).Rect;
    var w = At((pad ? "LT" : "W") + (lower ? " 坐骑 2s" : " —"), lower).Rect;
    var e = At((pad ? "RB" : "E") + (lower ? " 神器 8s" : " 神器 就绪"), lower).Rect;
    Check(Near(At(player.Status.Wallet, lower).Rect.y, calendar.y + 20 * scale) &&
        Near(At(player.Status.Mount, lower).Rect.y, calendar.y + 40 * scale),
        "same wallet and mount rows relative to the player's viewport");
    Check(GUI.Boxes.Count == 0 && bars.Concat(tracks).All(b => b.y > calendar.y + 120 * scale),
        "transparent statistics area contains only text and one-pixel shadows");
    Check(labels.Count(l => l.Text.Split(' ')[0] is "LB" or "LT" or "RB" or "RT" or "Q" or "W" or "E")
        == (pad ? 4 : 3), "only current player's device labels");
    var lastMarker = labels.Where(l => l.Text == "←").Max(l => l.Rect.y + l.Rect.height);
    float gap = ((lower ? Screen.height : half) - q.y) / scale;
    Check(q.x == calendar.x && q.y > lastMarker && gap >= (pad ? 72 : 36) - .01f &&
        gap < (pad ? 73 : 37) + .01f, "skill rows clear the map with device-specific bottom inset");
    if (pad)
    {
        var rt = At("RT 奔跑", lower).Rect;
        Check(q.x == w.x && e.x == rt.x && q.y == e.y && w.y == rt.y &&
            q.x + q.width <= e.x && w.x + w.width <= rt.x &&
            Near(w.y - q.y, 36 * scale), "LB/RB above LT/RT in two columns");
        Check(!bars.Any(b => b.x == rt.x && b.y >= rt.y), "sprint never draws a cooldown");
    }
    else
        Check(q.y == w.y && w.y == e.y && q.x + q.width <= w.x && w.x + w.width <= e.x,
            "keyboard keeps three columns");
    bool Filled(Rect key, float fraction) => bars.Count(b => Near(b.x, key.x) &&
        Near(b.y, key.y + 21 * scale) && Near(b.width, (key.width - 8 * scale) * fraction) &&
        Near(b.height, 3 * scale)) == 1;
    Check(lower ? bars.Length == 1 && Filled(w, .25f) :
        bars.Length == 2 && Filled(q, .5f) && Filled(e, 1), "independent progress inside cooldown tracks");
    bool Track(Rect key) => tracks.Any(b => Near(b.x, key.x) && Near(b.y, key.y + 21 * scale) &&
        Near(b.width, key.width - 8 * scale));
    Check(lower ? tracks.Length == 2 && Track(w) && Track(e) :
        tracks.Length == 1 && Track(q), "cooling skills keep a visible track even at zero progress");
}
foreach (var (width, height) in new[] { (1440, 720), (640, 360), (1024, 400), (1920, 1080), (3840, 2160) })
{
    Screen.width = width;
    Screen.height = height;
    p1.Gamepad = p2.Gamepad = false;
    Frame(2500);
    int half = height / 2;
    Check(GUI.Draws.Select(d => d.Rect).Concat(GUI.Bars).Concat(GUI.Tracks).All(r =>
        r.x >= 0 && r.x + r.width <= width && r.y >= 0 &&
        r.y + r.height <= (r.y < half ? half : height)), "draws must stay inside each viewport");
    Check(GUI.Bars.Count == 3 && Near(GUI.Bars[0].width * 2, GUI.Bars[1].width) &&
        Near(GUI.Bars[2].width * 4, GUI.Bars[1].width), "single fill per equipped skill with positive progress");
    foreach (bool lower in new[] { false, true })
    {
        var labels = GUI.Labels.Where(l => (l.Rect.y >= half) == lower).ToArray();
        var calendar = At(lower ? "P2  第4岛" : "P1  第4岛", lower).Rect;
        var west = At("西1  1 米", lower);
        var east = At("东1  1 米", lower);
        var left = labels.Where(l => l.Text == "←").OrderBy(l => l.Rect.y).ToArray();
        var right = labels.Where(l => l.Text == "→").OrderBy(l => l.Rect.y).ToArray();
        Check(left.Length is >= 3 and <= 6 && right.Length == left.Length, "adaptive row limit");
        var arrow = left[0].Rect;
        var tip = right[0].Rect;
        var archers = At("弓手", lower).Rect;
        Check(arrow.x > archers.x + archers.width && arrow.y == calendar.y && arrow.y == west.Rect.y &&
            Near(arrow.x + arrow.width, west.Rect.x) && west.Align == TextAnchor.MiddleLeft &&
            left[0].Align == TextAnchor.MiddleLeft, "left arrow beside the player statistics");
        Check(Near(width - tip.x - tip.width, calendar.x) && Near(east.Rect.x + east.Rect.width, tip.x) &&
            tip.y == arrow.y && east.Rect.y == tip.y && east.Align == TextAnchor.MiddleRight &&
            right[0].Align == TextAnchor.MiddleRight && west.Rect.x + west.Rect.width < east.Rect.x,
            "right markers align above the viewport and remain separate from the left markers");
        CheckSkills(lower ? p2 : p1, lower);
    }
    var scans = Reads();
    foreach (var (firstPad, secondPad) in new[] { (false, true), (true, true), (true, false), (false, false) })
    {
        p1.Gamepad = firstPad;
        p2.Gamepad = secondPad;
        Frame(125);
        CheckSkills(p1, false);
        CheckSkills(p2, true);
        Check(Reads().Population == scans.Population && Reads().Landmarks == scans.Landmarks,
            "switch devices without a scene rescan");
        Check(GUI.Draws.Select(d => d.Rect).Concat(GUI.Bars).Concat(GUI.Tracks).All(r => r.x >= 0 && r.x + r.width <= width &&
            r.y >= 0 && r.y + r.height <= (r.y < half ? half : height)), "device switch preserves viewport bounds");
    }
}
Screen.width = 1440;
Screen.height = 720;
var p2Initial = p2.Status;
p2.Status = p2.Status with { Mount = "坐骑体力 28/100  恢复中" };
p2.Skills[2] = new("E", "神器", 4, .5f, true);
Frame(125);
Check(!Has(p2Initial.Mount) && At(p2.Status.Mount, true).Text == p2.Status.Mount &&
    Has("E 神器 4s") && GUI.Bars.Count == 4 && GUI.Tracks.Count == 3,
    "P2 mount recovery and artifact progress refresh independently");
p2.Skills[2] = new("E", "神器", 0, 1, true);
Frame(125);
Check(At("E 神器 就绪", true).Text == "E 神器 就绪" && GUI.Tracks.Count == 2, "P2 cooldown becomes ready");
p2.Skills[2] = new("E", "神器", 8, 0, true);
Frame(125);
Check(At("E 神器 8s", true).Text == "E 神器 8s" && GUI.Tracks.Count == 3 &&
    GUI.Bars.Count == 3, "P2 next cast resets the visible cooldown");
var dlcArtifacts = new[]
{
    "雷锤", "海拉", "号角", "洛基", "锻锤", "神杖",
    "神弓", "蛇盾", "日杖", "亡书", "连枷", "月杖"
};
foreach (string artifact in dlcArtifacts)
{
    p1.Gamepad = false;
    p2.Gamepad = true;
    p1.Skills[2] = new("E", artifact, 5, .5f, true);
    p2.Skills[2] = new("E", artifact, 3, .25f, true);
    Frame(125);
    Check(Has($"E {artifact} 5s") && Has($"RB {artifact} 3s") &&
        GUI.Bars.Count(b => b.y < Screen.height / 2) == 2 &&
        GUI.Bars.Count(b => b.y >= Screen.height / 2) == 2,
        $"independent controller prompt and cooldown for DLC artifact {artifact}");
}
p1.Skills[2] = new("E", "神器", 0, 1, true);
Context.Current = Context.Current with { SecondX = null, SecondPlayer = null };
Frame(125, F7);
Check(!Has("←") && GUI.Bars.Count == 2 && Has("W —") && !Has("E 神器 8s") &&
    !Has(p2.Status.Wallet) && !Has(p2.Status.Mount) && Has(p1.Status.Mount) &&
    GUI.Bars.All(b => b.y > 660), "leaving split clears P2 while P1 status persists with map hidden");
p1.Skills[0] = new("Q", "君主", 0, 1, true);
Frame(125);
Check(Has("Q 君主 就绪") && GUI.Bars[0].width == GUI.Bars[1].width, "cooldown refreshed before next scene scan");
Frame(0, F6);
Check(Hidden(), "F6 also hides cooldowns");
Context.Current = Context.Current with { FirstPlayer = null! };
foreach (var (missing, left, right) in new[] { ("←", "◄", "►"), ("→►", "<", ">") })
{
    hud.StopHud();
    GUI.skin.font.missing = missing;
    hud = new HudController();
    hud.StartHud(log, true);
    Frame();
    Check(Has(left) && Has(right) && !Has("←") && !Has("→"), "paired fallback for missing glyphs");
}
GUI.ThrowOnDraw = true;
Frame();
Check(log.Warnings.Count == 1 && Hidden(), "restore GUI state on draw failure");
hud.StopHud();
Console.WriteLine($"PASS: {checks} HUD controller checks for input, pause, focus, scans, split rendering, device changes and cooldowns");
