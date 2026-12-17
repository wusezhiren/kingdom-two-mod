namespace KingdomThreeIslands.Core;

internal enum SlotEvent { Load, Start, Restart, Back, Create, Switch }

// 序号只标识本次 Postfix 采样。菜单和 Director 间没有可验证的操作令牌；
// 不缓存“最近选择”，即使同线程、相邻且索引相同，也不能把原生参数归给菜单。
internal sealed class SlotTrace
{
    internal const int Limit = 128;
    private int _busy;
    private int _sequence;

    internal void Record(SlotEvent kind, int? index, int? challenge,
        Func<(int State, int Index)?> readResult, Action<string> emit)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
        try
        {
            if (_sequence >= Limit) return;
            var number = ++_sequence;
            var detail = "cancelRequested=true";
            if (kind is SlotEvent.Load or SlotEvent.Start or SlotEvent.Restart)
            {
                (int State, int Index)? result = null;
                try { result = readResult(); }
                catch (Exception) { /* 不记录异常文本。 */ }
                // Menu.CampaignsPanelResult: None=0, RestartCampaign=1, LoadCampaign=2.
                var expected = kind == SlotEvent.Restart ? 1 : 2;
                var comparison = result is not { } r || r.State == 0 || index is not >= 0 || r.Index < 0
                    ? "unknown" : r.State == expected && r.Index == index ? "equal" : "conflict";
                detail = $"menuArg={Value(index)} resultState={Value(result?.State)} " +
                    $"resultIndex={Value(result?.Index)} snapshotComparison={comparison}";
            }
            else if (kind is SlotEvent.Create or SlotEvent.Switch)
            {
                detail = $"nativeArg={Value(index)}";
                if (kind == SlotEvent.Create)
                    detail += $" challengeZero={(challenge is null ? "unknown" : challenge == 0 ? "yes" : "no")}";
            }
            emit($"Phase 0 slot trace sample={number}/{Limit} event={kind} {detail} " +
                "sameOperation=unknown uiSlot=unknown storageTarget=unknown writeAllowed=false");
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    private static string Value(int? value) => value?.ToString() ?? "unknown";
}
