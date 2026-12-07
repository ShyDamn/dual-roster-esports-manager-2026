#if DUALROSTER_TESTING
using HarmonyLib;
using UnityEngine.UI;

namespace DualRoster.QuickMatchOvertime;

internal static class QuickMatchOvertimeNativeChecks
{
    private static readonly (int Winner, int Loser) Expected =
        Environment.GetEnvironmentVariable("DUALROSTER_QUICK_MATCH_DOUBLE") == "1" ? (19, 17) : (28, 25);
    private static bool _searching;
    private static (int Seed, string Winner, Side Start)? _probed;
    internal static bool Checking { get; private set; }

    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && System.IO.File.Exists(
            System.IO.Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")), "quick match uses an isolated career");
        CheckStockRoundCeiling();
        FeatureChecks.Check(GlobalValues.TryGetTodayMatch(out var match) && match != null && !match.IsMatchOver,
            "the copied career has a genuine scheduled player match");
        GlobalValues.CurrentMatch = match;
        var creator = PopupCreator.Instance;
        FeatureChecks.Check(creator.CreateDebugPopup() && creator._debugMatch._currentMatch.Id == match.Id,
            "the native match preview is bound to the actual match");

        Checking = true;
        try
        {
            Click(creator._debugMatch._canvasGo, nameof(PopupStartDebugMatch.ClickQuickMatch));
            Click(creator._debugMatch._quickMatchWindowCg.gameObject, nameof(PopupStartDebugMatch.FastResult));
        }
        finally
        {
            Checking = false;
            MatchAIGenerator.ClearSeed();
        }

        FeatureChecks.Check(match.IsMatchOver && _probed.HasValue && !QuickMatchOvertimeScope.Active,
            "the Risk and Quick Match button played and finalized the native match exactly once");
        CheckMapRecords(match);
        CheckDisplayedScores(creator, match);
        Plugin.Logger.LogInfo("QUICK MATCH MULTIPLE OVERTIMES NATIVE CHECKS PASSED");
    }

    private static void Click(UnityEngine.GameObject panel, string method)
    {
        var button = panel.GetComponentsInChildren<Button>(false).SingleOrDefault(candidate =>
            Enumerable.Range(0, candidate.onClick.GetPersistentEventCount()).Any(i => candidate.onClick.GetPersistentMethodName(i) == method));
        FeatureChecks.Check(button != null && button.interactable, $"the visible native {method} button is wired and available");
        button!.onClick.Invoke();
    }

    private static void CheckStockRoundCeiling()
    {
        var longest = 0;
        var overtime = 0;
        for (var seed = 1; seed <= 500; seed++)
        {
            MatchAIGenerator.SetSeed(seed);
            var rounds = MatchAIGenerator.GenerateRoundWinners("team-a", "team-b", "team-a", 0, MapType.Mirage, Side.CT);
            longest = Math.Max(longest, rounds.Count);
            if (rounds.Count > OvertimeRounds.RegulationRounds) overtime++;
        }
        MatchAIGenerator.ClearSeed();
        FeatureChecks.Check(longest == 30 && overtime > 0, "500 current vanilla samples reproduce the 16:14 ceiling");
        Plugin.Logger.LogInfo($"QUICK MATCH VANILLA SAMPLE: {overtime}/500 maps reached overtime, 0/500 reached a second overtime.");
    }

    internal static void SeedTestMap(string teamA, string teamB, string forcedWinner, ref float advantage, MapType map, Side side)
    {
        if (_searching || _probed.HasValue || !Checking || !QuickMatchOvertimeScope.Active) return;

        // Keep this isolated fixture balanced regardless of which series winner the save rolls.
        advantage = 0;
        var target = Expected.Winner + Expected.Loser;
        _searching = true;
        try
        {
            for (var seed = 1; seed <= 40_000; seed++)
            {
                MatchAIGenerator.SetSeed(seed);
                var rounds = MatchAIGenerator.GenerateRoundWinners(teamA, teamB, forcedWinner, advantage, map, side);
                if (rounds.Count != target) continue;

                _probed = (seed, forcedWinner, side);
                MatchAIGenerator.SetSeed(seed);
                return;
            }
        }
        finally { _searching = false; }

        throw new InvalidOperationException($"No native seed produced {target} rounds for {teamA} / {teamB}, bias {advantage:F3}.");
    }

    private static void CheckMapRecords(DataMatch match)
    {
        var maps = match.MapStats.ToArray();
        CheckMap(maps[0], match, Expected.Winner, Expected.Loser);
        FeatureChecks.Check(maps.Count(map => map.WinnerTeamId == match.Team1Id) == match.Team1Score &&
            maps.Count(map => map.WinnerTeamId == match.Team2Id) == match.Team2Score,
            "recorded map winners agree with the native series result");
    }

    private static void CheckMap(MapOverallRecord map, DataMatch match, int winnerScore, int loserScore)
    {
        var probe = _probed!.Value;
        var totalRounds = winnerScore + loserScore;
        var loser = probe.Winner == match.Team1Id ? match.Team2Id : match.Team1Id;
        FeatureChecks.Check(map.WinnerTeamId == probe.Winner && map.GetTeamScore(probe.Winner) == winnerScore &&
            map.GetTeamScore(loser) == loserScore, $"native quick map saved {winnerScore}:{loserScore}, seed {probe.Seed}");

        var expectedCtA = Enumerable.Range(1, totalRounds).Count(round => MatchAIGenerator.SideInRound(probe.Start, round) == Side.CT);
        CheckTeam(map.TeamStats[match.Team1Id], totalRounds, expectedCtA);
        CheckTeam(map.TeamStats[match.Team2Id], totalRounds, totalRounds - expectedCtA);
    }

    private static void CheckTeam(TeamMapStats stats, int totalRounds, int expectedCt)
    {
        FeatureChecks.Check(stats.StatsBySide[Side.CT].Played == expectedCt &&
            stats.StatsBySide[Side.T].Played == totalRounds - expectedCt, $"native sides add up across {totalRounds} rounds");
        var players = stats.PlayerMapStats;
        var ids = stats._playerIds.ToArray();
        FeatureChecks.Check(ids.Length == 5 && ids.All(id => players[id].RoundResults.Count == totalRounds && players[id].AVGBankPerRound > 0),
            "every extra overtime round is included in the five native player records and economy");
    }

    private static void CheckDisplayedScores(PopupCreator creator, DataMatch match)
    {
        creator.CloseMatchPopups();
        creator.ShowMatchDetails(match.Id);
        var rows = creator._matchDetailsPopup.GetComponentsInChildren<MapDetailsRow>(false).Where(row => row.Stats != null).ToArray();
        FeatureChecks.Check(rows.Length > 0, "native match details has a recorded map row");
        CheckDisplayedScore(rows[0], Expected.Winner, Expected.Loser);
    }

    private static void CheckDisplayedScore(MapDetailsRow row, int winner, int loser)
    {
        var values = new[] { row._t1Score.text, row._t2Score.text };
        FeatureChecks.Check(values.Contains(winner.ToString()) && values.Contains(loser.ToString()),
            $"the native match details display {winner}:{loser}");
    }
}

[HarmonyPatch(typeof(MatchAIGenerator), nameof(MatchAIGenerator.GenerateRoundWinners))]
internal static class NativeQuickMatchSeedProbe
{
    private static void Prefix(string __0, string __1, string __2, ref float __3, MapType __4, Side __5) =>
        QuickMatchOvertimeNativeChecks.SeedTestMap(__0, __1, __2, ref __3, __4, __5);
}
#endif
