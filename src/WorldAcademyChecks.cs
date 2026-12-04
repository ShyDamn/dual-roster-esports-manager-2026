#if DUALROSTER_TESTING
namespace DualRoster;

internal static class WorldAcademyChecks
{
    internal static void VerifyStartingFive()
    {
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        FeatureChecks.Check(main?.Id == "MOUZ" && academy?.Id == "MOUZ NXT", "a fresh career started using the World Updated academy relationship");
        CheckStartingFive(academy!, new[] { "ay0k", "Nikodeon", "eSx", "mixer", "deeN" }, "opdust");
        var vitality = DataTeams.Get("Vitality")?.GetAcademyTeam();
        FeatureChecks.Check(vitality?.Id == "Vitality Academy", "World Updated links Vitality Academy to Team Vitality");
        CheckStartingFive(vitality!, new[] { "lucaZ", "Reqqen", "Katkame", "patrenzo", "Yoghi" }, "Dafra1D");
        Plugin.Logger.LogInfo("NATIVE ACADEMY STARTING FIVE CHECKS PASSED");
    }

    private static void CheckStartingFive(DataTeam academy, string[] expected, string reserve)
    {
        var starters = RosterRules.TournamentRosterRuleService.MainSquadIds(academy);
        Plugin.Logger.LogInfo($"WORLD ACADEMY STARTERS {academy.Id}: {string.Join(",", starters)}");
        FeatureChecks.Check(starters.SequenceEqual(expected), $"World Updated loads the verified five {academy.Id} starters");
        FeatureChecks.Check(academy.FullSquad.Count == 6 && academy.FullSquad.Contains(reserve) && !starters.Contains(reserve),
            $"World Updated keeps {reserve} on the bench for {academy.Id}");
    }

    internal static void Run()
    {
        VerifyStartingFive();
        var main = GlobalValues.DataTeam ?? throw new InvalidOperationException("The test career did not start.");
        var academy = main.GetAcademyTeam() ?? throw new InvalidOperationException("World Updated does not have the expected academy.");
        var expected = new[] { "ay0k", "Nikodeon", "eSx", "mixer", "deeN" };
        var media = Environment.GetEnvironmentVariable("DUALROSTER_WORLD_MEDIA_ROOT") ??
            throw new InvalidOperationException("The paired World Updated image source is missing.");
        CustomAssetOverride.SetRootForTesting(media);
        ImageLoader.RecordedSprites?.Clear();
        foreach (var id in expected.Append("opdust"))
            FeatureChecks.Check(CustomAssetOverride.TryLoadOverride(ImageLoaderType.PLAYER, id, id, null, out var portrait) && portrait != null,
                $"the paired World Updated images match the native MOUZ NXT player {id}");
        var navigation = MainWindows.Instance ?? throw new InvalidOperationException("The career navigator is missing.");
        navigation.SwitchWindows("squad");
        var squad = navigation._squad?.TryCast<SquadWindow>() ?? throw new InvalidOperationException("The native squad page did not open.");
        squad.GoToAcademy();
        FeatureChecks.Check(squad.PageTeamId == academy.Id, "the native academy squad page shows the verified club");
        UiPreviewChecks.Begin();
        Plugin.Logger.LogInfo("NATIVE WORLD ACADEMY CHECKS PASSED");
    }
}
#endif
