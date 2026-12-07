using HarmonyLib;

namespace DualRoster;

[HarmonyPatch(typeof(TournamentOverview), "Renew")]
internal static class OverviewPatch
{
    private static void Postfix(TournamentOverview __instance)
    {
        try { CoachStandIns.CoachStandInView.BindAfterRegistration(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Coach stand-in action could not be shown: {error.Message}"); }
        if (!RosterPanel.Bind(__instance)) return;
        __instance._registrationYes?.SetActive(false);
        __instance._registrationAlready?.SetActive(false);
        __instance._registrationNo?.SetActive(false);
        __instance._registrationNoPartici?.SetActive(false);
    }
}
