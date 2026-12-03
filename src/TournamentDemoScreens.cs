#if DUALROSTER_TESTING
using DualRoster.Identity;

namespace DualRoster;

internal sealed class TournamentDemoScreens
{
    private readonly TournamentWindow _window;
    private readonly DataMatch _match;
    private readonly int _firstStage;

    internal TournamentDemoScreens()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked test career.");
        var main = GlobalValues.DataTeam ?? throw new InvalidOperationException("The fixture needs a native club.");
        var events = DataTournaments.GetByDateRange(GlobalValues.CurrentDate, GlobalValues.CurrentDate.AddDays(365), null);
        var tournament = Enumerable.Range(0, events.Count).Select(index => events[index]).FirstOrDefault(value => value is { Tier: TournamentType.Major }) ??
            throw new InvalidOperationException("No native Major is scheduled for the isolated career.");
        tournament.Initialize();
        if (tournament.Stages == null || tournament.Stages.Count < 2)
            throw new InvalidOperationException("The native Major does not have group and playoff stages.");
        var teams = new[] { main.Id, "Valtari", "Falcnoi", "Fsae", "NAWA", "MAUST", "BRAVORA", "J2R", "BIXA", "PRIE", "The Monjuols",
            "HOODU", "MBIR", "Aurorou", "GL", "BeydBooo" }.Select(DataTeams.Get).Where(team => team != null).ToArray();
        FeatureChecks.Check(teams.Length == 16, "the native tournament fixture has 16 distinct Major clubs");

        _firstStage = 0;
        var group = tournament.Stages[_firstStage];
        var final = tournament.Stages[tournament.Stages.Count - 1];
        var groupMatch = PrepareRound(tournament, group, teams, tournament.DateStart);
        _ = PrepareRound(tournament, final, teams.Take(8).ToArray(), tournament.DateEnd.AddDays(-3));
        tournament.State = TournamentState.InProgress;
        tournament.CurrentStageIndex = _firstStage;
        _match = groupMatch;

        var navigation = MainWindows.Instance ?? throw new InvalidOperationException("The career navigator is missing.");
        navigation.SwitchWindows("tournament", tournament, false);
        _window = navigation._tournament?.TryCast<TournamentWindow>() ?? throw new InvalidOperationException("The native tournament window did not open.");
        Plugin.Logger.LogInfo($"NATIVE TOURNAMENT CAPTURE: {tournament.Name}, stages={tournament.Stages.Count}, match={_match.Id}");
    }

    internal void OpenGroup() => TournamentIdentityChecks.CaptureGroupStage(_window, _firstStage, "Siprit", "Spirit");

    internal void OpenPlayoff() => TournamentIdentityChecks.CapturePlayoff(_window, "Siprit", "Spirit");

    internal void OpenMatch()
    {
        var creator = PopupCreator.Instance ?? throw new InvalidOperationException("The native popup creator is missing.");
        creator.ShowMatchDetails(_match.Id);
        var popup = creator._matchDetailsPopup ?? throw new InvalidOperationException("The match details popup did not open.");
        TournamentIdentityChecks.CaptureMatchDetails(popup, _match.Id, "Siprit", "Spirit");
    }

    private static DataMatch PrepareRound(DataTournament tournament, Stage stage, DataTeam[] teams, Il2CppSystem.DateTime date)
    {
        var participants = new Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>();
        foreach (var team in teams) participants.Add(new TeamTournamentRecord(team));
        stage.SetupBuckets(date);
        stage.AddStartParticipants(participants);
        stage.PrepareCurrentRound();
        stage.CreateCurrentRoundMatches(tournament);
        var bucket = stage.GetStageBucket(0, 0) ?? throw new InvalidOperationException($"Stage {stage.StageType} has no opening bucket.");
        var pairs = bucket.Pairs;
        var pairing = Enumerable.Range(0, pairs.Count).Select(index => pairs[index]).FirstOrDefault(pair =>
            pair != null && (pair.Team1Id == teams[0].Id || pair.Team2Id == teams[0].Id));
        if (pairing != null && !string.IsNullOrEmpty(pairing.MatchId) && MatchStorage.Get(pairing.MatchId) is { } scheduled)
            return scheduled;

        // A seeded draw can omit an unscheduled opening pair before the calendar reaches it.
        // Use the game's normal match model and storage to exercise the real click target now.
        var match = new DataMatch(teams[0], teams[1], tournament, bucket.TypeMatch, bucket.SeriesType, date)
        {
            Id = "dualroster-tournament-ui-" + Guid.NewGuid().ToString("N")
        };
        MatchStorage.Add(match);
        var opening = new BucketPair { Team1Id = match.Team1Id, Team2Id = match.Team2Id, MatchId = match.Id };
        if (pairs.Count == 0) pairs.Add(opening);
        else pairs[0] = opening;
        Plugin.Logger.LogInfo($"NATIVE TOURNAMENT CAPTURE FIXTURE: stage={stage.StageType}; match={match.Id}; date={date}");
        return match;
    }
}
#endif
