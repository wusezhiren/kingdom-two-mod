namespace KingdomThreeIslands.Models;

internal enum FirstSlotSaveResultSource
{
    Unknown = 0,
    GameCallback,
    GlobalCallbackWrapper,
    DotNetAgentTask
}

internal enum FirstSlotNativeSaveResultReason
{
    NoSuccessProof = 0,
    ExactSaveSuccess
}

internal readonly record struct FirstSlotNativeSaveResult(FirstSlotNativeSaveResultReason Reason)
{
    public bool LocalApiSequenceReturnedSuccessfully => Reason == FirstSlotNativeSaveResultReason.ExactSaveSuccess;
}

/// <summary>
/// 仅对独立确认来自本机构建 DotNetAgent 任务的返回值判定。原版跳过保存时也会向游戏回调发送 0x48。
/// 其他值（包括 0x288）只表示缺少成功证明，不表示目标未被写入。
/// </summary>
/// <remarks>
/// 本地 API 正常返回不证明原子性、持久性、云同步或后槽保护，也不是提交收据。
/// 真实适配器必须独立验证操作身份与完成协议，不能单凭原始值构造可信收据。
/// </remarks>
internal static class FirstSlotNativeSaveResultClassifier
{
    private const uint ExactSaveSuccess = 0x48u;

    internal static FirstSlotNativeSaveResult Classify(FirstSlotSaveResultSource source, uint rawFlags) =>
        new(source == FirstSlotSaveResultSource.DotNetAgentTask && rawFlags == ExactSaveSuccess
            ? FirstSlotNativeSaveResultReason.ExactSaveSuccess
            : FirstSlotNativeSaveResultReason.NoSuccessProof);
}
