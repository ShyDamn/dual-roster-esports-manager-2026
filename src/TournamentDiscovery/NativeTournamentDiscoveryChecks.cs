#if DUALROSTER_TESTING
using UnityEngine;
using DualRoster.RealTournamentCalendar;
using DualRoster.Shared;

namespace DualRoster.TournamentDiscovery;

internal static class NativeTournamentDiscoveryChecks
{
    internal static void RunMarch()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "March invitation evidence uses an isolated career");
        var year = new Il2CppSystem.DateTime(2027, 1, 1);
        var events = DataTournaments.GetByDateRange(year, year.AddYears(1), null).ToArray();
        var club = GlobalValues.DataTeam;
        FeatureChecks.Check(club?.Id == "Phantom", "March invitation evidence belongs to Phantom Esports");
        var names = new[] { "BLAST Premier Open Singapore 2027", "PGL Łódź 2027" };
        CheckMarchEvent(events.Single(tournament => tournament.Name == names[0]), club!, direct: 12, qualifier: 4);
        var lodz = events.Single(tournament => tournament.Name == names[1]);
        CheckMarchEvent(lodz, club!, direct: 14, qualifier: 2);
        FeatureChecks.Check(lodz.State == TournamentState.Finished && lodz.PrizeFund == 3_200_000 &&
            !RealTournamentSchedule.RepairUnstarted(lodz, GlobalValues.CurrentDate),
            "the completed Lodz prize history is preserved");
        FeatureChecks.Check(RealTournamentCatalog.ForYear(2027).Single(edition => edition.Name == lodz.Name).PrizeFund == 1_000_000,
            "the official Lodz prize excludes the separate invitation bonus in future schedules");
        Plugin.Logger.LogInfo("MARCH INVITATION EVIDENCE NATIVE CHECKS PASSED");
    }

    private static void CheckMarchEvent(DataTournament tournament, DataTeam club, int direct, int qualifier)
    {
        var evidence = TournamentDiscoveryInfo.InvitationEvidence(tournament, club);
        FeatureChecks.Check(evidence != null && evidence.Contains(UiText.T("24.02.2027", "2027-02-24"), StringComparison.Ordinal) &&
            evidence.Contains(UiText.T("Мировой VRS №27", "Global VRS #27"), StringComparison.Ordinal) &&
            evidence.Contains(UiText.T("Игровой порог топ-24", "In-game top 24 cutoff"), StringComparison.Ordinal),
            "the real March event reports its saved February date, #27 standing and the #24 cutoff");
        FeatureChecks.Check(TournamentDiscoveryInfo.OrganizerPlaces(tournament) is { } facts &&
            facts.Contains(UiText.T($"прямые приглашения {direct}", $"{direct} direct invites"), StringComparison.Ordinal) &&
            facts.Contains(UiText.T($"места через отбор {qualifier}", $"{qualifier} qualifier places"), StringComparison.Ordinal),
            "published organizer places are distinguished from the game's admission rules");
        FeatureChecks.Check(!TournamentDiscoveryInfo.RosterStatus(tournament, club).CanApply,
            "a later improvement does not produce a new entry for a tournament with a frozen invitation decision");
        Plugin.Logger.LogInfo($"PHANTOM INVITATION EVIDENCE: {tournament.Name}. {evidence}.");
    }

    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "tournament discovery uses an isolated career");
        var year = new Il2CppSystem.DateTime(2026, 1, 1);
        var upcoming = DataTournaments.GetByDateRange(year, year.AddYears(1), null).ToArray();
        var cup = upcoming.Single(tournament => tournament.CupId == "dr-calendar-2026-ecl52-europe-cup-09");
        var masters = upcoming.Single(tournament => tournament.Name == "PGL Masters Bucharest 2026");
        var major = upcoming.Single(tournament => tournament.Name == "PGL Major Singapore 2026");
        var club = GlobalValues.DataTeam;
        CheckModel(cup, masters, major, club);
        MainWindows.Instance.SwitchWindows("tournaments");
        UiPreviewChecks.Begin(() => Plugin.Logger.LogInfo("TOURNAMENT DISCOVERY NATIVE CHECKS PASSED"), () => CheckViews(cup));
    }

    private static void CheckModel(DataTournament cup, DataTournament masters, DataTournament major, DataTeam club)
    {
        FeatureChecks.Check(TournamentDiscoveryInfo.AccessOf(cup) == DiscoveryAccess.EuropeOpen &&
            TournamentDiscoveryInfo.AccessOf(masters) == DiscoveryAccess.WorldInvites &&
            TournamentDiscoveryInfo.AccessOf(major) == DiscoveryAccess.RegionalInvites,
            "the native events distinguish open Europe, worldwide invitations, and regional Major invitations");
        FeatureChecks.Check(TournamentDiscoveryInfo.RosterStatus(masters, club).CanApply == false &&
            masters.State != TournamentState.Registration,
            "the calendar gives the future PGL opening date without claiming a valid current application");
        FeatureChecks.Check(TournamentDiscoveryInfo.RosterStatus(cup, club).CanApply ==
            (cup.State == TournamentState.Registration && Rules.CannotEnter(cup, club) == null),
            "the real ECL entry badge reflects the saved career's native signup condition");
    }

    private static void CheckViews(DataTournament cup)
    {
        var navigation = MainWindows.Instance;
        var list = navigation._currentWindow?.TryCast<Tournaments>();
        FeatureChecks.Check(list != null && list.gameObject.activeInHierarchy, "the native Tournaments page owns the current view");
        CheckEligibilityFilters(list!);
        FeatureChecks.Check(list!._calendarTournaments.ToArray().Any(tournament => tournament.Id == cup.Id),
            "the native calendar includes the European open cup without requiring a direct invite");
        CheckNativeRow(list, cup);
        navigation.SwitchWindows("tournament", cup, false);
        var window = navigation._currentWindow?.TryCast<TournamentWindow>();
        FeatureChecks.Check(window != null && window._tournament?.Id == cup.Id, "the marked event opens in the native tournament window");
        window!.ShowOverview();
        var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
        FeatureChecks.Check(overview != null && overview._dates.text.Contains(
                TournamentDiscoveryInfo.AccessLabel(DiscoveryAccess.EuropeOpen, false), StringComparison.Ordinal) &&
            overview._dates.text.Contains(UiText.Main, StringComparison.Ordinal),
            "the native overview includes the entry method and main roster's own status");
        navigation.SwitchWindows("tournaments");
    }

    private static void CheckEligibilityFilters(Tournaments list)
    {
        TournamentEligibilityFilterView.Select(list, TournamentEligibilityFilter.All);
        var allEvents = list._calendarTournaments.ToArray();
        var controls = list.transform.Find(TournamentEligibilityFilterView.ContainerName);
        FeatureChecks.Check(controls != null && controls.Find("TournamentEntryFilterMainAvailable") != null &&
            controls.Find("TournamentEntryFilterAcademyAvailable") != null,
            "the native tournament list exposes separate main and academy access filters");

        foreach (var filter in Enum.GetValues<TournamentEligibilityFilter>())
        {
            TournamentEligibilityFilterView.Select(list, filter);
            var actual = list._calendarTournaments.ToArray().Select(tournament => tournament.Id).ToHashSet(StringComparer.Ordinal);
            var expected = allEvents.Where(tournament => DiscoverableCalendarPatch.IncludeByEligibilityFilter(tournament, filter))
                .Select(tournament => tournament.Id).ToHashSet(StringComparer.Ordinal);
            FeatureChecks.Check(actual.SetEquals(expected), $"the native tournament list applies the {filter} eligibility filter");
        }
        TournamentEligibilityFilterView.Select(list, TournamentEligibilityFilter.All);
    }

    private static void CheckNativeRow(Tournaments list, DataTournament cup)
    {
        var rows = list.GetComponentsInChildren<TournamentsRow>(false)
            .Where(row => row._tournament != null && row._dates != null).ToArray();
        FeatureChecks.Check(rows.Length > 0, "the current tournament list has populated native rows");
        var first = rows[0];
        var firstLabel = TournamentDiscoveryInfo.AccessLabel(TournamentDiscoveryInfo.AccessOf(first._tournament), true);
        FeatureChecks.Check(first._dates.text.Contains(firstLabel, StringComparison.Ordinal),
            "the existing native rows are decorated during their normal binding");
        var row = rows.FirstOrDefault(candidate => candidate._tournament.Id == cup.Id) ?? first;
        var previous = row._tournament;
        var needsBinding = previous.Id != cup.Id;
        if (needsBinding) row.Init(cup, row.color);
        try
        {
            var expected = TournamentDiscoveryInfo.AccessLabel(DiscoveryAccess.EuropeOpen, true);
            Plugin.Logger.LogInfo($"TOURNAMENT DISCOVERY ROW: {row._dates.text}, width={row._dates.rectTransform.rect.width:F1}, " +
                $"text width={row._dates.preferredWidth:F1}, visible={row.gameObject.activeInHierarchy}, rebound={needsBinding}.");
            FeatureChecks.Check(row.gameObject.activeInHierarchy && row._tournament.Id == cup.Id &&
                row._dates.text.Contains(expected, StringComparison.Ordinal),
                "a native tournament row includes the European open-entry label");
        }
        finally
        {
            if (needsBinding) row.Init(previous, row.color);
        }
    }
}
#endif
