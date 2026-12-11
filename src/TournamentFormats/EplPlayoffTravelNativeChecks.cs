#if DUALROSTER_TESTING
using GameDate = Il2CppSystem.DateTime;
using NativeRecords = Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>;

namespace DualRoster.TournamentFormats;

internal static class EplPlayoffTravelNativeChecks
{
    internal static void Run()
    {
        Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "EPL travel uses an isolated career");
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        Check(academy != null, "the club has a separate academy ledger");
        var date = GlobalValues.CurrentDate;
        try
        {
            CheckRoster(main, academy!, date.AddDays(42));
            CheckRoster(academy!, main, date.AddDays(74));
        }
        finally { GlobalValues.CurrentDate = date; }
        Plugin.Logger.LogInfo("EPL PLAYOFF TRAVEL NATIVE CHECKS PASSED");
    }

    private static void CheckRoster(DataTeam qualifies, DataTeam eliminated, GameDate final)
    {
        var tournament = Fixture(qualifies, eliminated, final);
        var engine = FinancesEventEngine.Instance;
        var initialQualified = Expenses(qualifies);
        var initialEliminated = Expenses(eliminated);
        var previousEvent = Travel.CurrentTournament;
        var previousChecking = Travel.CheckingEvents;
        GlobalValues.CurrentDate = tournament.DateStart;
        try
        {
            Travel.CheckingEvents = true;
            Travel.CurrentTournament = tournament;
            Check(TournamentEngine.TravellingTeam(tournament) == null,
                "native event processing suppresses the early EPL travel request");
            engine.BuyTickets(false, qualifies);
            engine.FiveStarHotel(false, qualifies);
        }
        finally
        {
            Travel.CheckingEvents = previousChecking;
            Travel.CurrentTournament = previousEvent;
        }
        Check(Expenses(qualifies) == initialQualified && Expenses(eliminated) == initialEliminated,
            "native travel actions during online play cannot charge either roster");

        PlaySecondSwiss(tournament, qualifies, eliminated);
        var playoffs = tournament.Stages[2];
        Check(playoffs.HasParticipant(qualifies.Id) && !playoffs.HasParticipant(eliminated.Id),
            "native Swiss results place only the winning roster in the real playoff bracket");
        Check(Expenses(qualifies) == initialQualified && Expenses(eliminated) == initialEliminated,
            "Swiss results settle without booking before the playoff transition");

        // These legacy flags can describe a sibling's old booking or email. They are not receipts.
        tournament.IsHaveTickets = tournament.IsHaveReservation = true;
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(1);
        tournament.MoveToNextStage();
        Check(tournament.CurrentStageIndex == 2, "native tournament advances to LAN");
        Check(Expenses(qualifies) == (initialQualified.Flights + 1, initialQualified.Hotels + 1) &&
            Expenses(eliminated) == initialEliminated &&
            TravelEconomy.HasLinkedBooking(qualifies, tournament, FinanceType.TICKETS) &&
            TravelEconomy.HasLinkedBooking(qualifies, tournament, FinanceType.HOTEL),
            $"{qualifies.Name} receives one linked flight and hotel charge while the sibling ledger is untouched");
        var marker = EplPlayoffTravel.ReceiptMarker(tournament)!;
        Check(DataFinances.LedgerOfUserSquad(qualifies).Transactions.ToArray().Count(row =>
                row.Description?.EndsWith(marker, StringComparison.Ordinal) == true) == 2,
            "both booking receipts are stored in the native ledger");

        FinanceJournal.ForgetCache();
        DataTournaments.RefreshActiveTournamentsCache(true);
        EplPlayoffTravel.TryBook(tournament);
        TournamentEngine.Instance.CheckEvents();
        TournamentEngine.Instance.CheckEvents();
        Check(Expenses(qualifies) == (initialQualified.Flights + 1, initialQualified.Hotels + 1) &&
            Expenses(eliminated) == initialEliminated, "rechecking the playoff day cannot duplicate a booking");
        DataTournaments.Remove(tournament.Id);
        GlobalValues.TodayMatches.Clear();
        DataTournaments.RefreshActiveTournamentsCache(true);
    }

    private static DataTournament Fixture(DataTeam qualifies, DataTeam eliminated, GameDate final)
    {
        var id = "dr-test-epl-travel-" + Guid.NewGuid().ToString("N");
        var tournament = new DataTournament
        {
            Id = id, CupId = EditionFormat.ProLeagueKey, LogoKey = id, Name = "Тест", Tier = TournamentType.T1,
            Rating = 3.5f, HasSchedule = true, IsLan = true, Country = "Sweden", City = "Stockholm", DateEnd = final
        };
        tournament.Setup(0, 0);
        var field = DataTeams.ERSTable().ToArray().Where(team => !Rules.IsPlayerTeam(team) &&
            team is { IsDisbanded: false, MainSquad.Count: 5 }).Take(14).Prepend(eliminated).Prepend(qualifies).ToArray();
        var records = new NativeRecords();
        for (var i = 0; i < field.Length; i++)
        {
            var team = field[i];
            tournament.AddParticipant(team.Id);
            var entry = tournament.Participants[team.Id];
            entry.EntryState = TournamentEntryState.Stage2;
            entry.IsActive = true;
            records.Add(new TeamTournamentRecord { TeamId = team.Id, StartSeed = field.Length - i });
        }
        tournament.Initialize();
        tournament.Stages[1].AddStartParticipants(records);
        DataTournaments.Add(tournament);
        tournament.Start();
        tournament.CurrentStageIndex = 1;
        DataTournaments.RefreshActiveTournamentsCache(true);
        return tournament;
    }

    private static void PlaySecondSwiss(DataTournament tournament, DataTeam qualifies, DataTeam eliminated)
    {
        var stage = tournament.CurrentStage;
        for (var index = 0; index < stage.Rounds.Count; index++)
        {
            var wave = stage.Rounds[index];
            GlobalValues.CurrentDate = wave[0].DateTime.Date;
            tournament.ProcessCurrentStage();
            Check(stage.Round == index + 1, $"Swiss round {index + 1} opens on its native date");
            foreach (var bucket in wave)
            foreach (var pair in bucket.Pairs)
            {
                if (!pair.HasMatch) continue;
                var match = MatchStorage.Get(pair.MatchId);
                var firstWins = match.Team1Id == qualifies.Id ||
                    match.Team2Id != qualifies.Id && match.Team1Id != eliminated.Id;
                match.SetAutoWinner(firstWins);
                match.IsMatchOver = true;
                tournament.RecordResults(match);
            }
        }
    }

    private static (int Flights, int Hotels) Expenses(DataTeam team)
    {
        var transactions = DataFinances.LedgerOfUserSquad(team).Transactions.ToArray();
        return (transactions.Count(row => row.TypeTransaction == FinanceType.TICKETS && row.Amount <= 0),
            transactions.Count(row => row.TypeTransaction == FinanceType.HOTEL && row.Amount <= 0));
    }

    private static void Check(bool passed, string message) => FeatureChecks.Check(passed, message);
}
#endif
