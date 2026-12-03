#if DUALROSTER_TESTING
namespace DualRoster;

internal static class WorldAcademyChecks
{
    internal static void Run()
    {
        var main = GlobalValues.DataTeam ?? throw new InvalidOperationException("The test career did not start.");
        var academy = main.GetAcademyTeam() ?? throw new InvalidOperationException("World Updated does not have the expected academy.");
        FeatureChecks.Check(main.Id == "MOUZ" && academy.Id == "MOUZ NXT", "the native new career loaded the separate World Updated database and MOUZ affiliation");
        var order = RosterRules.TournamentRosterRuleService.MainSquadIds(academy);
        var expected = new[] { "ay0k", "Nikodeon", "eSx", "mixer", "deeN" };
        Plugin.Logger.LogInfo($"WORLD ACADEMY IMPORT: native starting five={string.Join(",", order)}");
        FeatureChecks.Check(order.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(expected), "native starting five matches the verified MOUZ NXT entry");
        FeatureChecks.Check(academy.FullSquad.Contains("opdust") && !order.Contains("opdust", StringComparer.OrdinalIgnoreCase),
            "the imported academy still has its named bench player");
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
