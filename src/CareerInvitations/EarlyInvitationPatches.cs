using HarmonyLib;
using TMPro;

namespace DualRoster.CareerInvitations;

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents))]
internal static class EarlyInvitationDailyPatch
{
    private static void Prefix(TournamentEngine __instance)
    {
        try { EarlyInvites.ProcessUpcoming(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Early invitations could not be checked: {error.Message}"); }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList))]
internal static class EarlyInvitationRegistrationPatch
{
    private static void Postfix(TournamentEngine __instance, DataTournament tournament)
    {
        try { EarlyInvites.ApplyAtRegistration(__instance, tournament); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Early tournament responses could not be registered: {error.Message}"); }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.SendInviteEmail),
    new[] { typeof(DataTournament), typeof(DataTeam), typeof(bool) })]
internal static class EarlyInvitationDuplicatePatch
{
    private static bool Prefix(DataTournament __0, bool __2) => !EarlyInvites.HasEarlyLetter(__0, __2);
}

[HarmonyPatch(typeof(TournamentOverview), nameof(TournamentOverview.SetupMainInfo))]
internal static class EarlyInvitationCalendarPatch
{
    private static void Postfix(TournamentOverview __instance)
    {
        if (__instance._description is not TMP_Text description) return;
        try
        {
            if (EarlyInvites.CalendarNotice(__instance._tournament) is not { } notice ||
                description.text?.EndsWith(notice, StringComparison.Ordinal) == true) return;
            description.text = string.IsNullOrWhiteSpace(description.text) ? notice : $"{description.text}\n{notice}";
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"Early invitation date did not render: {error.Message}"); }
    }
}
