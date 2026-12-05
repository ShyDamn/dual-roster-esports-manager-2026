using HarmonyLib;

namespace DualRoster;

[HarmonyPatch(typeof(TournamentOverview), "Renew")]
internal static class OverviewPatch
{
    private static void Postfix(TournamentOverview __instance)
    {
        if (!RosterPanel.Bind(__instance)) return;
        __instance._registrationYes?.SetActive(false);
        __instance._registrationAlready?.SetActive(false);
        __instance._registrationNo?.SetActive(false);
        __instance._registrationNoPartici?.SetActive(false);
    }
}
