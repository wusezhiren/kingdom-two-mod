using HarmonyLib;
using KingdomThreeIslands.Core;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// Safety net for an upgrade whose prefab was cloned away (or a maxed building that was
/// already selected before the lock state refreshed). Native PayableUpgrade.Pay dereferences
/// nextPrefab without a null check and throws after the wallet has already been charged.
/// Skip that call and return the just-paid price so the player never loses coins for nothing.
/// </summary>
[HarmonyPatch(typeof(PayableUpgrade), nameof(PayableUpgrade.Pay))]
internal static class SandboxUpgradePayGuardPatch
{
    private static bool Prefix(PayableUpgrade __instance)
    {
        if (!ClassicBlockInjector.IsSandboxIsland(0)) return true;
        if (SandboxUpgradeLockPatch.HasUsableUpgrade(__instance)) return true;

        try
        {
            var player = __instance.interactingPlayer;
            if (!InteropAccessor.IsAlive(player)) player = AbilityPatches.FindPlayerOne();
            var price = 0;
            if (InteropAccessor.IsAlive(player))
            {
                price = __instance.GetPlayerPrice(player);
                var wallet = player!.wallet;
                if (price > 0 && InteropAccessor.IsAlive(wallet))
                    wallet!.AddCurrency(__instance.Currency, price);
            }
            RuntimeServices.Log?.LogInfo(
                $"[UpgradePayGuard] skipped name={__instance.gameObject.name} price={price} " +
                $"currency={__instance.Currency} reason=NoUpgrade refunded={price > 0}");
        }
        catch (System.Exception exception)
        {
            RuntimeServices.Log?.LogWarning(
                $"[UpgradePayGuard] skip failed name={__instance.gameObject.name} " +
                $"reason={exception.GetType().Name}:{exception.Message}");
        }
        return false;
    }
}