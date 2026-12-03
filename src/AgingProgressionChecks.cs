#if DUALROSTER_TESTING
using System.Globalization;

namespace DualRoster;

internal static class AgingProgressionChecks
{
    private const int AnnualRetirements = 6;
    private const int LastYear = 2039;

    internal static void Run()
    {
        if (!Plugin.TestMode || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DUALROSTER_CREATE_TEST_CAREER")))
            throw new InvalidOperationException("Population cycles require a fresh isolated career.");
        var firstYear = GlobalValues.CurrentDate.Year;
        FeatureChecks.Check(firstYear == 2026, "population cycles start in a new 2026 career");
        var startingDebt = RetirementRoll.BirthsOwed;
        var startingDate = GlobalValues.CurrentDate;
        var normalShare = PlayerGeneration._wonderkidPercent;
        var output = new List<string> { "year,retired,new_players,youngest,oldest,maximum_potential" };
        DevelopmentDiagnostics.SetPopulationCorrectionOverride(true);
        try
        {
            for (var year = firstYear; year <= LastYear; year++)
                output.Add(RunOneYear(year, normalShare));
            var report = ScoutingReport.Build(GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam());
            FeatureChecks.Check(report != null, "the scouting report still opens at the end of the 2039 cycle");
        }
        finally
        {
            DevelopmentDiagnostics.SetPopulationCorrectionOverride(null);
            RetirementRoll.BirthsOwed = startingDebt;
            GlobalValues.CurrentDate = startingDate;
        }
        File.WriteAllLines(Path.Combine(MessagePackStorage.PATH, "population-cycles.csv"), output);
        Plugin.Logger.LogInfo($"CAREER GENERATION CYCLES PASSED: years={firstYear}-{LastYear}; births={AnnualRetirements * output.Count - AnnualRetirements}");
    }

    private static string RunOneYear(int year, float nativeShare)
    {
        GlobalValues.CurrentDate = new Il2CppSystem.DateTime(year, 7, 1);
        var before = DevelopmentDiagnostics.CaptureWorld();
        var known = before.Select(player => player.Id).ToHashSet(StringComparer.Ordinal);
        var retirements = before.Where(player => !player.Retired && player.Age >= 35 && string.IsNullOrEmpty(player.TeamId))
            .OrderByDescending(player => player.Age).ThenBy(player => player.Id, StringComparer.Ordinal).Take(AnnualRetirements).ToArray();
        FeatureChecks.Check(retirements.Length == AnnualRetirements, $"{year}: older free agents are available for a controlled retirement cycle");
        RetirementRoll.BirthsOwed = 0;
        foreach (var player in retirements) RetirementRoll.ForceRetire(DataPlayers.Get(player.Id));
        FeatureChecks.Check(RetirementRoll.BirthsOwed == AnnualRetirements, $"{year}: native retirements create exactly six replacement credits");
        PlayerGeneration.Instance.ChecForCreateEvent();
        var newcomers = DevelopmentDiagnostics.CaptureWorld().Where(player => !known.Contains(player.Id)).ToArray();
        Plugin.Logger.LogInfo($"CAREER GENERATION {year}: new={newcomers.Length}; debt={RetirementRoll.BirthsOwed}; ages={string.Join(",", newcomers.Select(player => player.Age))}");
        FeatureChecks.Check(newcomers.Length == AnnualRetirements && RetirementRoll.BirthsOwed == 0 &&
            newcomers.All(player => player.Age is >= 12 and <= 29 && !player.Retired), $"{year}: native generation creates six age-appropriate replacements");
        FeatureChecks.Check(PlayerGeneration._wonderkidPercent == nativeShare, $"{year}: the native talent rate is restored after the population correction");
        return string.Create(CultureInfo.InvariantCulture,
            $"{year},{retirements.Length},{newcomers.Length},{newcomers.Min(player => player.Age)},{newcomers.Max(player => player.Age)},{newcomers.Max(player => player.Potential):F4}");
    }
}
#endif
