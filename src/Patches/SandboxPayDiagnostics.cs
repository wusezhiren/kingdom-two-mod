using System;
using HarmonyLib;
using KingdomThreeIslands.Core;
using UnityEngine;

namespace KingdomThreeIslands.Patches;

/// <summary>
/// Temporary, opt-in diagnostics for the sandbox payment probe. Every patch is installed
/// defensively and only logs while SandboxPaySelfTest is enabled, so a normal play session
/// pays no logging cost.
/// </summary>
internal static class SandboxPayDiagnostics
{
    private static bool Enabled => RuntimeServices.Config?.SandboxPaySelfTest.Value == true;

    internal static int TransactionCompletions { get; private set; }
    internal static void ResetTransactionCount() => TransactionCompletions = 0;

    internal static void Install(Harmony harmony)
    {
        TryPatch(harmony, typeof(Payable), "PerformPay");
        TryPatch(harmony, typeof(Payable), "TransactionComplete");
        TryPatch(harmony, typeof(Payable), "RecvPay");
        TryPatch(harmony, typeof(Player), "AddCurrencyToSelectedPayable");
        TryPatch(harmony, typeof(Player), "CustomCurrencyPaymentSuccessful");
        TryPatch(harmony, typeof(Player), "PayWithCrown");
        TryPatch(harmony, typeof(Wallet), "MoveCurrencyObject", typeof(CurrencyType), typeof(Transform), typeof(Vector3), typeof(bool));
        TryPatch(harmony, typeof(Wallet), "MoveCurrencyObject", typeof(CurrencyType), typeof(Vector3), typeof(bool));
        TryPatch(harmony, typeof(PayableWorkshop), "Pay");
        TryPatch(harmony, typeof(PayableWorkshop), "OnCatapultDestroyed");
        TryPatch(harmony, typeof(PayableShop), "Pay");
        TryPatch(harmony, typeof(Cabin), "Pay");
        TryPatch(harmony, typeof(ChangeRulerShop), "Pay");
        TryPatch(harmony, typeof(ChangeItemOfPowerShop), "Pay");
        TryPatch(harmony, typeof(PayableUpgrade), "Pay");
        TryPatch(harmony, typeof(PayableGemChest), "Pay");
        TryPatch(harmony, typeof(PayableGemGuard), "Pay");
        TryPatch(harmony, typeof(PayableShield), "Pay");
        TryPatch(harmony, typeof(Statue), "Pay");
        TryPatch(harmony, typeof(UnlockNewRulerStatue), "Pay");
        TryPatch(harmony, typeof(PayableBombLeft), "Pay");
        TryPatch(harmony, typeof(PayableBombRight), "Pay");
        TryPatch(harmony, typeof(ThorPuzzleStatue), "Pay");
        TryPatch(harmony, typeof(Wharf), "Pay");
        TryPatch(harmony, typeof(PayableWorkshopBarrel), "Pay");
    }

    private static void TryPatch(Harmony harmony, Type type, string method, params Type[] arguments)
    {
        try
        {
            var target = arguments.Length == 0
                ? AccessTools.Method(type, method)
                : AccessTools.Method(type, method, arguments);
            if (target is null)
            {
                RuntimeServices.Log?.LogWarning($"[PayDiag] missing {type.Name}.{method}");
                return;
            }
            var postfix = target.ReturnType == typeof(void) ? nameof(AfterVoid) : nameof(After);
            harmony.Patch(target,
                prefix: new HarmonyMethod(AccessTools.Method(typeof(SandboxPayDiagnostics), nameof(Before))),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(SandboxPayDiagnostics), postfix)));
        }
        catch (Exception exception)
        {
            RuntimeServices.Log?.LogWarning($"[PayDiag] patch failed {type.Name}.{method} ({exception.GetType().Name}:{exception.Message})");
        }
    }

    private static void Before(object __instance, System.Reflection.MethodBase __originalMethod, object[] __args)
    {
        if (!Enabled) return;
        var extra = string.Empty;
        if (__instance is Player player)
        {
            var selected = Safe(() => player.selectedPayable);
            extra = $" payState={Safe(() => player._payState.ToString())} " +
                    $"selected={Describe(selected)} " +
                    $"coins={Safe(() => player.wallet.GetCurrency(CurrencyType.Coins).ToString())} " +
                    $"gems={Safe(() => player.wallet.GetCurrency(CurrencyType.Gems).ToString())} " +
                    $"bag={Describe(Safe(() => player._currencyBag))}";
        }
        else if (__instance is Payable payable)
        {
            extra = $" interacting={Describe(Safe(() => payable.interactingPlayer))} " +
                    $"selected={Safe(() => payable.selectedByP1.ToString())}/{Safe(() => payable.selectedByP2.ToString())} " +
                    $"currency={Safe(() => payable.Currency.ToString())} " +
                    $"price={Safe(() => payable.GetPlayerPrice(Safe(() => payable.interactingPlayer)).ToString())}";
        }
        RuntimeServices.Log?.LogInfo(
            $"[PayDiag] -> {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} " +
            $"target={Describe(__instance)} args={DescribeArgs(__args)}{extra}");
    }

    private static void After(object __instance, System.Reflection.MethodBase __originalMethod, object __result, object[] __args)
    {
        if (!Enabled) return;
        RuntimeServices.Log?.LogInfo(
            $"[PayDiag] <- {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} " +
            $"target={Describe(__instance)} result={Describe(__result)} args={DescribeArgs(__args)}");
    }

    private static void AfterVoid(object __instance, System.Reflection.MethodBase __originalMethod, object[] __args)
    {
        if (!Enabled) return;
        if (__originalMethod.Name == nameof(Payable.TransactionComplete)) TransactionCompletions++;
        RuntimeServices.Log?.LogInfo(
            $"[PayDiag] <- {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name} " +
            $"target={Describe(__instance)} args={DescribeArgs(__args)}");
    }
    private static T? Safe<T>(Func<T> probe)
    {
        try { return probe(); }
        catch (Exception) { return default; }
    }

    private static string Describe(object? value)
    {
        if (value is null) return "null";
        try
        {
            if (value is UnityEngine.Object unity)
                return InteropAccessor.IsAlive(unity)
                    ? $"{InteropAccessor.GetNativeTypeName(unity)}:{unity.name}"
                    : $"{value.GetType().Name}:destroyed";
            return value.GetType().Name;
        }
        catch (Exception)
        {
            return value.GetType().Name;
        }
    }

    private static string DescribeArgs(object[]? args)
    {
        if (args is null || args.Length == 0) return "[]";
        var parts = new string[args.Length];
        for (var index = 0; index < args.Length; index++)
        {
            var value = args[index];
            parts[index] = value switch
            {
                null => "null",
                Transform transform => InteropAccessor.IsAlive(transform) ? $"xform:{transform.name}" : "xform:destroyed",
                Vector3 vector => $"v3({vector.x:0.##},{vector.y:0.##})",
                CurrencyType currency => currency.ToString(),
                bool flag => flag ? "true" : "false",
                _ => Describe(value)
            };
        }
        return "[" + string.Join(",", parts) + "]";
    }
}
