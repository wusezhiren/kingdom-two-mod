using System;
using System.IO;
using System.Text.Json;

namespace KingdomThreeIslands.Models;

// 不定位游戏目录、不打开游戏文件。调用者只可提供模组独占的已有旁车目录。
internal sealed class FiveIslandResumeIdentity
{
    // Difficulty 对应 FiveIslandEntryFlow 的 Peace..Curse (0..4)，不是原生枚举。
    // Generation 是外部认证的持久档案代际；不得从种子、生态、槽号或字段摘要推断。
    internal sealed record Identity(FiveIslandVoyage.Context Owner, int Difficulty, int? Challenge,
        string EnvironmentId, int NativeSlot, Guid Generation, Guid OperationId, Guid BackupId);

    // 唯一可信接入点（目前无生产实现）。必须独立于旁车重新认证当前 UI1 映射、
    // 环境、非挑战非 DLC 的独立战役及完整创建归属（包括难度和两个事务 ID）。
    // 代际跨正常保存和重启稳定，任何替档必须改变；无法证明则返回 null。
    // 租约须阻止选择/映射/文件代际在操作期间变化，包括其他写者；不能保证则不开启。
    internal interface IAuthority
    {
        ILease? AcquireFirstSlot();
    }

    internal interface ILease : IDisposable
    {
        Identity? ReadVerified();
        // 对照真实派发记录验证冻结的创建选择、映射证据、备份及两个返回值的来源，
        // 不能仅信任调用方构造的记录或 SourceId。仅发布时需要。
        bool AuthenticCommit(FirstSlotOperationPlan plan, FirstSlotTransactionResult result,
            FirstSlotAdapterReceipt receipt, Identity creation);
    }

    private sealed record Document(int Version, Identity Campaign);
    private const int Limit = 16384;
    private readonly string file;
    private readonly IAuthority? authority;

    internal FiveIslandResumeIdentity(string directory, IAuthority? authority = null)
    {
        file = Path.Combine(Path.GetFullPath(directory), "five-island-ui1.json");
        this.authority = authority;
    }

    internal static bool Valid(Identity? value) => value is
        { Owner: { Mode: FiveIslandVoyage.ModeId, UiSlot: 1 } owner, Difficulty: >= 0 and <= 4,
          Challenge: 0, NativeSlot: >= 0 } && owner.RunId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(owner.CursedBaseline) && !string.IsNullOrWhiteSpace(value.EnvironmentId) &&
        value.Generation != Guid.Empty && value.OperationId != Guid.Empty && value.BackupId != Guid.Empty;

    private static bool Correlated(Identity id, FirstSlotOperationPlan plan, FirstSlotTransactionResult result,
        FirstSlotAdapterReceipt receipt) =>
        result.State == FirstSlotTransactionState.Committed && result.OperationId == plan.OperationId &&
        id.OperationId == plan.OperationId && id.NativeSlot == plan.NativeSlot &&
        id.Owner.Mode == plan.ModeId && id.Owner.UiSlot == plan.UiSlot &&
        id.Challenge == plan.PolicyRequest.Challenge && id.Difficulty == plan.PolicyRequest.SelectedDifficulty &&
        FirstSlotWritePolicy.Validate(plan.PolicyRequest, plan.Facts, false, plan.Intent).Allow &&
        receipt is { Success: true, Phase: FirstSlotReceiptPhase.Commit } &&
        receipt.OperationId == plan.OperationId && receipt.ContextId == plan.ContextId &&
        receipt.NativeSlot == plan.NativeSlot && receipt.Binding == plan.PolicyRequest.Binding &&
        receipt.BackupId == id.BackupId && receipt.Original == plan.Facts.Observation!.Original;

    // 在 StartAsync 返回后调用，传入同次 CommitAsync 的原始收据；不重试游戏提交。
    internal bool TryPublish(Identity? creation, FirstSlotOperationPlan? plan,
        FirstSlotTransactionResult? result, FirstSlotAdapterReceipt? receipt)
    {
        bool published = false;
        string? pending = null;
        try
        {
            if (creation is null || !Valid(creation) || plan is null || result is null || receipt is null ||
                !Correlated(creation, plan, result, receipt)) return false;
            using var lease = authority?.AcquireFirstSlot();
            if (lease is null || lease.ReadVerified() != creation ||
                !lease.AuthenticCommit(plan, result, receipt, creation)) return false;

            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(1, creation));
            if (bytes.Length > Limit || Decode(bytes) != creation) return false;
            // 不信任上次结果或临时残留。仅正式文件缺失或全新代际、全新事务可以写入。
            Identity? existing;
            try { existing = ReadStored(); }
            catch (FileNotFoundException) { existing = null; }
            if (existing == creation)
            {
                // 精确读回且租约复核通过即为幂等成功点，不创建临时文件。
                published = lease.ReadVerified() == creation;
                return published;
            }
            if (existing != null && (existing.Generation == creation.Generation ||
                existing.OperationId == creation.OperationId || existing.BackupId == creation.BackupId))
                return false;

            var candidate = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var output = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                pending = candidate;
                output.Write(bytes);
                output.Flush(true);
            }
            if (lease.ReadVerified() != creation) return false;
            // 仅支持同目录原子改名的文件系统；不先删除旧文件，不从残留临时文件恢复。
            File.Move(candidate, file, true);
            published = true; // Move 正常返回即已发布，释放租约失败不能撤销此事实。
            pending = null;
            return true;
        }
        catch (Exception) { return published; }
        finally
        {
            if (pending != null) try { File.Delete(pending); } catch (Exception) { }
        }
    }

    private static Identity? Decode(byte[] bytes)
    {
        var doc = JsonSerializer.Deserialize<Document>(bytes);
        // 只接受本版本精确编码（含字段集合、顺序和类型）；真伪另由外部全量比对。
        return doc is { Version: 1 } && Valid(doc.Campaign) &&
            bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(doc)) ? doc.Campaign : null;
    }

    private Identity ReadStored()
    {
        using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = input.Length;
        if (length is <= 0 or > Limit) throw new InvalidDataException();
        var bytes = new byte[(int)length];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int n = input.Read(bytes, offset, bytes.Length - offset);
            if (n == 0) throw new EndOfStreamException();
            offset += n;
        }
        if (input.ReadByte() != -1) throw new InvalidDataException();
        return Decode(bytes) ?? throw new InvalidDataException();
    }

    // 在独立续玩入口调用；返回值只代表本次读取，不授权后续写入或跨选择缓存。
    internal Identity? ReadForResume(FiveIslandVoyage.Context? active, int difficulty)
    {
        try
        {
            if (active is not { Mode: FiveIslandVoyage.ModeId, UiSlot: 1 } || difficulty is < 0 or > 4)
                return null;
            using var lease = authority?.AcquireFirstSlot();
            var current = lease?.ReadVerified();
            if (current is null || !Valid(current) || current.Owner != active || current.Difficulty != difficulty)
                return null;
            var saved = ReadStored();
            return saved == current && lease!.ReadVerified() == current ? saved : null;
        }
        catch (Exception) { return null; }
    }
}
