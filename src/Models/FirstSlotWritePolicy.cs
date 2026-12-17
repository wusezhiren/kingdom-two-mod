using System;

namespace KingdomThreeIslands.Models;

/// <summary>仅供未来模组开档命令显式调用；不拦截原版操作，也不授予原生写入权限。</summary>
internal static class FirstSlotWritePolicy
{
    internal enum Operation
    {
        CreateModCampaign = 1,
        VanillaCampaign = 2
    }

    internal enum EvidencePurpose
    {
        Unknown = 0,
        SlotMapping,
        FirstSlotBackup,
        PreserveOtherSlots,
        FirstSlotSideFiles,
        UiPanelObservation, // 仅界面配对，不等价于持久化 SlotMapping。
        NativeSlotRange,
        EmptySlot,
        OccupiedSlot,
        OverwriteConfirmation
    }

    // 上下文标识须对应同一游戏构建、存档环境及拟执行的写入；来源标识须可追溯到验证记录。
    // 同一来源可记录多项证据，但每条引用须标明对应的用途；来源标识本身不授予权限。
    // 本模型不验证来源或用途声明的真伪；现阶段运行时不构造允许写入的证据。
    // Selection 是会话持有、每次切换都替换的对象；Read 是单次取证的挑战值，均按引用比较。
    internal sealed class Binding
    {
        internal Guid OperationId { get; }
        internal object Selection { get; }
        internal object Read { get; }
        internal Binding(Guid operationId, object selection, object read) =>
            (OperationId, Selection, Read) = (operationId, selection, read);
    }
    internal sealed record EvidenceReference(string SourceId, string ContextId, EvidencePurpose Purpose, Binding? Binding = null);
    internal sealed record VerifiedUiSlotMapping(int UiSlot, int NativeSlot, EvidenceReference Evidence);
    // 两个摘要分别覆盖目标槽内容和首槽侧文件清单（包括文件内容摘要），不是整份 global 的摘要。
    internal sealed record Snapshot(string ContentDigest, string SideManifestDigest);
    internal sealed record OverwriteIntent(Request Request, int UiSlot, Snapshot Original, EvidenceReference Evidence);
    internal sealed record CompletedFirstSlotBackup(int NativeSlot, EvidenceReference Evidence,
        Guid BackupId, Snapshot Original);
    // 须覆盖待提交的共享数据中非首槽的内容与可见性，不是整文件散列相同。
    internal sealed record VerifiedGlobalPreservation(EvidenceReference Evidence);
    // 须覆盖该操作的所有侧文件写入和删除，且都归属首槽。
    internal sealed record VerifiedFirstSlotSideFileDestinations(int NativeSlot, EvidenceReference Evidence);

    internal enum CreationPath { Unknown, Ordinary, LoadFailureRecovery, IndependentFiveIslandOverwrite }
    internal enum SlotState { Unknown, QueryReturnedFalse, VerifiedEmpty, Occupied }

    // 由外部独立核实的原生下标区间 [Start, EndExclusive)，不从映射或查询结果推断。
    internal sealed record VerifiedNativeRange(Guid OperationId, int Start, int EndExclusive, EvidenceReference Evidence,
        bool CompleteQuery = false);
    internal sealed record SlotObservation(Guid OperationId, int NativeSlot, SlotState State,
        int? Challenge, CreationPath Path, EvidenceReference Evidence, bool QuerySucceeded, Snapshot Original);
    internal sealed record Request(Operation Operation, int? NativeSlot, string ContextId,
        Guid OperationId, int? Challenge, CreationPath Path, Binding? Binding = null, int? SelectedDifficulty = null)
    {
        // 五岛入口 Peace..Curse，缺失时不能推断为默认难度。
        internal bool HasSelectedDifficulty => SelectedDifficulty is >= 0 and <= 4;
    }
    internal sealed record Facts(
        VerifiedUiSlotMapping? Mapping,
        CompletedFirstSlotBackup? Backup,
        VerifiedGlobalPreservation? GlobalPreservation,
        VerifiedFirstSlotSideFileDestinations? SideFileDestinations,
        VerifiedNativeRange? Range,
        SlotObservation? Observation);
    internal readonly record struct Decision(bool Allow, string Reason);

