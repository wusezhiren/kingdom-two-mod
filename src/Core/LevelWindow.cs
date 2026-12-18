namespace KingdomThreeIslands.Core;

// Two consecutive Update samples in one level. This only describes observed stability.
internal sealed class LevelWindow
{
    internal enum Phase { Waiting, Sampling, StableNew, StableRestore, Invalid }
    internal readonly record struct Sample(int Scene, int Level, int Ground, int Registered, int Ids, int Objects,
        float Origin, float Scale, float Width, float Min, float Max, float Left, float Right, bool SurveyOnly = false);
    internal readonly record struct World(long Revision, nint Root, nint Rows, int Version, nint Campaign,
        nint Island, int Land, nint Game, nint Level, int Scene)
    {
        internal bool Valid => Revision >= 0 && Root != 0 && Rows != 0 && Campaign != 0 &&
            Island != 0 && Land >= 0 && Game != 0 && Level != 0 && Scene != 0;
    }

    private bool? fromSave;
    private bool popped, invalid;
    private Sample? last;
    private int lastFrame;
    private World? restore;
    private int restoreFrame;
    private bool applied;

    internal void Reset()
    {
        fromSave = null;
        popped = invalid = false;
        last = null;
        restore = null;
        applied = false;
    }

    // 只有同一帧、同一个活动世界的载入与对象恢复，才允许跨过 ApplyToScene。
    internal bool TryApply(int frame, World? world)
    {
        if (invalid || applied || fromSave != true || !popped || restoreFrame != frame ||
            world is not { Valid: true } || restore != world)
        {
            Reset();
            return false;
        }
        applied = true;
        last = null;
        return true;
    }

    internal bool CheckWorld(World? world)
    {
        if (!applied) return false;
        invalid |= restore != world;
        return !invalid;
    }

    internal void Event(string action, int frame = 0, World? world = null)
    {
        last = null;
        if (action is "loaded-save" or "pop-ok")
        {
            if (!popped && !fromSave.HasValue)
            {
                restore = world;
                restoreFrame = frame;
            }
            else if (restore != world || restoreFrame != frame) restore = null;
        }
        switch (action)
        {
            case "loaded-save": case "loaded-new":
                invalid |= fromSave.HasValue;
                fromSave = action == "loaded-save";
                break;
            case "pop-ok":
                invalid |= popped;
                popped = true;
                break;
            case "pop-failed": invalid = true; break;
        }
    }

    internal Phase Tick(int frame, Sample? current)
    {
        if (invalid || fromSave == false && popped) return Phase.Invalid;
        if (!fromSave.HasValue || fromSave.Value != popped || current is not { } s ||
            s.Scene == 0 || s.Level == 0 || s.Ground == 0 || s.Registered <= 0 || s.Ids < 0 || s.Ids != s.Objects ||
            !float.IsFinite(s.Scale) || s.Scale <= 0 || !float.IsFinite(s.Origin) || !float.IsFinite(s.Width) || s.Width <= 0 ||
            !float.IsFinite(s.Min) || !float.IsFinite(s.Max) || s.Min >= s.Max ||
            !float.IsFinite(s.Left) || !float.IsFinite(s.Right) ||
            (s.SurveyOnly ? s.Left != 0 || s.Right != 0 : s.Left >= s.Right))
        {
            last = null;
            return Phase.Waiting;
        }
        bool stable = last == s && frame > lastFrame && frame - lastFrame == 1;
        lastFrame = frame;
        last = s;
        return !stable ? Phase.Sampling : popped ? Phase.StableRestore : Phase.StableNew;
    }
}
