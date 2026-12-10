#if DUALROSTER_TESTING
using DualRoster.Shared;

namespace DualRoster.NationalYouth;

internal static class NationalYouthNativeChecks
{
    internal static void Run()
    {
        var isolatedSave = Environment.GetEnvironmentVariable("DUALROSTER_TEST_SAVE");
        FeatureChecks.Check(Plugin.TestMode && !string.IsNullOrEmpty(isolatedSave) &&
            File.Exists(Path.Combine(isolatedSave, ".dualroster-test-copy")), "a marked isolated youth career is loaded");
        var date = new DateTime(GlobalValues.CurrentDate.Ticks);
        var first = new DateOnly(date.Year, date.Month, 1);
        var titles = NationalYouthHistory.ReadTitles(first, DataStandings.Ledger);
        var waves = NationalYouthHistory.Waves(DateOnly.FromDateTime(date));
        var prior = Players();
        var clubCountry = GlobalValues.DataTeam.Country;
        var localYouth = prior.Where(player => !player.Retired && player.Age <= 20 &&
            CountrySpellings.SameCountry(player.Country, clubCountry)).ToArray();
        Plugin.Logger.LogInfo($"NATIONAL YOUTH SNAPSHOT: {date:yyyy-MM-dd}; titles={string.Join(", ", titles.Select(value => $"{value.Country}/{value.Weight}/{value.Finished:yyyy-MM-dd}"))}; " +
            $"waves={string.Join(", ", waves.Select(wave => $"{wave.Country}/{wave.ExtraDraws}"))}; " +
            $"home={clubCountry}; homeU21={localYouth.Length}; homeU21FromFaceIt={localYouth.Count(player => player.FromFaceIt)}; " +
            $"homeU21FreeAgents={localYouth.Count(player => string.IsNullOrEmpty(player.TeamId))}.");

        var oldIds = prior.Select(player => player.Id).ToHashSet(StringComparer.Ordinal);
        var startingDebt = RetirementRoll.BirthsOwed;
        try
        {
            NationalYouthGeneration.TestCountryPicks = 0;
            NationalYouthGeneration.TestWaves = new[] { new YouthWave("Poland", 1800) };
            NationalYouthGeneration.TestDraw = 0;
            RetirementRoll.BirthsOwed = 10;
            PlayerGeneration.Instance.ChecForCreateEvent();
            var newcomers = Players().Where(player => !oldIds.Contains(player.Id)).ToArray();
            var local = newcomers.Where(player => CountrySpellings.SameCountry(player.Country, "Poland")).ToArray();
            FeatureChecks.Check(newcomers.Length == 10 && RetirementRoll.BirthsOwed == 0,
                "the native retirement replacement quota is unchanged");
            FeatureChecks.Check(NationalYouthGeneration.TestCountryPicks > 0 && local.Length >= NationalYouthGeneration.TestCountryPicks,
                "native replacement generation uses the boosted country's names and records");
            FeatureChecks.Check(local.All(player => !player.Retired && string.IsNullOrEmpty(player.TeamId) &&
                !string.IsNullOrEmpty(player.Name) && DataPlayers.Get(player.Id)?.Pointer == player.Pointer),
                "native Polish newcomers are searchable by ID as unsigned players");
            FeatureChecks.Check(local.Any(player => player.Age is >= 15 and <= 20 && player.Potential >= .839f),
                "the boosted cohort contains a recruitable Polish prospect with high potential");
            Plugin.Logger.LogInfo($"NATIONAL YOUTH CHECKS PASSED: native births={newcomers.Length}, Polish={local.Length}, " +
                $"quality candidates={local.Count(player => player.Age <= 20 && player.Potential >= .839f)}.");
        }
        finally
        {
            RetirementRoll.BirthsOwed = startingDebt;
            NationalYouthGeneration.TestWaves = null;
            NationalYouthGeneration.TestDraw = null;
        }
    }

    private static DataPlayer[] Players()
    {
        var list = DataPlayers.List;
        var count = list.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        return Enumerable.Range(0, count).Select(index => list[index]).ToArray();
    }
}
#endif
