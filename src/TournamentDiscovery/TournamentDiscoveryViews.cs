using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using NativeSchedule = Il2CppSystem.Collections.Generic.List<DataTournament>;

namespace DualRoster.TournamentDiscovery;

[HarmonyPatch(typeof(Tournaments), nameof(Tournaments.FilterForCalendar))]
internal static class DiscoverableCalendarPatch
{
    private static void Postfix(NativeSchedule __0, ref NativeSchedule __result)
    {
        if (__0 == null || __result == null) return;
        var nativeIds = __result.ToArray().Select(tournament => tournament.Id).ToHashSet(StringComparer.Ordinal);
        var visible = new NativeSchedule();
        foreach (var tournament in __0)
            if ((nativeIds.Contains(tournament.Id) || ShowForDiscovery(tournament)) &&
                IncludeByEligibilityFilter(tournament, TournamentEligibilityFilterView.CurrentFilter))
                visible.Add(tournament);
        __result = visible;
    }

    internal static bool IncludeByEligibilityFilter(DataTournament tournament, TournamentEligibilityFilter filter)
    {
        if (filter == TournamentEligibilityFilter.All) return true;

        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        var registrationOpen = tournament.State == TournamentState.Registration;
        var mainAvailable = registrationOpen && TournamentDiscoveryInfo.RosterStatus(tournament, main, includeDetails: false).CanApply;
        var academyAvailable = registrationOpen && TournamentDiscoveryInfo.RosterStatus(tournament, academy, includeDetails: false).CanApply;
        var hasEntry = TournamentDiscoveryInfo.HasEntryOrIsParticipating(tournament, main) ||
            TournamentDiscoveryInfo.HasEntryOrIsParticipating(tournament, academy);

        return TournamentEligibilityFilterPolicy.Matches(filter,
            registrationOpen: registrationOpen,
            mainAvailable: mainAvailable,
            academyAvailable: academyAvailable,
            hasEntry: hasEntry);
    }

    private static bool ShowForDiscovery(DataTournament tournament) =>
        tournament is { HasSchedule: true, State: TournamentState.Upcoming or TournamentState.Registration } &&
        TournamentDiscoveryInfo.AccessOf(tournament) is DiscoveryAccess.EuropeOpen or DiscoveryAccess.EuropeQualifier or DiscoveryAccess.NationalOpen or
            DiscoveryAccess.WorldInvites or DiscoveryAccess.WorldQualifier or DiscoveryAccess.WorldOpen;
}

[HarmonyPatch(typeof(TournamentsRow), nameof(TournamentsRow.Init))]
internal static class TournamentDiscoveryListPatch
{
    private static void Postfix(TournamentsRow __instance, DataTournament __0)
    {
        try
        {
            if (__instance._dates is not { } dates || __0 == null) return;
            var summary = TournamentDiscoveryInfo.AccessLabel(TournamentDiscoveryInfo.AccessOf(__0), true);
            if (GlobalValues.DataTeam is { } club && __0.State != TournamentState.Finished)
            {
                var main = TournamentDiscoveryInfo.RosterStatus(__0, club, includeDetails: false);
                var academy = TournamentDiscoveryInfo.RosterStatus(__0, club.GetAcademyTeam(), includeDetails: false);
                var status = !main.CanApply && academy.CanApply ? $"{UiText.Academy} · {academy.Brief}" : main.Brief;
                summary = $"{summary} · {status}";
            }
            TournamentDiscoveryViews.Append(dates, $" · <size=80%>{summary}</size>");
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"Tournament list eligibility was not shown: {error.Message}");
        }
    }
}

[HarmonyPatch(typeof(TournamentOverview), nameof(TournamentOverview.SetupMainInfo))]
internal static class TournamentDiscoveryOverviewPatch
{
    private static void Postfix(TournamentOverview __instance)
    {
        try
        {
            if (__instance._tournament is not { } tournament || __instance._dates is not { } dates) return;
            var summary = TournamentDiscoveryInfo.AccessLabel(TournamentDiscoveryInfo.AccessOf(tournament), false);
            if (GlobalValues.DataTeam is not { } club)
            {
                TournamentDiscoveryViews.Append(dates, $" · <size=85%>{summary}</size>");
                return;
            }
            var main = TournamentDiscoveryInfo.RosterStatus(tournament, club);
            TournamentDiscoveryViews.Append(dates, $" · <size=85%>{summary} · {UiText.Main} {main.Brief}</size>");
            if (__instance._description is not { } description) return;

            var rosterDetails = RosterDetails(tournament, club, UiText.Main, main);
            if (club.GetAcademyTeam() is { IsDisbanded: false } academy)
            {
                var academyDetails = RosterDetails(tournament, academy, UiText.Academy, TournamentDiscoveryInfo.RosterStatus(tournament, academy));
                if (academyDetails.Length > 0)
                    rosterDetails = rosterDetails.Length == 0 ? academyDetails : $"{rosterDetails}\n{academyDetails}";
            }
            if (TournamentDiscoveryInfo.OrganizerPlaces(tournament) is { } official)
                rosterDetails = rosterDetails.Length == 0 ? official : $"{rosterDetails}\n<size=85%>{official}</size>";
            if (rosterDetails.Length == 0) return;
            if (!string.IsNullOrWhiteSpace(description.text)) rosterDetails = $"\n{rosterDetails}";
            TournamentDiscoveryViews.Append(description, rosterDetails);
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"Tournament overview eligibility was not shown: {error.Message}");
        }
    }

    private static string RosterDetails(DataTournament tournament, DataTeam team, string roster, DiscoveryRosterStatus status)
    {
        var snapshot = TournamentDiscoveryInfo.InvitationEvidence(tournament, team);
        if (tournament.State == TournamentState.Finished && snapshot == null) return "";
        var detail = snapshot == null ? status.Detail : $"{status.Detail} · {snapshot}";
        return $"<size=85%>{roster} · {detail}</size>";
    }
}

internal static class TournamentDiscoveryViews
{
    internal static void Append(TMP_Text label, string suffix)
    {
        var original = label.text ?? "";
        if (!original.EndsWith(suffix, StringComparison.Ordinal)) label.text = original + suffix;
    }
}