    internal static Decision Validate(Request? request, Facts? facts, bool commit, OverwriteIntent? intent = null)
    {
        var result = ValidateFacts(request, facts, commit);
        if (!result.Allow) return result;
        if (request!.Path == CreationPath.Ordinary)
            return intent == null ? result : new(false, "Unexpected overwrite intent.");
        // 确认绑定计划读取；后续读取有各自的挑战值，不重新签发确认。
        if (intent is not { UiSlot: 1, Request.Binding: { } confirmed } ||
            confirmed.OperationId != request.OperationId || confirmed.Read == null ||
            !ReferenceEquals(confirmed.Selection, request.Binding!.Selection) ||
            intent.Request != (request with { Binding = confirmed }) ||
            intent.Original != facts!.Observation!.Original ||
            !HasEvidence(intent.Evidence, request.ContextId, EvidencePurpose.OverwriteConfirmation) ||
            intent.Evidence.Binding != confirmed)
            return new(false, "Missing or mismatched overwrite confirmation.");
        return result;
    }

    private static Decision ValidateFacts(Request? request, Facts? facts, bool commit)
    {
        if (request is not { Operation: Operation.CreateModCampaign })
            return new(false, "Not a mod campaign creation request.");

        if (facts?.Mapping is not { UiSlot: 1, NativeSlot: >= 0 } mapping ||
            !HasEvidence(mapping.Evidence, request.ContextId, EvidencePurpose.SlotMapping))
            return new(false, "UI slot 1 mapping is not verified for this context.");

        if (request.NativeSlot != mapping.NativeSlot)
            return new(false, "Requested native slot does not match UI slot 1.");

        bool overwrite = request.Path == CreationPath.IndependentFiveIslandOverwrite;
        if (request.OperationId == Guid.Empty || request.Challenge != 0 || !request.HasSelectedDifficulty ||
            (!overwrite && request.Path != CreationPath.Ordinary))
            return new(false, "Expected an identified supported campaign request.");

        if (facts.Range is not { Start: >= 0 } range || range.OperationId != request.OperationId ||
            mapping.NativeSlot < range.Start || mapping.NativeSlot >= range.EndExclusive ||
            !HasEvidence(range.Evidence, request.ContextId, EvidencePurpose.NativeSlotRange))
            return new(false, "Native slot is outside the verified range or range is unverified.");

        if (facts.Observation is not { Original: { } original } observed ||
            string.IsNullOrWhiteSpace(original.ContentDigest) || string.IsNullOrWhiteSpace(original.SideManifestDigest) ||
            observed.State != (overwrite ? SlotState.Occupied : SlotState.VerifiedEmpty) ||
            observed.OperationId != request.OperationId || observed.NativeSlot != mapping.NativeSlot ||
            observed.Challenge != request.Challenge || observed.Path != request.Path ||
            !HasEvidence(observed.Evidence, request.ContextId, overwrite ? EvidencePurpose.OccupiedSlot : EvidencePurpose.EmptySlot))
            return new(false, "Slot state is not verified for this path.");

        if (!commit && facts.Backup != null) return new(false, "Unexpected pre-existing backup proof.");
        if (commit && (facts.Backup is not { } backup || backup.NativeSlot != mapping.NativeSlot ||
            backup.BackupId == Guid.Empty || backup.Original != original ||
            !HasEvidence(backup.Evidence, request.ContextId, EvidencePurpose.FirstSlotBackup)))
            return new(false, "First-slot backup is not complete for this context.");

        if (!HasEvidence(facts.GlobalPreservation?.Evidence, request.ContextId, EvidencePurpose.PreserveOtherSlots))
            return new(false, "Preservation of other slots in the shared global save is not verified.");

        if (facts.SideFileDestinations is not { } sideFiles || sideFiles.NativeSlot != mapping.NativeSlot ||
            !HasEvidence(sideFiles.Evidence, request.ContextId, EvidencePurpose.FirstSlotSideFiles))
            return new(false, "Side-file destinations are not verified as first-slot-only.");

        if (request.Binding is not { Selection: not null, Read: not null } binding ||
            binding.OperationId != request.OperationId || mapping.Evidence.Binding != binding ||
            (commit && facts.Backup!.Evidence.Binding != binding) || facts.GlobalPreservation!.Evidence.Binding != binding ||
            sideFiles.Evidence.Binding != binding || range.Evidence.Binding != binding || observed.Evidence.Binding != binding)
            return new(false, "Evidence is not bound to this operation, selection and read.");
        if (!range.CompleteQuery || !observed.QuerySucceeded)
            return new(false, "Incomplete range or unsuccessful slot query.");

        return new(true, "First-slot policy requirements met.");
    }

    private static bool HasEvidence(EvidenceReference? evidence, string contextId, EvidencePurpose expectedPurpose) =>
        evidence is not null && evidence.Purpose == expectedPurpose &&
        !string.IsNullOrWhiteSpace(evidence.SourceId) &&
        !string.IsNullOrWhiteSpace(contextId) &&
        string.Equals(evidence.ContextId, contextId, StringComparison.Ordinal);
}
