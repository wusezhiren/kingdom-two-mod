using System;

namespace KingdomThreeIslands.Models;

/// <summary>首槽事务的不可变请求；构造时拒绝无法唯一绑定到首槽上下文的计划。</summary>
internal sealed class FirstSlotOperationPlan
{
    // 与五岛内存预览的独立身份一致，不依赖展示层。
    internal const string RequiredModeId = "kingdomthreeislands.independent-five-island";

    internal Guid OperationId { get; }
    internal string ModeId { get; }
    internal int UiSlot { get; }
    internal string ContextId { get; }
    internal int NativeSlot { get; }
    internal FirstSlotWritePolicy.Request PolicyRequest { get; }
    internal FirstSlotWritePolicy.Facts Facts { get; }
    internal FirstSlotWritePolicy.OverwriteIntent? Intent { get; }

    internal FirstSlotOperationPlan(Guid operationId, string modeId, int uiSlot, string contextId,
        int nativeSlot, FirstSlotWritePolicy.Request? policyRequest, FirstSlotWritePolicy.Facts? facts,
        FirstSlotWritePolicy.OverwriteIntent? intent = null)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("Operation id is required.", nameof(operationId));
        if (!string.Equals(modeId, RequiredModeId, StringComparison.Ordinal)) throw new ArgumentException("Independent mode id is required.", nameof(modeId));
        if (uiSlot != 1) throw new ArgumentOutOfRangeException(nameof(uiSlot), "Only UI slot 1 is supported.");
        if (string.IsNullOrWhiteSpace(contextId)) throw new ArgumentException("Context id is required.", nameof(contextId));
        if (nativeSlot < 0) throw new ArgumentOutOfRangeException(nameof(nativeSlot));
        if (policyRequest is null || facts is null) throw new ArgumentNullException(policyRequest is null ? nameof(policyRequest) : nameof(facts));
        if (policyRequest.Operation != FirstSlotWritePolicy.Operation.CreateModCampaign ||
            policyRequest.OperationId != operationId || policyRequest.NativeSlot != nativeSlot ||
            !string.Equals(policyRequest.ContextId, contextId, StringComparison.Ordinal))
            throw new ArgumentException("Policy request does not match the plan.", nameof(policyRequest));
        if (intent != null && intent.Request != policyRequest)
            throw new ArgumentException("Confirmation does not match the plan read.", nameof(intent));
        var decision = FirstSlotWritePolicy.Validate(policyRequest, facts, false, intent);
        if (!decision.Allow) throw new ArgumentException("Policy facts do not match the plan: " + decision.Reason, nameof(facts));

        OperationId = operationId;
        ModeId = modeId;
        UiSlot = uiSlot;
        ContextId = contextId;
        NativeSlot = nativeSlot;
        PolicyRequest = policyRequest;
        Facts = facts;
        Intent = intent;
    }
}
