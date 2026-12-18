namespace KingdomThreeIslands.Core;

/// <summary>序号仅表示本次安装内的观测顺序，不是请求号。异步回调可重入、乱序或缺失。</summary>
internal sealed class SaveObservation
{
    internal enum Point { Created, IslandSaveReturned, SaveReturned, GameCallback, GlobalCallbackWrapper }
    internal const int Limit = 128;
    private int _sequence;
    internal bool Exhausted => Volatile.Read(ref _sequence) >= Limit;

    // 只比较三个 Postfix 当时看到的普通战役快照；不保存包装器或委托。
    internal readonly record struct Context(int? Challenge, int? Land, ProbeSampling.Target.Snapshot? Candidate);
    internal readonly record struct IslandCall(int Index, int Land, int Challenge)
    {
        internal bool Matches(Context sample) => Index is >= 0 and < ProbeSampling.Target.Count &&
            Land is >= 0 and < 11 && Challenge == 0 && sample.Land == Land && sample.Challenge == Challenge &&
            sample.Candidate is { FirstChallenge: 0 } target && target.Index == Index && target.Challenge == Challenge;
    }
    private readonly object _gate = new();
    private readonly int _installThread = Environment.CurrentManagedThreadId;
    private Context? _created;
    private bool _islandReturned;
    private bool _active;
    private long _revision;

    internal void Invalidate()
    {
        lock (_gate)
        {
            _revision++;
            _created = null;
            _islandReturned = false;
        }
    }

    // 先在副本中解析全部目标；未启用、异常或缺项时不发布任何新增项。
    internal static SaveObservation? Configure<TKey, TValue>(bool enabled,
        ref Dictionary<TKey, TValue> targets, Func<Dictionary<TKey, TValue>, bool> bind) where TKey : notnull
    {
        if (!enabled) return null;
        try
        {
            var expanded = new Dictionary<TKey, TValue>(targets);
            if (!bind(expanded) || expanded.Count != targets.Count + 4) return null;
            var observation = new SaveObservation();
            targets = expanded;
            return observation;
        }
        catch (Exception) { return null; }
    }

    internal string? Record(Point point, int? challenge = null, int? land = null, int? flags = null,
        Func<Context>? read = null, Func<string, bool>? emit = null, IslandCall? island = null)
    {
        int sequence;
        long start;
        lock (_gate)
        {
            if (_sequence >= Limit) return null;
            sequence = ++_sequence;
            if (_active)
            {
                // 嵌套或并发事件中断外层观察。不可再进入原生读取或日志接收器。
                Invalidate();
                return Format(sequence, point, default, flags, false);
            }
            _active = true;
            start = _revision;
        }
        Context sample = new(challenge, land, null);
        try
        {
            // 不持锁访问原生字段或日志。只有安装线程允许读取游戏对象。
            if (point is (Point.Created or Point.IslandSaveReturned or Point.SaveReturned) && read != null &&
                Environment.CurrentManagedThreadId == _installThread)
            {
                try { sample = read(); }
                catch (Exception) { sample = default; }
            }
            bool same = false;
            lock (_gate)
            {
                if (start != _revision || sample is not { Challenge: 0, Land: >= 0, Candidate: not null })
                    Invalidate();
                else if (point == Point.Created && _created == null)
                    _created = sample;
                else if (point == Point.IslandSaveReturned && !_islandReturned && _created == sample && island?.Matches(sample) == true)
                    _islandReturned = true;
                else
                {
                    same = point == Point.SaveReturned && _islandReturned && _created == sample;
                    Invalidate();
                }
            }
            var line = Format(sequence, point, sample, flags, same);
            if (emit != null && !emit(line)) Invalidate();
            return line;
        }
        catch (Exception) { Invalidate(); return null; }
        finally { lock (_gate) _active = false; }
    }

    private static string Format(int sequence, Point point, Context sample, int? flags, bool same)
    {
        var result = point is Point.GameCallback or Point.GlobalCallbackWrapper ? DescribeFlags(flags) : "unknown";
        var path = point == Point.SaveReturned ? (same ? " candidatePath=sameSnapshots" : " candidatePath=unknown") : "";
        return FormattableString.Invariant($"saveObservation seq={sequence} point={point} challenge={Zero(sample.Challenge)} landZero={LandZero(sample.Land)} result={result}{path} request=unknown firstSave=unknown");
    }

    private static string Zero(int? value) => value switch { null => "unknown", 0 => "0", _ => "nonzero" };
    private static string LandZero(int? land) => land switch { 0 => "yes", > 0 => "no", _ => "unknown" };

    // 原版未变更分支可直接回调 0x48。两处均只描述位值，不将相邻回调配对。
    private static string DescribeFlags(int? flags) => flags switch
    {
        0x48 => "saveSuccessFlag",
        0x88 => "saveFailureFlag",
        _ => "unknown"
    };
}
