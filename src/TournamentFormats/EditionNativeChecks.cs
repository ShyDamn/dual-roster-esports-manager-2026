#if DUALROSTER_TESTING
using DualRoster.CareerQualifiers;

namespace DualRoster.TournamentFormats;

internal static class EditionNativeChecks
{
    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "edition formats use an isolated native career");
        var today = GlobalValues.CurrentDate;
        var firstDay = today.Date.AddDays(40);
        try
        {
            var krakow = Create(EditionFormat.KrakowKey, firstDay.AddDays(11), 24);
            var epl = Create(EditionFormat.ProLeagueKey, firstDay.AddDays(14), 24);
            var atlanta = Create(AtlantaQualifierFormat.LanKey, firstDay.AddDays(6), 16);
            var regional = Create(EditionFormat.RegionalEdition(today.Year).Key, firstDay.AddDays(6), 8, false);
            CheckKrakow(krakow);
            CheckEpl(epl);
            CheckAtlanta(atlanta);
            CheckLeague(regional);
        }
        finally { GlobalValues.CurrentDate = today; }
        Plugin.Logger.LogInfo("EDITION NATIVE CHECKS PASSED");
    }

    private static DataTournament Create(string key, Il2CppSystem.DateTime final, int teams, bool lan = true)
    {
        var fixture = new DataTournament
        {
            Id = "dr-test-edition-" + Guid.NewGuid().ToString("N"), CupId = key, Name = "Тест", HasSchedule = true,
            Tier = lan ? TournamentType.T1 : TournamentType.T2, IsLan = lan, DateEnd = final, Rating = 3.5f
        };
        fixture.Setup(10000, 1000);
        FeatureChecks.Check(fixture.ParticipantCountTarget == teams && EditionFormat.Active(fixture) != null,
            $"edition {key} has a native bracket for {teams} entrants");
        FeatureChecks.Check(fixture.DateRegistration.Ticks < fixture.DateQualification.Ticks &&
            fixture.DateQualification.Ticks < fixture.DateStart.Ticks, "registration precedes the configured bracket");

        foreach (var team in DataTeams.ERSTable().ToArray().Where(team => !Rules.IsPlayerTeam(team) &&
            !team.IsDisbanded && team.MainSquad.Count == 5 && (lan || EditionRegionalFieldScope.InEurope(team))).Take(teams))
            fixture.AddParticipant(team.Id);
        FeatureChecks.Check(fixture.Participants.Count == teams, "the fixture has the full field");
        foreach (var entry in fixture.Participants)
        {
            entry.Value.IsActive = true;
            entry.Value.EntryState = TournamentEntryState.AutoQualified;
        }
        fixture.Initialize();
        fixture.Seed();
        DataTournaments.Add(fixture);
        fixture.Start();
        return fixture;
    }

    private static void CheckKrakow(DataTournament fixture)
    {
        var first = fixture.Stages[0];
        var groups = fixture.Stages[1];
        FeatureChecks.Check(EditionFormat.IsKrakow(first) && EditionFormat.IsKrakowGroups(groups) &&
            first.Participants.Count == 16 && groups.Participants.Count == 8, "Krakow has 16 play-in entrants and eight group seeds");
        FeatureChecks.Check(PlayStage(fixture).Length == 20 && first.GetAdvancedTeams().Count == 8 &&
            groups.Participants.Count == 16, "Krakow play-in advances eight teams after twenty series");
        fixture.MoveToNextStage();
        FeatureChecks.Check(PlayStage(fixture).Length == 24 && groups.GetAdvancedTeams().Count == 6 &&
            groups.GetAdvancedTeams().ToArray().GroupBy(team => team.GroupIndex).All(group => group.Count() == 3),
            "Krakow's two eight-team double-elimination groups advance three each");
        fixture.MoveToNextStage();
        CheckPlayoff(fixture, 6, 6);
    }

    private static void CheckEpl(DataTournament fixture)
    {
        var first = fixture.Stages[0];
        var second = fixture.Stages[1];
        FeatureChecks.Check(first.TryCast<SwissStage>() != null && second.TryCast<SwissStage>() != null &&
            first.Participants.Count == 16 && second.Participants.Count == 8,
            "EPL has 16 first-stage entrants and eight direct stage-two seeds");
        var firstMatches = PlayStage(fixture);
        FeatureChecks.Check(firstMatches.Length == 33 && firstMatches.All(match => match.SeriesType == SeriesType.Bo3) &&
            second.Participants.Count == 16, "EPL stage 1 advances eight to a full second Swiss stage");
        fixture.MoveToNextStage();
        var secondMatches = PlayStage(fixture);
        FeatureChecks.Check(secondMatches.Length == 33 && secondMatches.All(match => match.SeriesType == SeriesType.Bo3) &&
            fixture.Stages[2].Participants.Count == 8, "EPL stage 2 advances eight to playoffs");
        fixture.MoveToNextStage();
        CheckPlayoff(fixture, 8, 8);
    }

    private static void CheckAtlanta(DataTournament fixture)
    {
        FeatureChecks.Check(fixture.Stages.Count == 2 && fixture.CurrentStage.Participants.Count == 16 &&
            PlayStage(fixture).Length == 24 && fixture.Stages[1].Participants.Count == 6,
            "Atlanta starts with two eight-team groups and advances six to playoffs");
    }

    private static void CheckLeague(DataTournament fixture)
    {
        var matches = PlayStage(fixture);
        FeatureChecks.Check(matches.Length == 28 && matches.Select(match =>
            string.CompareOrdinal(match.Team1Id, match.Team2Id) < 0 ? (match.Team1Id, match.Team2Id) : (match.Team2Id, match.Team1Id))
            .Distinct().Count() == 28 && fixture.CurrentStage.Participants.ToArray().All(team => team.Games == 7),
            "each regional league club plays seven best-of-three series against seven opponents");
    }

    private static void CheckPlayoff(DataTournament fixture, int field, int series)
    {
        var stage = fixture.CurrentStage;
        var matches = PlayStage(fixture);
        var final = matches.Single(match => match.Type == TypeMatch.FINAL);
        var bronze = MatchStorage.Get(EditionStageRules.Bronze(stage)?.Pairs[0].MatchId);
        var places = stage.GetFinalRanking().ToArray().Select(team => team.TeamId).ToArray();
        FeatureChecks.Check(stage.Participants.Count == field && matches.Length == series &&
            final.SeriesType == SeriesType.Bo5 && bronze is { IsMatchOver: true, SeriesType: SeriesType.Bo3 } &&
            places.Take(4).SequenceEqual(new[] { final.WinnerId, final.LosserId, bronze.WinnerId, bronze.LosserId }),
            "native playoffs report the BO5 champion and BO3 third place in order");
    }

    private static DataMatch[] PlayStage(DataTournament fixture)
    {
        var stage = fixture.CurrentStage;
        var matches = new List<DataMatch>();
        for (var index = 0; index < stage.Rounds.Count; index++)
        {
            var wave = stage.Rounds[index];
            GlobalValues.CurrentDate = wave[0].DateTime.Date;
            fixture.ProcessCurrentStage();
            FeatureChecks.Check(stage.Round == index + 1,
                $"native {fixture.CupId} {stage.StageType} wave {index + 1} opens");
            foreach (var bucket in wave)
            foreach (var pair in bucket.Pairs)
            {
                if (!pair.HasMatch) continue;
                var match = MatchStorage.Get(pair.MatchId);
                MatchesEngine.Instance.ProccesAIMatch(match, true);
                FeatureChecks.Check(match.IsMatchOver, "the native simulation records a finished series");
                matches.Add(match);
            }
        }
        FeatureChecks.Check(fixture.IsCurrentStageFinished(), $"native {fixture.CupId} {stage.StageType} completes");
        return matches.ToArray();
    }
}
#endif
