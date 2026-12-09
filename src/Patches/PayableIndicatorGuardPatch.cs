using System;
using System.Collections.Generic;
using HarmonyLib;
using KingdomThreeIslands.Core;
using UnityEngine;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// Imported and injected payables do not always initialize their per-player currency
/// indicator lists. The native payment code indexes those lists directly, so a missing or
/// short list throws ArgumentOutOfRangeException and the purchase silently does nothing.
/// Clamp the index and fall back to the payable transform so the native payment path can
/// finish on every building.
/// </summary>
[HarmonyPatch(typeof(Payable), nameof(Payable.GetIndicatorTransform))]
internal static class PayableGetIndicatorTransformPatch
{
    private static bool Prefix(Payable __instance, int playerId, ref int index, ref Transform __result)
    {
        try
        {
            if (!InteropAccessor.IsAlive(__instance)) return true;
            var indicators = playerId == 0 ? __instance._coinIndicatorsP1 : __instance._coinIndicatorsP2;
            if (indicators is null || indicators.Count == 0)
            {
                __result = __instance.transform;
                return false;
            }
            if (index < 0) index = 0;
            if (index >= indicators.Count) index = indicators.Count - 1;
            return true;
        }
        catch (Exception)
        {
            __result = __instance.transform;
            return false;
        }
    }
}

/// <summary>
/// Same guard for the offset variant used while laying out indicators. An empty list would
/// otherwise throw before the fallback transform is ever reached.
/// </summary>
[HarmonyPatch(typeof(Payable), nameof(Payable.GetIndicatorOffset))]
internal static class PayableGetIndicatorOffsetPatch
{
    private static bool Prefix(Payable __instance, int playerId, ref int index, ref Vector3 __result)
    {
        try
        {
            if (!InteropAccessor.IsAlive(__instance)) return true;
            var indicators = playerId == 0 ? __instance._coinIndicatorsP1 : __instance._coinIndicatorsP2;
            if (indicators is null || indicators.Count == 0)
            {
                __result = Vector3.zero;
                return false;
            }
            if (index < 0) index = 0;
            if (index >= indicators.Count) index = indicators.Count - 1;
            return true;
        }
        catch (Exception)
        {
            __result = Vector3.zero;
            return false;
        }
    }
}
