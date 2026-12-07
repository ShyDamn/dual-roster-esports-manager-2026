#if DUALROSTER_TESTING
using System.Diagnostics.CodeAnalysis;
using DualRoster.RegionalVrs;

namespace DualRoster.CareerQualifiers;

internal static class LinkedQualifierNativeChecks
{
    internal static void Run()
    {
        Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-fresh-career")),
            "a fresh isolated career is required");
        var season = new Il2CppSystem.DateTime(2026, 1, 1);
        var events = DataTournaments.GetByDateRange(season, season.AddYears(1), null).ToArray();
        var cups = events.Where(tournament => LinkedQualifierRuntime.Role(tournament) == QualifierEventRole.OpenCup)
            .OrderBy(tournament => tournament.DateEnd.Ticks).ToArray();
        var finals = events.Single(tournament => LinkedQualifierRuntime.Role(tournament) == QualifierEventRole.RegionalFinal);
        Check(cups.Length == 14 && cups.All(tournament => !tournament.IsLan) && !finals.IsLan,
            "fourteen open cups and one regional final are in the native calendar as online tournaments");
        Check(finals.DateQualification.Ticks > cups[^1].DateEnd.AddDays(1).Ticks,
            "the last cup has time to qualify the winning roster");

        var ranks = NativeRegionalMajor.CurrentRosterTable();
        var roster = ranks.FirstOrDefault(team => team.Region == VrsRegion.Europe && team.Standing > 12 &&
            Rules.IsPlayerTeam(DataTeams.Get(team.Id)));
        Check(roster != null, "the fixture has an owned European roster eligible for an ECL wildcard");
        var team = DataTeams.Get(roster.Id);
        var engine = TournamentEngine.Instance;

        CheckOpenCup(engine, cups[0], team);
        GlobalValues.CurrentDate = finals.DateRegistration;
        ProcessEvents(engine);
        Check(finals.State == TournamentState.Registration && Letters(finals) == 0,
            "native finals registration opens without a fictitious invite");

        GlobalValues.CurrentDate = cups[^1].DateEnd.AddDays(1);
        PlaceFirst(cups[^1], team);
        LinkedQualifierRuntime.AfterCupFinished(cups[^1]);
        LinkedQualifierRuntime.AfterCupFinished(cups[^1]);
        Check(Letters(finals) == 1 && TournamentEngine.CanParticipateInTournament(finals, team) &&
            !Rules.Registered(finals, team), "the last cup result sends one native invitation and reserves an eligible seat");
        engine.RegisterPlayer(finals, team);
        GlobalValues.CurrentDate = finals.DateQualification;
        ProcessEvents(engine);
        Check(finals.State == TournamentState.Qualification && finals.Participants.Count == 16 && Rules.Registered(finals, team),
            "the accepted cup winner remains in the full native finals field");

        PlaceFirst(finals, team);
        var proLeague = new DataTournament
        {
            Id = "linked-qualifier-test-epl25",
            CupId = EclSeason52.ProLeagueKey,
            Name = EclSeason52.ProLeagueName,
            DateEnd = new Il2CppSystem.DateTime(2027, 3, 14),
            HasSchedule = true,
            Tier = TournamentType.T1,
            State = TournamentState.Registration,
        };
        Check(TournamentEngine.IsTeamInviteEligible(proLeague, team) &&
            TournamentEngine.CanParticipateInTournament(proLeague, team),
            "the European finals winner qualifies for ESL Pro League Season 25 through native eligibility");
        CheckAiProLeagueWildcard(engine, finals, proLeague);
        Plugin.Logger.LogInfo("LINKED QUALIFIER NATIVE CHECKS PASSED");
    }

    private static void CheckAiProLeagueWildcard(TournamentEngine engine, DataTournament finals, DataTournament proLeague)
    {
        var candidates = engine.GetAvailableTeams().ToArray().Where(team => !Rules.IsPlayerTeam(team))
            .DistinctBy(Rules.SeatKey, StringComparer.Ordinal).Take(17).ToArray();
        Check(candidates.Length == 17, "the fixture has a full ranked Pro League field and a separate champion");
        var champion = candidates[^1];
        finals.FinalList.Clear();
        PlaceFirst(finals, champion);
        var config = engine.GetConfig(proLeague.Tier);
        proLeague.Setup(config.CalculateMoney(3.5f), config.CalculateeERS(3.5f));
        foreach (var contender in candidates.Take(16)) proLeague.AddParticipant(contender.Id);
        proLeague.State = TournamentState.Qualification;
        LinkedQualifierRuntime.CloseRegistration(engine, proLeague);
        LinkedQualifierRuntime.CloseRegistration(engine, proLeague);
        Check(proLeague.Participants.Count == 16 && Rules.Registered(proLeague, champion),
            "the AI regional champion displaces one ranked alternative and cannot be added twice");
    }

    private static void CheckOpenCup(TournamentEngine engine, DataTournament cup, DataTeam team)
    {
        GlobalValues.CurrentDate = cup.DateRegistration;
        ProcessEvents(engine);
        Check(cup.State == TournamentState.Registration && Letters(cup) == 0 &&
            TournamentEngine.CanParticipateInTournament(cup, team), "open cup opens for native signup without an invite");
        engine.RegisterPlayer(cup, team);
        Check(Rules.Registered(cup, team), "the game records an open cup signup");
        engine.UnregisterPlayer(cup, team);
        Check(!Rules.Registered(cup, team), "the manager can withdraw the signup");
        engine.RegisterPlayer(cup, team);
        GlobalValues.CurrentDate = cup.DateQualification;
        ProcessEvents(engine);
        Check(cup.State == TournamentState.Qualification && cup.Participants.Count == 16 && Rules.Registered(cup, team),
            "open cup selects a full ranked field and preserves the manager's accepted signup");
        foreach (var entry in cup.Participants)
            if (entry.Key != team.Id)
                Check(CareerInvitations.ParticipationPolicy.ShouldEnterChallengerCup(
                    DataTeams.GetFullSquadERSPlace(DataTeams.Get(entry.Key))), "elite AI opts out of the low-prize cup");
    }

    private static void ProcessEvents(TournamentEngine engine)
    {
        DataTournaments.RefreshActiveTournamentsCache(true);
        engine.CheckEvents();
    }

    private static void PlaceFirst(DataTournament tournament, DataTeam team)
    {
        tournament.FinalList.Add(new TournamentFinalData { TeamId = team.Id, Place = 1 });
        tournament.State = TournamentState.Finished;
    }

    private static int Letters(DataTournament tournament) => DataEmails.Emails.ToArray().Count(email =>
        email.IsIncoming && Invitations.Content(email)?.TournamentData?.Id == tournament.Id);

    private static void Check([DoesNotReturnIf(false)] bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Linked qualifier: " + label);
        Plugin.Logger.LogInfo("PASS: linked qualifier " + label);
    }
}
#endif
