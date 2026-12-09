using HarmonyLib;
using KingdomThreeIslands.Core;
using UnityEngine;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// Imported upgrade blocks can own requirement arrays whose passenger references were
/// destroyed while the block was cloned. The native IsLockedForReason zips those arrays
/// and throws a NullReferenceException every frame, which breaks lock indicators and can
/// abort interaction probes.
///
/// On the sandbox island an upgrade is intentionally reachable only while it still has a
/// real target prefab (nextPrefab), or a passenger upgrade whose required hermit is the one
/// the interacting player currently carries. Maxed buildings such as the level-6 castle or
/// the level-5 iron wall have nextPrefab == null; the old blanket unlock made them payable,
/// so Pay() charged the player and then did nothing. Native Pay() resolves the target with
/// the same rule (passenger tag first, then nextPrefab), so the two stay synchronised.
/// </summary>
[HarmonyPatch(typeof(PayableUpgrade), nameof(PayableUpgrade.IsLocked))]
internal static class SandboxUpgradeLockPatch
{
    internal static bool HasUsableUpgrade(PayableUpgrade upgrade)
    {
        if (!InteropAccessor.IsAlive(upgrade)) return false;
        try
        {
            if (InteropAccessor.IsAlive(upgrade.nextPrefab)) return true;

            var passengers = upgrade.passengerUpgrades;
            if (passengers is null) return false;
            var carried = upgrade.interactingPlayerHermitType;
            if (!carried.HasValue) return false;
            var tag = Hermit.GetHermitTag(carried.Value);
            if (string.IsNullOrEmpty(tag)) return false;
            for (var i = 0; i < passengers.Length; i++)
            {
                var entry = passengers[i];
                if (entry is null) continue;
                if (!InteropAccessor.IsAlive(entry.prefab)) continue;
                if (string.Equals(entry.tag, tag, System.StringComparison.Ordinal)) return true;
            }
        }
        catch (System.Exception)
        {
        }
        return false;
    }

    private static bool Prefix(PayableUpgrade __instance, ref LockIndicator.LockReason reason, ref bool __result)
    {
        if (!ClassicBlockInjector.IsSandboxIsland(0)) return true;
        if (!HasUsableUpgrade(__instance))
        {
            reason = LockIndicator.LockReason.NoUpgrade;
            __result = true;
            return false;
        }
        reason = LockIndicator.LockReason.NotLocked;
        __result = false;
        return false;
    }
}

/// <summary>
/// Native PayableUpgrade.CanPay resolves locks through IsLockedForReason, which the IsLocked
/// prefix above does not cover. Force only the "nothing to upgrade" case closed; everything
/// with a real target still uses the native price/region/tech path.
/// </summary>
[HarmonyPatch(typeof(PayableUpgrade), nameof(PayableUpgrade.CanPay), typeof(Player))]
internal static class SandboxUpgradeCanPayPatch
{
    private static bool Prefix(PayableUpgrade __instance, ref bool __result)
    {
        if (!ClassicBlockInjector.IsSandboxIsland(0)) return true;
        if (SandboxUpgradeLockPatch.HasUsableUpgrade(__instance)) return true;
        __result = false;
        return false;
    }
}