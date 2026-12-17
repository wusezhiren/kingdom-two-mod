namespace KingdomThreeIslands.Core;

// Two consecutive Update samples in one level. This only describes observed stability.
internal sealed class LevelWindow
{
    internal enum Phase { Waiting, Sampling, StableNew, StableRestore, Invalid }
    internal readonly record struct Sample(int Scene, int Level, int Ground, int Registered, int Ids, int Objects,
        float Origin, float Scale, float Width, float Min, float Max, float Left, float Right);

    private bool? fromSave;
    private bool popped, invalid;
    private Sample? last;
    private int lastFrame;

    internal void Reset()
    {
        fromSave = null;
        popped = invalid = false;
        last = null;
    }

    internal void Event(string action)
    {
        last = null;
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
            !float.IsFinite(s.Left) || !float.IsFinite(s.Right) || s.Left >= s.Right)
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
