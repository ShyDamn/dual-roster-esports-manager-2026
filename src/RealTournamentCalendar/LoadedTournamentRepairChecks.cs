#if DUALROSTER_TESTING
using UnityEngine;
using DualRoster.CareerQualifiers;
using DualRoster.CareerInvitations;

namespace DualRoster.RealTournamentCalendar;

internal static class LoadedTournamentRepairChecks
{
    internal static Action Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "loaded tournament validation uses an isolated career");
        var club = GlobalValues.DataTeam;
        var day = GlobalValues.CurrentDate;
        var year = new Il2CppSystem.DateTime(2026, 1, 1);
        var events = DataTournaments.GetByDateRange(year, year.AddYears(1), null).ToArray();
        var thunderpick = events.Single(tournament => tournament.Name == "Thunderpick World Championship 2026");
        var fissure = events.Single(tournament => tournament.Name == "FISSURE Playground 3 2026");
        var mainMatch = thunderpick.MatchIdList.Count;
        FeatureChecks.Check(club.Id == "Phantom" && thunderpick.State == TournamentState.InProgress &&
            thunderpick.IsActiveParticipant(club.Id) && mainMatch > 0, "loaded Phantom is playing at Thunderpick");
        FeatureChecks.Check(!RealTournamentSchedule.RepairUnstarted(thunderpick, day) &&
            thunderpick.IsActiveParticipant(club.Id) && thunderpick.MatchIdList.Count == mainMatch && thunderpick.Country == "Brazil" &&
            thunderpick.IsHaveTickets && thunderpick.IsHaveReservation, "current bracket, paid travel and accepted entry survive");
        FeatureChecks.Check(!RealTournamentSchedule.RepairUnstarted(fissure, day) && fissure.State == TournamentState.Finished &&
            fissure.FinalList.ToArray().Any(result => result.TeamId == club.Id && result.Place == 1),
            "the archived FISSURE victory remains intact");
        var link = NativeStripLink(thunderpick);
        VerifyFutureFields(events, day);
        Plugin.Logger.LogInfo("LOADED TOURNAMENT REPAIR CHECKS PASSED");
        LinkHelper.HandleLink(link);
        return () => VerifyNavigation(thunderpick);
    }

    private static string NativeStripLink(DataTournament tournament)
    {
        var home = UnityEngine.Object.FindObjectOfType<HomeWindow_rd2>();
        if (home == null) throw new InvalidOperationException("The native Home window is unavailable.");
        home.Renew();
        var card = home._activeIcons.ToArray().FirstOrDefault(icon => icon.gameObject.activeInHierarchy &&
            icon.logo != null && icon.logo._lastId == tournament.Id);
        FeatureChecks.Check(card != null, "Thunderpick shows on a visible native active tournament card");
        var raw = card!.logo.GetLink();
        var link = LinkFormatter.GetTournamentLinkId(tournament.Id);
        FeatureChecks.Check(raw == tournament.Id || raw == link, "the card exposes the current tournament identifier");
        Plugin.Logger.LogInfo($"PHANTOM HOME TOURNAMENT LINK: raw={raw}, route={link}, expected={tournament.Id}.");
        return link;
    }

    private static void VerifyNavigation(DataTournament tournament)
    {
        var navigation = MainWindows.Instance;
        var current = navigation._currentWindow;
        var window = current?.TryCast<TournamentWindow>();
        Plugin.Logger.LogInfo($"PHANTOM HOME NAVIGATION: route={navigation._currentWindowName}, " +
            $"window={current?.Pointer}, tournament={window?._tournament?.Id}, expected={tournament.Id}.");
        FeatureChecks.Check(window != null && window.gameObject.activeInHierarchy && window._tournament?.Id == tournament.Id,
            "the native card link opens the current Thunderpick tournament");
        // The native route opens the relevant stage first for active events.
        window!.ShowOverview();
        var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
        FeatureChecks.Check(overview != null && overview.gameObject.activeInHierarchy && overview._tournament?.Id == tournament.Id,
            "the current Thunderpick overview remains reachable through its native tab");
        navigation.SwitchWindows("home");
    }

    private static void VerifyFutureFields(DataTournament[] events, Il2CppSystem.DateTime day)
    {
        var majorLan = events.Single(tournament => tournament.Name == "PGL Masters Bucharest 2026");
        var openCup = events.Single(tournament => tournament.CupId == "dr-calendar-2026-ecl52-europe-cup-09");
        var stockT2 = events.Single(tournament => tournament.Name == "Roman Imperium Cup");
        var stockT2State = stockT2.State;
        var openCupState = openCup.State;
        var engine = TournamentEngine.Instance;
        FeatureChecks.Check(majorLan.State == TournamentState.Upcoming && majorLan.Tier == TournamentType.T1 &&
            majorLan.PrizeFund == 1_250_000 && majorLan.Participants.Count == 0,
            "the saved career has an unstarted million-dollar Tier 1 event");
        FeatureChecks.Check(openCup.PrizeFund == 7_000 && openCup.Participants.Count == 0 &&
            openCup.State is TournamentState.Upcoming or TournamentState.Registration,
            "the saved career has a future open ECL cup");

        try
        {
            GlobalValues.CurrentDate = majorLan.DateRegistration;
            majorLan.State = TournamentState.Registration;
            var calendar = new AiTournamentCalendar(majorLan);
            var invitedOrder = EarlyInvites.FrozenAiOrder(majorLan);
            var leader = engine.GetAvailableTeams().ToArray()
                .Where(team => !calendar.ShouldDecline(team, DataTeams.GetFullSquadERSPlace(team)))
                .MinBy(team => invitedOrder?.GetValueOrDefault(team.Id, int.MaxValue) ?? DataTeams.GetFullSquadERSPlace(team));
            FeatureChecks.Check(leader != null, "there is an available VRS leader for PGL Masters");
            engine.FillRegisteredList(majorLan);
            FeatureChecks.Check(majorLan.Participants.Count >= majorLan.ParticipantCountTarget &&
                Rules.Registered(majorLan, leader), "the native PGL Masters field features its strongest available roster");
            Plugin.Logger.LogInfo($"PHANTOM PGL MASTERS: {majorLan.Participants.Count} entries, best eligible #{DataTeams.GetFullSquadERSPlace(leader)}.");

            var worldLeader = DataTeams.ERSTable().ToArray().First(team => DataTeams.GetFullSquadERSPlace(team) == 1);
            stockT2.State = TournamentState.Registration;
            FeatureChecks.Check(!TournamentEngine.IsTeamInviteEligible(stockT2, worldLeader),
                "the world's #1 roster receives no native Tier 2 direct invitation");

            GlobalValues.CurrentDate = openCup.DateQualification;
            openCup.State = TournamentState.Qualification;
            LinkedQualifierRuntime.CloseRegistration(engine, openCup);
            var ranks = new List<int>();
            foreach (var entry in openCup.Participants) ranks.Add(DataTeams.GetFullSquadERSPlace(DataTeams.Get(entry.Key)));
            FeatureChecks.Check(ranks.Count == openCup.ParticipantCountTarget && ranks.All(ParticipationPolicy.ShouldEnterChallengerCup),
                "the next real ECL cup fills the native bracket without elite AI");
            Plugin.Logger.LogInfo($"PHANTOM ECL CUP 9: {ranks.Count} entries, best #{ranks.Min()}.");
        }
        finally
        {
            majorLan.Participants.Clear();
            majorLan.State = TournamentState.Upcoming;
            openCup.Participants.Clear();
            openCup.State = openCupState;
            stockT2.State = stockT2State;
            GlobalValues.CurrentDate = day;
        }
    }
}
#endif
