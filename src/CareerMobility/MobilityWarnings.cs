using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using NativeTask = Il2CppSystem.Threading.Tasks.Task;

namespace DualRoster.CareerMobility;

internal static class MobilityWarnings
{
    internal static bool UseNativeWarning(DataUser? candidate, TMP_Text? target, TMP_Text? warning, ref NativeTask result)
    {
        if (target == null || warning == null || target.Pointer != warning.Pointer ||
            !CareerMobilityRules.RefusesMove(candidate, GlobalValues.DataTeam)) return true;
        target.text = CareerMobilityRules.Refusal;
        result = NativeTask.CompletedTask;
        return false;
    }
}

[HarmonyPatch(typeof(PlayerTransferWindow), nameof(PlayerTransferWindow.SetLocalizedWarningAsync),
    typeof(TMP_Text), typeof(string), typeof(string), typeof(Il2CppReferenceArray<Il2CppSystem.Object>))]
internal static class TransferMobilityWarningPatch
{
    private static bool Prefix(PlayerTransferWindow __instance, TMP_Text target, ref NativeTask __result) =>
        MobilityWarnings.UseNativeWarning(__instance._user, target, __instance._banteamTxt, ref __result);
}

[HarmonyPatch(typeof(UserContractWindow), nameof(UserContractWindow.SetLocalizedWarningAsync),
    typeof(TMP_Text), typeof(string), typeof(string), typeof(Il2CppReferenceArray<Il2CppSystem.Object>))]
internal static class ContractMobilityWarningPatch
{
    private static bool Prefix(UserContractWindow __instance, TMP_Text target, ref NativeTask __result) =>
        MobilityWarnings.UseNativeWarning(__instance._user, target, __instance._banteamTxt, ref __result);
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.RefreshDealWarning))]
internal static class OfferMobilityWarningPatch
{
    private static void Postfix(TransferOfferPopup __instance)
    {
        var warning = __instance._tournamentWarningTxt;
        var container = __instance._tournamentWarningContainer;
        if (__instance._isUserSeller || warning == null || container == null ||
            !CareerMobilityRules.RefusesMove(__instance._user, GlobalValues.DataTeam)) return;
        warning.text = CareerMobilityRules.Refusal;
        container.SetActive(true);
    }
}
