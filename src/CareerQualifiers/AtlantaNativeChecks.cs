#if DUALROSTER_TESTING
namespace DualRoster.CareerQualifiers;

internal static class AtlantaNativeChecks
{
    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "Atlanta brackets use an isolated native career");
        var today = GlobalValues.CurrentDate;
        try
        {
            GlobalValues.CurrentDate = AtlantaQualifierFormat.InviteDay;
            var open = Create(AtlantaQualifierFormat.OpenKey, 2, 8);
            var closed = Create(AtlantaQualifierFormat.ClosedKey, 2, 12);
            var lan = Create(AtlantaQualifierFormat.LanKey, 5, 17, true);
            AtlantaQualifierRuntime.CaptureSnapshot();

            var openMatches = Play(open, AtlantaBracketPlan.Open);
            var openWinners = AtlantaQualifierRuntime.Earned(open);
            FeatureChecks.Check(openWinners.Length == 4 && openMatches.Count(match => match.SeriesType == SeriesType.Bo1) == 8 &&
                openMatches.Where(match => match.SeriesType == SeriesType.Bo3).Select(match => match.WinnerId).SequenceEqual(openWinners),
                "Atlanta open runs eight BO1s and four BO3s whose unique winners qualify");

            var closedMatches = Play(closed, AtlantaBracketPlan.Closed);
            var finalists = AtlantaQualifierRuntime.Earned(closed);
            var carried = openWinners.Count(closed.Participants.ContainsKey);
            FeatureChecks.Check(openWinners.All(closed.Participants.ContainsKey) && closed.Participants.Count == 16 &&
                closedMatches.Length == 29 && closedMatches.All(match => match.SeriesType == SeriesType.Bo3) && finalists.Length == 2,
                $"four open qualifiers advance into a full 16-team closed field with 29 BO3s and two LAN places " +
                $"(advanced {carried}, field {closed.Participants.Count}, series {closedMatches.Length}, LAN {finalists.Length})");
            FeatureChecks.Check(closedMatches.Where(match => match.Type is TypeMatch.UB_FINAL or TypeMatch.LB_FINAL)
                .Select(match => match.WinnerId).SequenceEqual(finalists), "upper and lower deciders alone determine the LAN qualifiers");

            lan.State = TournamentState.Qualification;
            GlobalValues.CurrentDate = lan.DateQualification;
            AtlantaQualifierRuntime.CloseRegistration(lan);
            AtlantaQualifierRuntime.CloseRegistration(lan);
            FeatureChecks.Check(lan.Participants.Count == 16 && finalists.All(lan.Participants.ContainsKey),
                "the two earned LAN seats and the 16-team field survive registration retry");
        }
        finally { GlobalValues.CurrentDate = today; }
        Plugin.Logger.LogInfo("ATLANTA NATIVE CHECKS PASSED");
    }

    private static DataTournament Create(string key, int month, int day, bool lan = false)
    {
        var tournament = new DataTournament
        {
            Id = "dr-test-atlanta-" + Guid.NewGuid().ToString("N"), CupId = key, LogoKey = key,
            Name = "Тест", HasSchedule = true, IsLan = lan, Tier = lan ? TournamentType.T1 : TournamentType.T2,
            Rating = 3f, DateEnd = new Il2CppSystem.DateTime(2026, month, day)
        };
        tournament.Setup(1000, 0);
        DataTournaments.Add(tournament);
        DataTournaments.RefreshActiveTournamentsCache(true);
        return tournament;
    }

    private static DataMatch[] Play(DataTournament fixture, AtlantaBracketPlan plan)
    {
        GlobalValues.CurrentDate = fixture.DateQualification;
        fixture.State = TournamentState.Qualification;
        TournamentEngine.Instance.InitializeQualification(fixture);
        FeatureChecks.Check(fixture.Participants.Count == 16, $"{fixture.CupId} seats a full native field");
        fixture.Initialize();
        fixture.Seed();
        fixture.Start();
        var stage = fixture.CurrentStage;
        FeatureChecks.Check(AtlantaNativeBracket.Plan(stage) == plan && stage.Participants.Count == 16,
            $"{fixture.CupId} seeds the sixteen participants into its exact graph");

        var matches = new List<DataMatch>();
        for (var index = 0; index < stage.Rounds.Count; index++)
        {
            var wave = stage.Rounds[index];
            GlobalValues.CurrentDate = wave[0].DateTime.Date;
            fixture.ProcessCurrentStage();
            FeatureChecks.Check(stage.Round == index + 1, $"{fixture.CupId} opens wave {index + 1}");
            foreach (var bucket in wave)
            {
                var pair = bucket.Pairs[0];
                FeatureChecks.Check(pair.HasMatch && pair.Team1Id != pair.Team2Id, "each native fixture has two distinct rosters");
                var match = MatchStorage.Get(pair.MatchId);
                MatchesEngine.Instance.ProccesAIMatch(match, true);
                FeatureChecks.Check(match.IsMatchOver, "the native simulation records a finished series");
                matches.Add(match);
            }
        }
        FeatureChecks.Check(fixture.IsCurrentStageFinished() && matches.Count == plan.Games.Length,
            $"{fixture.CupId} played every published slot before finishing");
        fixture.Finish();
        return matches.ToArray();
    }
}
#endif
