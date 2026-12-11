#if DUALROSTER_TESTING
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.TournamentFormats;

internal static class TournamentMatchDayNativeChecks
{
    private static bool _forceCupWin;

    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "same-day quick matches use a marked isolated career");
        var club = GlobalValues.DataTeam;
        var calendar = CalendarController.Instance;
        var today = GlobalValues.CurrentDate.Date;
        var fixture = CreateFixture(club, today);
        var stage = fixture.CurrentStage;
        var played = new HashSet<string>(StringComparer.Ordinal);

        FeatureChecks.Check(stage.Round == 1 && TournamentMatchDay.PossibleLaterSlots(fixture).SequenceEqual(new[] { 840, 1020 }),
            "two later slots are conditional while the first round is live");
        var opening = GlobalValues.TodayMatches.ToArray().FirstOrDefault(match =>
            match.TournamentId == fixture.Id && MatchesEngine.IsOurMatch(match));
        FeatureChecks.Check(opening != null && GlobalValues.TryGetTodayMatch(out var nativeOpening) && nativeOpening?.Id == opening.Id,
            $"native selection sees the opening series, seeded={stage.Participants.Count}, queued={GlobalValues.TodayMatches.Count}");
        if (Environment.GetEnvironmentVariable("DUALROSTER_TEST_TOURNAMENT_UI") == "1")
            TournamentRouteNativeChecks.VerifyOpening(fixture, 660, new[] { 840, 1020 });
        calendar.CheckForEvents();
        var nextOpponentIsNew = new HashSet<string>(StringComparer.Ordinal);
        foreach (var minute in new[] { 660, 840, 1020 })
        {
            FeatureChecks.Check(GlobalValues.TryGetTodayMatch(out var match) &&
                match != null && match.TournamentId == fixture.Id && !match.IsMatchOver && played.Add(match.Id) &&
                TournamentMatchDay.TryDescribe(match, out var wave) && wave == minute,
                $"the native calendar has a new playable fixture at minute {minute}");
            var opponent = match.Team1Id == club.Id ? match.Team2Id : match.Team1Id;
            FeatureChecks.Check(nextOpponentIsNew.Add(opponent), "live cup advancement matches a new opponent");
            GlobalValues.CurrentMatch = match;
            PlayQuickMatch(match);
            FeatureChecks.Check(match.IsMatchOver && !match.ByTechicalIssue && match.MapStats.Count == 1 &&
                GlobalValues.CurrentDate.Date.Ticks == today.Ticks, "the actual quick match records maps on the same day");
            if (minute != 660) continue;
            var next = GlobalValues.TodayMatches.ToArray().Single(candidate =>
                candidate.TournamentId == fixture.Id && !candidate.IsMatchOver && MatchesEngine.IsOurMatch(candidate));
            var index = GlobalValues.TodayMatches.ToArray().ToList().FindIndex(candidate => candidate.Id == next.Id);
            GlobalValues.TodayMatches.RemoveAt(index);
            TournamentMatchDay.BeforeCalendarSelection();
            TournamentMatchDay.BeforeCalendarSelection();
            FeatureChecks.Check(GlobalValues.TodayMatches.ToArray().Count(candidate => candidate.Id == next.Id) == 1,
                "the saved pairing reconstructs its missing queue entry exactly once");
        }
        FeatureChecks.Check(stage.IsFinished() && fixture.IsCurrentStageFinished() &&
            !GlobalValues.TodayMatches.ToArray().Any(match => match.TournamentId == fixture.Id && !match.IsMatchOver) &&
            GlobalValues.TodayMatches.ToArray().Count(match => match.TournamentId == fixture.Id) == 7,
            "three native rounds completed exactly seven distinct bracket fixtures");
        Plugin.Logger.LogInfo("TOURNAMENT MATCH DAY NATIVE CHECKS PASSED");
    }

    private static DataTournament CreateFixture(DataTeam club, Il2CppSystem.DateTime today)
    {
        PopupCreator.SuppressMatchPopups = false;
        GlobalValues.TodayMatches.Clear();
        GlobalValues.CurrentMatch = null;
        var key = "dr-test-match-day-" + Guid.NewGuid().ToString("N");
        var fixture = new DataTournament
        {
            Id = key, CupId = key, LogoKey = key, HasSchedule = true, IsLan = false,
            Tier = TournamentType.T3, Rating = 2f, Name = "Тест", DateEnd = today.AddDays(1), Country = "France"
        };
        fixture.Setup(1000, 0);
        var cup = new PlayOffStage(StageType.Playoff) { PartCount = 8 };
        fixture.Stages.Clear();
        fixture.Stages.Add(cup);
        cup.SetupBuckets(today);
        foreach (var row in cup.Rounds)
        foreach (var bucket in row.Value)
        {
            bucket.DateTime = today.AddHours(11 + row.Key * 3);
            bucket.SeriesType = SeriesType.Bo1;
        }

        fixture.AddParticipant(club.Id);
        foreach (var team in DataTeams.ERSTable().ToArray().Where(team => !Rules.IsPlayerTeam(team) &&
            !team.IsDisbanded && team.MainSquad.Count == 5).Take(7)) fixture.AddParticipant(team.Id);
        foreach (var entry in fixture.Participants)
        {
            entry.Value.IsActive = true;
            entry.Value.EntryState = TournamentEntryState.AutoQualified;
        }
        fixture.Initialize();
        fixture.Seed();
        DataTournaments.Add(fixture);
        fixture.Start();
        DataTournaments.RefreshActiveTournamentsCache(true);
        fixture.ProcessCurrentStage();
        return fixture;
    }

    private static void PlayQuickMatch(DataMatch match)
    {
        var creator = PopupCreator.Instance;
        FeatureChecks.Check(creator.CreateDebugPopup() && creator._debugMatch._currentMatch.Id == match.Id,
            "native preview opens the selected fixture");
        _forceCupWin = true;
        try
        {
            Click(creator._debugMatch._canvasGo, nameof(PopupStartDebugMatch.ClickQuickMatch));
            Click(creator._debugMatch._quickMatchWindowCg.gameObject, nameof(PopupStartDebugMatch.FastResult));
        }
        finally { _forceCupWin = false; }
        creator._debugMatch.Close();
    }

    private static void Click(GameObject panel, string method)
    {
        var button = panel.GetComponentsInChildren<Button>(false).Single(candidate =>
            Enumerable.Range(0, candidate.onClick.GetPersistentEventCount())
                .Any(index => candidate.onClick.GetPersistentMethodName(index) == method));
        FeatureChecks.Check(button.interactable, $"actual {method} control remains enabled");
        button.onClick.Invoke();
    }

    [HarmonyPatch(typeof(MatchOddsCalculator), nameof(MatchOddsCalculator.Resolve))]
    private static class KnownWinnerForProgressionTest
    {
        private static bool Prefix(ref SeriesResult __result)
        {
            if (!_forceCupWin || GlobalValues.CurrentMatch is not { } match || !MatchesEngine.IsOurMatch(match))
                return true;
            _forceCupWin = false;
            try { __result = MatchesEngine.ForceSeries(match, match.Team1Id == GlobalValues.DataTeam.Id); }
            finally { _forceCupWin = true; }
            return false;
        }
    }
}
#endif
