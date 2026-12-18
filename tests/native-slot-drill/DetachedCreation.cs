using KingdomThreeIslands.Models;

namespace KingdomThreeIslands.Core;

internal static partial class NativeSlotDrill
{
    private const int Count = 10;

    private sealed record CreationScope(IntPtr Receiver, IntPtr List, IntPtr Previous, Guid Operation, Guid Backup)
    {
        internal IntPtr Created;
        internal int Calls;
    }
    [ThreadStatic] private static CreationScope? creating;

    internal static bool ObserveDetachedCreate(GlobalSaveData receiver, int slot, int challenge, CampaignSaveData result)
    {
        if (creating is not { } scope) return false;
        try
        {
            if (++scope.Calls != 1 || slot != 0 || challenge != 0 || receiver.Pointer != scope.Receiver ||
                GlobalSaveData._loaded.Pointer == scope.Receiver || receiver.campaigns.Pointer != scope.List ||
                receiver.campaigns.Count != Count || result == null || result.Pointer == scope.Previous ||
                receiver.campaigns[0]?.Pointer != result.Pointer) return false;
            scope.Created = result.Pointer;
            return true;
        }
        catch (Exception) { return false; }
    }

    internal static CampaignSaveData CreateDetached(GlobalSaveData data, FiveIslandResumeIdentity.Identity identity, IntPtr[] liveIds)
    {
        var live = GlobalSaveData._loaded;
        var list = data.campaigns;
        if (creating != null || data.Pointer == live.Pointer || list.Pointer == live.campaigns.Pointer ||
            list.Count != Count || data._currentChallenge != 0 || identity.NativeSlot != 0 ||
            !FiveIslandResumeIdentity.Valid(identity)) throw new InvalidOperationException();
        var before = Enumerable.Range(0, Count).Select(i => list[i].Pointer).ToArray();
        if (before.Distinct().Count() != Count || before.Intersect(liveIds).Any()) throw new InvalidDataException();
        var scope = new CreationScope(data.Pointer, list.Pointer, before[0], identity.OperationId, identity.BackupId);
        CampaignSaveData created;
        try
        {
            creating = scope;
            created = data.CreateNewCampaign(identity.NativeSlot, 0);
        }
        finally { creating = null; }
        if (scope.Calls != 1 || scope.Created == IntPtr.Zero || created?.Pointer != scope.Created ||
            scope.Operation != identity.OperationId || scope.Backup != identity.BackupId ||
            list.Pointer != data.campaigns.Pointer || list.Count != Count || list[0].Pointer != scope.Created ||
            liveIds.Contains(scope.Created) || before.Contains(scope.Created) || created.challengeId != 0 ||
            !data.TryGetCampaign(0, 0, out var found) || found?.Pointer != scope.Created ||
            Enumerable.Range(1, Count - 1).Any(i => list[i].Pointer != before[i])) throw new InvalidDataException();
        return created;
    }
}
