using Policy = KingdomThreeIslands.Models.FirstSlotWritePolicy;
using RequestPanel = KingdomThreeIslands.Core.FirstSlotRequestTrace.Panel;

namespace KingdomThreeIslands.Core;

// 本轮诊断只读。读取操作号在菜单打开前创建，不代表选档确认或原生保存调用。
internal sealed class FirstSlotPanelEvidence(Guid module, Guid observation)
{
    internal const int Count = 10;
    internal readonly record struct Source(nint Root, nint List, nint Items, int Version, int Current,
        nint Menu, long Revision);
    internal readonly record struct Panel(nint Address, int Instance, int Slot);
    internal readonly record struct Window(nint Panels, int Version, long Batch);
    internal readonly record struct Row(Panel Panel, nint Campaign, int? Setup, int? Label);

    private readonly Dictionary<int, (Panel Panel, nint Campaign)> bindings = new();
    private readonly int?[] labels = new int?[Count];
    private Source? source;
    private Panel? reading;
    private Window? window;
    private nint result;
    private int visible, selected;
    private RequestPanel? snapshot;
    internal string? Reason { get; private set; }
    internal bool Reading => reading.HasValue;

    internal bool Reject(string reason)
    {
        Reason ??= reason;
        snapshot = null;
        return false;
    }

    // 原生 ResetUI 的同步范围内只接受一次成功查询。范围外的查询由适配器忽略。
    internal void Begin(Source owner, Panel panel)
    {
        if (Reason != null) return;
        if (Reading || window.HasValue || bindings.Count == Count) { Reject("reentry"); return; }
        if (owner.Root == 0 || owner.List == 0 || owner.Items == 0 || owner.Menu == 0 || owner.Revision < 0 ||
            owner.Current is < 0 or >= Count || (source ??= owner) != owner) { Reject("source"); return; }
        if (panel.Address == 0 || panel.Instance == 0 || panel.Slot is < 0 or >= Count ||
            bindings.ContainsKey(panel.Slot) || bindings.Values.Any(x => x.Panel.Address == panel.Address ||
                x.Panel.Instance == panel.Instance)) { Reject("panel"); return; }
        reading = panel;
        result = 0;
    }

    internal void Lookup(nint root, int index, int challenge, bool success, nint campaign)
    {
        if (Reason != null) return;
        if (!success || root != source?.Root || index != reading?.Slot || challenge != 0 || result != 0 ||
            campaign == 0 || bindings.Values.Any(x => x.Campaign == campaign)) { Reject("lookup"); return; }
        result = campaign;
    }

    internal void End(Source owner, Panel panel, nint campaign)
    {
        if (Reason != null) return;
        if (source != owner || reading != panel || result == 0 || result != campaign)
        {
            Reject(result == 0 ? "no-query" : "binding");
            return;
        }
        bindings.Add(panel.Slot, (panel, result));
        reading = null;
    }

    internal bool Observe(Source owner, Window sample, ReadOnlySpan<Row> rows, int selection, int mask)
    {
        if (Reason != null) return false;
        if (snapshot.HasValue && (selection != selected || mask != visible)) return Reject("selection");
        if (Reading || bindings.Count != Count) return Reject("incomplete-queries");
        if (source != owner || rows.Length != Count || sample.Panels == 0 || sample.Batch <= 0 ||
            (window ??= sample) != sample) return Reject("window");
        int seen = 0;
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (row.Setup != i || row.Panel.Slot != i || bindings[i] != (row.Panel, row.Campaign))
                return Reject("row");
            // 裁切标签不参与推断，必须在本批次另一次完整看到该标签。
            if (row.Label is not int label) continue;
            if (label is < 1 or > Count || (labels[i] ??= label) != label) return Reject("label");
            seen |= 1 << i;
        }
        if (seen != mask || selection is < 0 or >= Count || (seen & (1 << selection)) == 0) return Reject("visibility");
        (visible, selected) = (seen, selection);
        return true;
    }

    internal bool TryConfirm(out RequestPanel panel)
    {
        panel = default;
        if (Reason != null || snapshot.HasValue) return false;
        if (module == Guid.Empty || observation == Guid.Empty) return Reject("observation");
        if (source is not { } origin || window is not { } current || labels.Contains(null) ||
            labels.Distinct().Count() != Count) return Reject("coverage");
        int first = Array.IndexOf(labels, 1);
        if (first < 0 || selected != first || (visible & (1 << first)) == 0 ||
            bindings[first].Panel.Slot != origin.Current) return Reject("active-first");
        // 实际 ResetUI 查询、独立战役对象及同实例 Setup 三者均由 Observe 核对。
        // 此上下文仅用于临时面板读取，不接受调用方提供的写入请求、上下文或 Binding。
        var item = bindings[first].Panel;
        var reference = new Policy.EvidenceReference(
            FormattableString.Invariant($"ResetUI/TryGetCampaign/{origin.Revision}/{current.Batch}"),
            $"profile-drill/read/{module:N}/{observation:N}", Policy.EvidencePurpose.SlotMapping,
            new Policy.Binding(observation, new object(), new object()));
        panel = new(origin.Menu, item.Address, origin.Revision, current.Batch, labels[first], first,
            item.Slot, first, new(1, item.Slot, reference));
        snapshot = panel;
        return true;
    }

    // 按原版 Back 的版本先作废，不能再访问已销毁的面板，也不能在切回时复用快照。
    internal bool Matches(RequestPanel panel, long revision) =>
        snapshot is { } expected && (revision != expected.SelectionRevision ? Reject("revision") :
            expected == panel || Reject("snapshot"));
}
