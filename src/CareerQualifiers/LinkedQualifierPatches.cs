using HarmonyLib;
using DualRoster.Shared;

namespace DualRoster.CareerQualifiers;

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.Setup))]
internal static class LinkedQualifierSetupPatch
{
    private static void Postfix(DataTournament __instance) => LinkedQualifierRuntime.KeepFinalsWindowOpen(__instance);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList))]
internal static class LinkedQualifierFillPatch
{
    private static bool Prefix(DataTournament tournament) =>
        LinkedQualifierRuntime.Role(tournament) is not (QualifierEventRole.OpenCup or QualifierEventRole.RegionalFinal);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament))]
internal static class LinkedQualifierRegistrationPatch
{
    private static bool Prefix(DataTournament tournament, DataTeam team, ref bool __result) =>
        LinkedQualifierEligibility.UseNative(tournament, team, false, ref __result);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible))]
internal static class LinkedQualifierInvitePatch
{
    private static bool Prefix(DataTournament tournament, DataTeam team, ref bool __result) =>
        LinkedQualifierEligibility.UseNative(tournament, team, true, ref __result);
}

internal static class LinkedQualifierEligibility
{
    internal static bool UseNative(DataTournament tournament, DataTeam team, bool invitation, ref bool result)
    {
        try
        {
            if (LinkedQualifierRuntime.Eligibility(tournament, team, invitation) is not { } eligible) return true;
            result = eligible;
            return false;
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"ESL qualifier eligibility unavailable: {error.Message}");
            return true;
        }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.InitializeQualification))]
internal static class LinkedQualifierClosePatch
{
    private static void Prefix(TournamentEngine __instance, DataTournament tournament)
    {
        try { LinkedQualifierRuntime.CloseRegistration(__instance, tournament); }
        catch (Exception error) { Plugin.Logger.LogWarning($"ESL qualifier field was not applied: {error.Message}"); }
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.Finish))]
internal static class LinkedQualifierFinishPatch
{
    private static void Postfix(DataTournament __instance)
    {
        try { LinkedQualifierRuntime.AfterCupFinished(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"ESL qualifier invitation was not sent: {error.Message}"); }
    }
}

[HarmonyPatch(typeof(TournamentOverview), nameof(TournamentOverview.SetupMainInfo))]
internal static class LinkedQualifierCalendarPatch
{
    private static void Postfix(TournamentOverview __instance)
    {
        if (__instance._description is not { } description) return;
        var notice = LinkedQualifierRuntime.Role(__instance._tournament) switch
        {
            QualifierEventRole.OpenCup => UiText.T(
                "Открытая регистрация для Европы. В сетку проходят 16 составов по VRS. Победитель получает право на приглашение в региональный финал.",
                "Open European registration. The top 16 registered rosters by VRS play. The winner is eligible for a regional finals invitation."),
            QualifierEventRole.RegionalFinal => UiText.T(
                "Приглашения по результатам открытых кубков. Победителю достаётся место на ESL Pro League Season 25.",
                "Invitations follow open cup results. The winner earns a seat at ESL Pro League Season 25."),
            _ => null
        };
        if (notice == null || description.text?.EndsWith(notice, StringComparison.Ordinal) == true) return;
        description.text = string.IsNullOrWhiteSpace(description.text) ? notice : $"{description.text}\n{notice}";
    }
}

[HarmonyPatch(typeof(TournamentOverview), nameof(TournamentOverview.SetupParticiPants))]
internal static class LinkedQualifierOpenCupBadgesPatch
{
    private static void Postfix(TournamentOverview __instance)
    {
        if (LinkedQualifierRuntime.Role(__instance._tournament) != QualifierEventRole.OpenCup ||
            __instance._tournament.Participants is not { } qualified ||
            __instance.tourneyParticipants is not { } badges) return;
        foreach (var badge in badges)
        {
            var teamId = badge?.logo?._lastId;
            if (!string.IsNullOrEmpty(teamId) && qualified.TryGetValue(teamId, out var entry) &&
                entry.EntryState == TournamentEntryState.AutoQualified)
                badge!.SetState(TournamentEntryState.Qualified);
        }
    }
}
