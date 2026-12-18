namespace KingdomThreeIslands.Hud;

internal sealed class HudLayout
{
    internal readonly record struct Viewport(float Scale, int Rows, int Height)
    {
        internal const int Width = 320, Line = 20, StatusRows = 6;
        internal const int Inset = 12, Marker = 212, Arrow = 24, Bottom = 72, Gap = 16;
        internal const int MapLeft = Inset + Width + Gap;
        internal const int MinimumWidth = MapLeft + Marker * 2 + Gap + Inset;
        internal static Viewport Fit(int width, int height, bool split)
        {
            int h = split ? height / 2 : height;
            if (width <= 0 || h <= 0) return default;
            float scale = Math.Min(Math.Clamp(width / 1440f, .85f, 1.6f),
                Math.Min(width / (float)MinimumWidth, h / (StatusRows * Line + Bottom + 24f)));
            int rows = Math.Clamp((int)((h / scale - Bottom - 24) / Line), 3, 6);
            return new(scale, rows, h);
        }
    }

    internal sealed record Map(string[] Left, string[] Right, int Page, int Pages);
    internal bool Visible { get; private set; }
    internal bool ShowMap { get; private set; } = true;
    internal int Page { get; private set; }

    internal void ResetPage() => Page = 0;
    internal void Toggle() => Visible = !Visible;
    internal void ToggleMap()
    {
        if (!Visible) return;
        ShowMap = !ShowMap;
        ResetPage();
    }

    internal void NextPage(int pages)
    {
        if (Visible && ShowMap && pages > 0) Page = (Page + 1) % pages;
    }

    // 同一个世界快照，分别按两位玩家的水平距离分列。共享页号，较短的一侧循环回首页。
    internal Map Project((string Label, float X)[] points, float x, int rows)
    {
        if (rows <= 0 || !float.IsFinite(x)) throw new ArgumentOutOfRangeException();
        var sorted = points.Where(p => !string.IsNullOrWhiteSpace(p.Label) && float.IsFinite(p.X - x))
            .OrderBy(p => MathF.Abs(p.X - x)).ThenBy(p => p.Label, StringComparer.Ordinal).ToArray();
        var left = sorted.Where(p => p.X < x).ToArray();
        var right = sorted.Where(p => p.X >= x).ToArray();
        int pages = Math.Max(1, (Math.Max(left.Length, right.Length) + rows - 1) / rows);
        int page = Page % pages;
        string[] Labels((string Label, float X)[] side) => side.Skip(page * rows).Take(rows)
            .Select(p => Math.Abs(p.X - x) < .5f ? $"{p.Label}  身边" :
                FormattableString.Invariant($"{p.Label}  {MathF.Abs(p.X - x):0} 米")).ToArray();
        return new(Labels(left), Labels(right), page, pages);
    }
}
