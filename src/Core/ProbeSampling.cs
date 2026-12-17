namespace KingdomThreeIslands.Core;

internal static class ProbeSampling
{
    // 屏幕坐标下的轴对齐外框，仅作候选筛选，不推断实际渲染出的字形。
    internal readonly record struct Bounds(float Left, float Bottom, float Right, float Top)
    {
        private bool Valid => float.IsFinite(Left) && float.IsFinite(Bottom) &&
            float.IsFinite(Right) && float.IsFinite(Top) && Left < Right && Bottom < Top;

        internal bool? Fits(Bounds viewport, int width, int height, out bool clipped)
        {
            clipped = false;
            if (!Valid || !viewport.Valid || width <= 0 || height <= 0) return null;
            var left = Math.Max(0, viewport.Left);
            var bottom = Math.Max(0, viewport.Bottom);
            var right = Math.Min(width, viewport.Right);
            var top = Math.Min(height, viewport.Top);
            if (left >= right || bottom >= top || Right <= left || Top <= bottom || Left >= right || Bottom >= top)
                return false;
            clipped = Left < left || Bottom < bottom || Right > right || Top > top;
            return !clipped;
        }
    }

    internal sealed class Changes(int limit = int.MaxValue)
    {
        private int _busy;
        private string? _last;
        private bool _failed;
        private int _remaining = limit;

        // 不在原生读取或输出期间持锁。相邻 Setup 可能属于同一轮 UI 刷新。
        internal void Observe(Func<string?> read, Func<string, bool> emit, Action failure)
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
            try
            {
                if (_remaining == 0) return;
                if (!TryEmit(read, emit) && !_failed)
                {
                    _failed = true;
                    failure();
                }
            }
            catch (Exception) { /* 告警失败也不影响调用方。 */ }
            finally { Volatile.Write(ref _busy, 0); }
        }

