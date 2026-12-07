#if DUALROSTER_TESTING
using UnityEngine.UI;

namespace DualRoster.ScoutAssignments;

internal static class ScoutAssignmentChecks
{
    internal static void Run()
    {
        var menu = MainWindows.Instance;
        menu.SwitchWindows("scouting");
        var window = menu._scouting.Cast<ScoutingWindow>();
        window.ShowPlayer();
        var expanded = ScoutEventEngine.CollectReportCandidates(GlobalValues.DataTeam).ToArray();
        var filters = window._playerScouting._filters;
        var keys = filters.Nation._keyOptions;
        var poland = Enumerable.Range(0, keys.Count).Single(index => CountrySpellings.SameCountry(keys[index], "Poland"));
        filters.Nation._dropdown.value = poland;
        filters.Age.Min = 0;
        filters.Age.Max = 21;
        var footer = window.transform.Find("DualRosterScoutGoal");
        footer.Find("DualRosterSaveScoutGoal").GetComponent<Button>().onClick.Invoke();
        filters.Nation.Reset();
        filters.Age.Max = 0;

        var assignment = CareerScoutAssignments.Current();
        FeatureChecks.Check(assignment.MaximumAge == 21 && CountrySpellings.SameCountry(assignment.Country, "Poland"),
            "the native scouting screen saves Poland and age under 22 independently of browsing filters");
        var candidates = ScoutEventEngine.CollectReportCandidates(GlobalValues.DataTeam);
        Plugin.Logger.LogInfo($"SCOUT POOL: initial={expanded.Length}, eligible={expanded.Count(IsPolishUnder22)}, filtered={candidates.Count}.");
        FeatureChecks.Check(candidates.Count > 0 && candidates.ToArray().All(IsPolishUnder22),
            "every eligible player in the native scout reports pool is Polish and under 22");
        VerifyNewReport(candidates.Count);
        UiPreviewChecks.Begin(() =>
        {
            footer.Find("DualRosterClearScoutGoal").GetComponent<Button>().onClick.Invoke();
            FeatureChecks.Check(!CareerScoutAssignments.Current().IsRestricted, "the native reset clears the saved scouting goal");
            Plugin.Logger.LogInfo("SCOUT ASSIGNMENT NATIVE CHECKS PASSED");
        });
    }

    private static void VerifyNewReport(int candidateCount)
    {
        var before = DataEmails.Emails.ToArray().Select(mail => mail.Pointer).ToHashSet();
        ScoutEventEngine.Instance.TriggerScoutReportManual();
        var reports = DataEmails.Emails.ToArray().Where(mail => !before.Contains(mail.Pointer))
            .Select(mail => mail.Content?.TryCast<ScoutRecomendationContent>()).Where(content => content != null).ToArray();
        foreach (var report in reports)
            FeatureChecks.Check(report!._playersId.Count > 0 && report._playersId.ToArray().All(id => IsPolishUnder22(DataPlayers.Get(id))),
                "the newly generated native scout email only proposes players who meet the current goal");
        Plugin.Logger.LogInfo($"NATIVE SCOUT GOAL: eligible players={candidateCount}, new reports={reports.Length}.");
    }

    private static bool IsPolishUnder22(DataPlayer? player) =>
        player != null && player.Age < 22 && CountrySpellings.SameCountry(player.Country, "Poland");
}
#endif
