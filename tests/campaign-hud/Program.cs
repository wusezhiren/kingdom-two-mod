using KingdomThreeIslands.Hud;
using V = KingdomThreeIslands.Hud.HudLayout.Viewport;

static void Check(bool condition)
{
    if (!condition) throw new InvalidOperationException("HUD layout regression");
}
var hud = new HudLayout();
Check(!hud.Visible && hud.ShowMap);
hud.ToggleMap();
Check(hud.ShowMap);
hud.Toggle();
(string Label, float X)[] points = [("主洞", -139), ("小门", -51), ("马厩", 5), ("野猪", 0),
    ("商人", 8), ("灯塔", 18), ("篝火", -5), ("异常", float.NaN), ("", 1)];
var a = hud.Project(points, 0, 2);
Check(a.Pages == 2 && a.Page == 0);
Check(a.Left.SequenceEqual(["篝火  5 米", "小门  51 米"]) && a.Right.SequenceEqual(["野猪  身边", "马厩  5 米"]));
var b = hud.Project(points, 10, 2);
Check(b.Left.SequenceEqual(["商人  2 米", "马厩  5 米"]) && b.Right.SequenceEqual(["灯塔  8 米"]));
hud.NextPage(3);
a = hud.Project(points, 0, 2);
Check(a.Page == 1 && a.Left.SequenceEqual(["主洞  139 米"]) && a.Right.SequenceEqual(["商人  8 米", "灯塔  18 米"]));
hud.NextPage(3);
Check(hud.Project(points, 0, 2).Page == 0 && hud.Project(points, 10, 2).Page == 2);
hud.NextPage(3);
Check(hud.Page == 0);
hud.ToggleMap();
hud.NextPage(3);
Check(!hud.ShowMap && hud.Visible && hud.Page == 0);
hud.Toggle();
hud.Toggle();
Check(!hud.ShowMap && hud.Visible);
hud.ToggleMap();
Check(hud.Project([], 0, 2) is { Pages: 1, Page: 0, Left.Length: 0, Right.Length: 0 });
foreach (var (width, height) in new[] { (320, 180), (640, 360), (1280, 720), (1537, 861), (3840, 2160) })
foreach (bool split in new[] { false, true })
{
    var size = V.Fit(width, height, split);
    Check(size.Scale > 0 && size.Rows is >= 3 and <= 6);
    Check((V.MapLeft + V.Marker) * size.Scale < width - (V.Inset + V.Marker) * size.Scale);
    Check((10 + Math.Max(V.StatusRows + 1, size.Rows) * V.Line + V.Bottom) * size.Scale <= size.Height);
    Check(size.Height * (split ? 2 : 1) <= height);
}
Console.WriteLine("PASS HUD controls, split player distances, paging, stale points and viewport bounds");
