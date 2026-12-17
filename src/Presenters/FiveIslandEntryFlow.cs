namespace KingdomThreeIslands.Presenters;

// 以下状态转换不依赖 Unity 或存档对象。
internal enum FiveIslandEntryPage { Closed, Entry, Confirm, Preview }

internal sealed class FiveIslandPreviewSession
{
    internal string ModeId => "kingdomthreeislands.independent-five-island";
    internal int IslandCount => 5;
    internal int UiSlot => 1;
    // 仅面板层已实证；不提供持久化索引，映射仍未验证。
    internal int PanelSlot => 0;
    internal bool PersistMappingVerified => false;
}

internal sealed class FiveIslandEntryFlow
{
    internal FiveIslandEntryPage Page { get; private set; }
    internal FiveIslandPreviewSession? Session { get; private set; }

    private IntPtr _homeSelector, _homePanel;
    private long _selectionRevision;
    internal bool LauncherVisible => _homePanel != IntPtr.Zero;
    internal bool LauncherKeysEnabled { get; private set; }
    internal bool Choosing => CurrentChoice != null;
    internal int Difficulty => CurrentChoice?.Difficulty ?? 2;

    // 仅表示本次入口选择。关闭、改选后再选回相同难度也必须重新确认；不证明存档映射。
    internal sealed class Choice(int difficulty)
    {
        internal int Difficulty { get; } = difficulty;
    }
    internal Choice? CurrentChoice { get; private set; }

    private void Select(bool choosing, int difficulty = 2)
    {
        if (Choosing == choosing && Difficulty == difficulty) return;
        CurrentChoice = choosing ? new Choice(difficulty) : null;
    }

    internal enum Target { None, Open, Peace, Easy, Normal, Hard, Curse, Back }
    internal readonly struct Layout
    {
        internal readonly float Scale, X, Width, Height;
        internal Layout(int w, int h, bool choosing)
        {
            Scale = Math.Min(2f, Math.Min(w / 640f, h / 900f));
            Width = choosing ? 346 : 208;
            Height = choosing ? 194 : 70;
            X = w - (Width + 20) * Scale;
        }

        internal static (int x, int y, int w, int h) Bounds(Target target) => target switch
        {
            Target.Open => (0, 0, 208, 70),
            Target.Back => (15, 139, 84, 38),
            _ => (15 + 64 * (target - Target.Peace), 78, 60, 42)
        };

        internal Target Hit(float x, float y, bool choosing)
        {
            for (var t = choosing ? Target.Peace : Target.Open; t <= (choosing ? Target.Back : Target.Open); t++)
            {
                var b = Bounds(t);
                if (x >= X + b.x * Scale && x < X + (b.x + b.w) * Scale &&
                    y >= (20 + b.y) * Scale && y < (20 + b.y + b.h) * Scale) return t;
            }
            return Target.None;
        }
    }

    private int _width, _height;
    private Target _last;
    private long _entered;
    internal Target Pending { get; private set; }
    internal float Progress { get; private set; }

    private void ResetHover()
    {
        _width = _height = 0;
        _last = Pending = Target.None;
        Progress = 0;
    }

    // 首帧只记录当前目标；必须观察到进入边沿，不靠鼠标在目标内抖动解锁。
    internal Target Hover(int w, int h, float x, float y, long now)
    {
        if (!LauncherVisible || Page != FiveIslandEntryPage.Closed || w <= 0 || h <= 0 ||
            !(x >= 0 && x < w && y >= 0 && y < h))
        {
            ResetHover();
            return Target.None;
        }
        var hit = new Layout(w, h, Choosing).Hit(x, y, Choosing);
        if (w != _width || h != _height || hit != _last)
        {
            Pending = w == _width && h == _height ? hit : Target.None;
            (_width, _height, _last, _entered) = (w, h, hit, now);
            Progress = 0;
        }
        if (Pending == Target.None) return Target.None;
        Progress = Math.Clamp((now - _entered) / 700f, 0, 1);
        if (Progress < 1) return Target.None;
        if (hit is Target.Open or Target.Back) Select(hit == Target.Open);
        else Select(true, hit - Target.Peace);
        ResetHover();
        _width = w;
        _height = h;
        _last = new Layout(w, h, Choosing).Hit(x, y, Choosing);
        return hit;
    }

    internal void SetHome(IntPtr selector, IntPtr panel, bool visible, bool hotkeys, long selectionRevision = 0)
    {
        if (!visible || selector == IntPtr.Zero || panel == IntPtr.Zero || Page != FiveIslandEntryPage.Closed)
            selector = panel = IntPtr.Zero;
        if (_selectionRevision != selectionRevision || hotkeys != LauncherKeysEnabled ||
            panel == IntPtr.Zero || selector != _homeSelector || panel != _homePanel)
        {
            ResetHover();
            Select(false);
        }
        _selectionRevision = selectionRevision;
        _homeSelector = selector;
        _homePanel = panel;
        LauncherKeysEnabled = LauncherVisible && hotkeys;
    }

    internal void HandleLauncherKeys(bool alpha5, bool keypad5, bool lower, bool higher)
    {
        if (!LauncherKeysEnabled || Page != FiveIslandEntryPage.Closed) return;
        if (alpha5 || keypad5)
        {
            ResetHover();
            Select(!Choosing);
        }
        else if (Choosing && lower != higher)
            Select(true, Math.Clamp(Difficulty + (higher ? 1 : -1), 0, 4));
    }

    private IntPtr _selector;
    private IntPtr _panel;
    private int _screen;

    internal void Invalidate(IntPtr selector)
    {
        if (_selector == selector) Close();
    }

    internal bool IsCurrent(FiveIslandPreviewSession? candidate) =>
        candidate is not null && ReferenceEquals(candidate, Session);

    internal void HandleKeys(IntPtr selector, int screen, IntPtr panel, bool advancePressed, bool cancelPressed)
    {
        if (cancelPressed || selector == IntPtr.Zero || panel == IntPtr.Zero ||
            (Page != FiveIslandEntryPage.Closed && (_selector != selector || _screen != screen || _panel != panel)))
        {
            Close();
            return;
        }
        if (!advancePressed) return;

        switch (Page)
        {
            case FiveIslandEntryPage.Closed:
                Select(false);
                _selector = selector;
                _screen = screen;
                _panel = panel;
                Page = FiveIslandEntryPage.Entry;
                break;
            case FiveIslandEntryPage.Entry:
                Page = FiveIslandEntryPage.Confirm;
                break;
            case FiveIslandEntryPage.Confirm:
                Session = new FiveIslandPreviewSession();
                Page = FiveIslandEntryPage.Preview;
                break;
        }
    }

    internal void Close()
    {
        _selector = IntPtr.Zero;
        _panel = IntPtr.Zero;
        _screen = default;
        Session = null;
        Page = FiveIslandEntryPage.Closed;
    }
}
