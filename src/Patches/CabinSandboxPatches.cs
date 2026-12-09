using System;
using HarmonyLib;
using KingdomThreeIslands.Core;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// On the sandbox island the imported cabins are clones of prefabs whose network
/// "clientsideCanPay" flag can stay stuck at true or false. Derive the gate from the
/// campaign save instead: a cabin is payable exactly while its hermit is still locked
/// inside it (GemLocked or CoinLocked). Cabin.Pay writes Roaming, so the cabin turns
/// itself off after the first successful purchase.
/// </summary>
[HarmonyPatch(typeof(Cabin), "get_canPay")]
internal static class SandboxCabinCanPayPatch
{
    private static bool Prefix(Cabin __instance, ref bool __result)
    {
        if (!ClassicBlockInjector.IsSandboxIsland(0) || !InteropAccessor.IsAlive(__instance)) return true;
        try
        {
            var save = CampaignSaveData.current;
            if (!InteropAccessor.IsAlive(save)) return true;
            var status = save!.GetHermitStatus(__instance.hermitType);
            __result = status.position is Hermit.HermitPosition.GemLocked or Hermit.HermitPosition.CoinLocked;
            return false;
        }
        catch (Exception)
        {
            return true;
        }
    }
}