        private bool TryEmit(Func<string?> read, Func<string, bool> emit)
        {
            try
            {
                var sample = read();
                if (sample is null || (!_failed && sample == _last)) return true;
                if (!emit(sample)) return false;
                _last = sample;
                _remaining--;
                _failed = false;
                return true;
            }
            catch (Exception) { return false; }
        }
    }

    internal sealed class Structure
    {
        internal const int Limit = 30;
        internal const int MaxItems = 128;
        private volatile bool _used;
        private int _remaining = Limit;
        private string? _last;

        internal void MarkUsed() => _used = true;

        internal void Tick(Func<string> read, Func<string, bool> emit)
        {
            if (!_used || _remaining == 0) return;
            _remaining--;
            string summary;
            try { summary = read(); }
            catch (Exception) { summary = "structure=unknown"; }
            if (summary != _last && emit($"Phase 0 campaigns memory only: {summary}; not UI or write proof; writeAllowed=false"))
                _last = summary;
        }

        internal static string Describe(ReadOnlySpan<IntPtr> ids, bool stable)
        {
            if (!stable) return "stable=false; structure=unknown";
            var seen = new HashSet<IntPtr>();
            int first = -1, last = -1, present = 0;
            for (int i = 0; i < ids.Length; ++i)
            {
                if (ids[i] == IntPtr.Zero) continue;
                if (first < 0) first = i;
                last = i;
                present++;
                seen.Add(ids[i]);
            }
            var range = first < 0 ? "none" : $"{first}..{last}";
            return $"stable=true; length={ids.Length}; nonNullRange={range}; innerHole={present > 0 && last - first + 1 != present}; duplicate={seen.Count != present}";
        }
    }

    internal sealed class Target
    {
        internal enum Point { Tick, Difficulty, Apply, Create }
        // 仅说明哪一项前置条件阻止了本次读取，不代表网络联机、槽位身份或写入权限。
        internal enum ReadBlock { None, NetworkContext, Root, Selection, List, Identity, Campaign, Recheck, ReadFailed }
        // 当前构建实测的普通列表长度。只保留地址用于比较，绝不从旧地址重建对象。
        internal const int Count = 10;
        // 按位置和值比较两次独立读取，不能用数组引用相等或哈希代替。
        internal readonly record struct LaterSlots(nint S1, nint S2, nint S3, nint S4, nint S5, nint S6, nint S7, nint S8, nint S9);
        internal readonly record struct Snapshot(nint Root, nint List, nint Items, int Version, nint First,
            nint Receiver, int Index, int Challenge, int Size, int Capacity, int FirstChallenge, int ReceiverChallenge,
            LaterSlots Later, int? ApplyDifficulty = null, nint NetworkManager = 0);

        private readonly object _gate = new();
        private bool _used, _busy, _interrupted;
        private Snapshot? _previous;
        private int _ticksLeft = 30;
        private long? _lastTickMs;
        private int _remaining = SlotTrace.Limit;
        private string? _last;

        internal void Switch(int index)
        {
            lock (_gate)
            {
                _used = index == 0;
                _previous = null;
                _interrupted = true;
                _last = null;
            }
        }

        internal void Observe(Point point, Func<Snapshot?> read, Func<string, bool> emit, int index = 0, int challenge = 0,
            long? tickMs = null, Func<ReadBlock>? readBlock = null)
        {
            lock (_gate)
            {
                if (!_used || _remaining == 0) return;
                if (_busy)
                {
                    _interrupted = true;
                    _previous = null;
                    return;
                }
                // 按尝试计费，未知、去重、读取失败也消耗额度。事件不占用定时预算。
                if (point == Point.Tick)
                {
                    var now = tickMs ?? Environment.TickCount64;
                    if (_ticksLeft == 0 || (_lastTickMs is long last && now - last < 1000)) return;
                    _lastTickMs = now;
                    _ticksLeft--;
                }
                _busy = true;
                _interrupted = false;
            }
            try
            {
                Snapshot? sample = null;
                var hasReceiver = point is Point.Apply or Point.Create;
                try
                {
                    if (index == 0 && challenge == 0 && read() is { } s &&
                        s is { Index: 0, Challenge: 0, Size: Count, FirstChallenge: 0, ReceiverChallenge: 0 } &&
                        s.Capacity >= Count && s.Root != 0 && s.List != 0 && s.Items != 0 && s.First != 0 &&
                        hasReceiver == (s.Receiver != 0) && read() == s) sample = s;
                }
                catch (Exception) { /* 缺失或读取失败中断跨点比较。 */ }

                var block = sample is null && readBlock != null ? readBlock() : ReadBlock.None;
                string line;
                lock (_gate)
                {
                    if (_interrupted) sample = null;
                    var relation = !hasReceiver || sample is not { } current ? "unknown" :
                        current.Receiver == current.First ? "same" : "different";
                    var continuity = sample is not { } now ? "unknown" : _previous is not { } prior ? "baseline" :
                        prior.NetworkManager != now.NetworkManager ? "networkChanged" :
                        prior.Root != now.Root ? "rootChanged" : prior.List != now.List ? "listChanged" :
                        prior.First != now.First ? "firstChanged" :
                        prior.Items != now.Items || prior.Version != now.Version || prior.Later != now.Later ?
                        "structureChanged" : "same";
                    var difficulty = relation == "same" && sample?.ApplyDifficulty is >= 0 and <= 4 ? "stable" : "unknown";
                    _previous = relation == "different" || sample is not { } accepted ? null : accepted with { ApplyDifficulty = null };
                    line = $"Campaign observation point={point} callbackVsFirst={relation} candidateVsPrevious={continuity} " +
                        (point == Point.Apply ? $"applyDifficulty={difficulty} " : "") +
                        (block == ReadBlock.None ? "" : $"readBlock={block} ") +
                        "current=unknown request=unknown vanillaWritesBlocked=false writeAllowed=false";
                    if (line == _last) return;
                    _remaining--;
                }
                if (emit(line)) lock (_gate) { if (!_interrupted) _last = line; }
            }
            finally { lock (_gate) _busy = false; }
        }
    }

    internal sealed class First(bool rules)
    {
        private int _remaining = rules ? 120 : 300;
        private string? _pending;

        // 仅预算耗尽的那次返回 true；写日志失败时保留首次读数。
        internal bool Observe(Func<string?> read, Func<string, bool> emit)
        {
            if (_remaining == 0) return false;
            try
            {
                _pending ??= read();
                if (!rules && _pending is null) return false;
                if (_pending != null && emit(_pending))
                {
                    _pending = null;
                    _remaining = 0;
                    return false;
                }
            }
            catch (Exception) { /* 读取和输出异常均计入预算。 */ }
            return --_remaining == 0;
        }
    }
}
