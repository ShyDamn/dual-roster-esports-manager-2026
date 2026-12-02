using DualRoster.Development;

var checks = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("FAIL " + label);
    Console.WriteLine("PASS " + label);
    checks++;
}

var probe = new WorldCohortDiagnostic();
var first = new[]
{
    new PlayerObservation("a", "A", "main", 17, 20, 50, 40, false),
    new PlayerObservation("b", "B", "academy", 19, 22, 55, 35, false),
    new PlayerObservation("c", "C", "other", 23, 30, 48, 60, false),
    new PlayerObservation("d", "D", "other", 28, 34, 40, 62, false),
    new PlayerObservation("e", "E", "other", 31, 38, 42, 65, false)
};
var baseline = probe.Observe(new DateTime(2038, 1, 1), first);
Check(baseline.ActivePlayers == 5 && baseline.Under18 == 1 && baseline.Age18To20 == 1, "first snapshot reports age cohorts");
Check(baseline.NewIdsSinceLastSample == 0 && baseline.RetirementTransitionsSinceLastSample == 0, "baseline has no false turnover");

var second = probe.Observe(new DateTime(2038, 2, 1), new[]
{
    first[0], first[1], first[2],
    first[3] with { Retired = true }, first[4],
    new PlayerObservation("f", "F", "other", 18, 25, 60, 45, false)
});
Check(second.ActivePlayers == 5 && second.NewIdsSinceLastSample == 1 && second.RetirementTransitionsSinceLastSample == 1,
    "later snapshot measures new IDs, retirement and replacement balance");
Check(second.NewUnder21IdsSinceLastSample == 1, "diagnostic distinguishes newly observed young players");
Check(second.NetPopulationChangeSinceLastSample == 0, "turnover does not imply population growth");
Check(probe.Observations.Count == 2 && probe.ToCsv().Contains("2038-02-01,5,"), "diagnostic exports stable CSV snapshots");

var duplicate = probe.Observe(new DateTime(2038, 3, 1), new[] { first[0], first[0] with { Rating = 21 } });
Check(duplicate.ActivePlayers == 1, "duplicate native IDs are deduplicated before cohort counts");

Check(!PopulationBalancePolicy.Evaluate(100, 4, .4f, false).Apply, "correction defaults off");
Check(!PopulationBalancePolicy.Evaluate(24, 0, .4f, true).Apply, "small world sample never adjusts generation");
var adjusted = PopulationBalancePolicy.Evaluate(100, 5, .4f, true);
Check(adjusted.Apply && Math.Abs(adjusted.Increase - .1f) < .001f && Math.Abs(adjusted.AdjustedWonderkidShare - .5f) < .001f,
    "severe youth deficit applies a bounded ten-point native-share increase");
Check(!PopulationBalancePolicy.Evaluate(100, 15, .4f, true).Apply, "correction leaves a non-deficit cohort unchanged");
var capped = PopulationBalancePolicy.Evaluate(100, 0, .72f, true);
Check(capped.Apply && Math.Abs(capped.AdjustedWonderkidShare - PopulationBalancePolicy.MaxWonderkidShare) < .001f,
    "correction respects the native-share ceiling");
Check(!PopulationBalancePolicy.Evaluate(100, 0, 50f, true).Apply, "unverified percent scales never alter the native generator");

var history = new Dictionary<string, IReadOnlyList<ProgressPoint>>
{
    ["a"] = new[] { new ProgressPoint(new DateTime(2038, 1, 1), 17, 20, 50, 40), new ProgressPoint(new DateTime(2038, 7, 1), 17, 24, 50, 41) }
};
var currentCohort = first.Select(p => p.Id == "a" ? p with { Rating = 24 } : p).ToArray();
var report = DevelopmentReportBuilder.Build(new DateTime(2038, 7, 1), currentCohort, history);
Check(report.Under21 == 2 && report.Cohorts.Count == 5, "scouting report summarizes young world cohorts");
Check(report.Prospects.First(p => p.Id == "a").ChangeOverSixMonths == 4, "scouting report calculates six-month player progress");
Check(report.Prospects.All(p => p.Age <= 23), "report ranks young prospects only");
var clubReport = DevelopmentReportBuilder.Build(new DateTime(2038, 7, 1), currentCohort, history,
    mainTeamId: "main", academyTeamId: "academy");
Check(clubReport.MainTeamProspects == 1 && clubReport.AcademyProspects == 1 &&
    clubReport.Prospects.First().IsMainRoster, "report prioritizes main and academy prospects and marks the user's roster");
var shortHistory = new Dictionary<string, IReadOnlyList<ProgressPoint>>
{
    ["a"] = new[] { new ProgressPoint(new DateTime(2038, 4, 1), 17, 22, 50, 40), new ProgressPoint(new DateTime(2038, 7, 1), 17, 24, 50, 41) }
};
var shortReport = DevelopmentReportBuilder.Build(new DateTime(2038, 7, 1), currentCohort, shortHistory);
Check(shortReport.Prospects.First(p => p.Id == "a").ChangeOverSixMonths is null,
    "scouting report does not label a shorter history window as six months");

Console.WriteLine($"{checks} development checks passed.");
