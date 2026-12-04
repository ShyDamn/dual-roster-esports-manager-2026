#if DUALROSTER_TESTING
namespace DualRoster;

internal static class WorldWorkshopAcademyChecks
{
    private sealed record AcademyExpectation(string ParentId, string AcademyId, string[] Starters);

    private static readonly AcademyExpectation[] Expected =
    {
        new("Nuclear TigeRES", "Young TigeRES", new[] { "sol", "Gashhhi4", "z3ndy", "motya", "c0ldzy" }),
        new("Spirit", "Spirit Academy", new[] { "VILBy", "s1nside", "Kiryasoo", "Netrix", "Tresh" }),
        new("BESTIA", "BESTIA Academy", new[] { "Jotag3", "F4QQ", "Lekzi", "agt", "busan-" }),
    };

    internal static void Run()
    {
        VerifyStartingFive();
        if (Environment.GetEnvironmentVariable("DUALROSTER_CHECK_SUBSCRIBED_IMAGES") == "1") VerifySubscribedImages();
        if (Environment.GetEnvironmentVariable("DUALROSTER_CHECK_SUBSCRIBED_JERSEY") == "1") VerifySubscribedJersey();
    }

    private static void VerifySubscribedJersey()
    {
        const ulong item = 3823368312UL;
        var set = WorkshopKitsInstaller._sets.ToArray().SingleOrDefault(candidate => candidate.FileId == item);
        FeatureChecks.Check(set != null && !set.IsBroken && set.Kits.Count == 1,
            "the native jersey installer registers the subscribed Fnatic pack");
        var team = DataTeams.Get("Fnatic");
        FeatureChecks.Check(team != null && set!.Kits[0].teamId == team.Id, "the subscribed jersey targets the native Fnatic team");
        var kit = WorkshopKitsInstaller.ToKit(set!.Kits[0]);
        var keys = new[] { kit.CustomImage, kit.BackImage, kit.SleeveAImage, kit.SleeveBImage };
        var prefix = WorkshopKitsCatalog.ImagePrefix(item);
        FeatureChecks.Check(keys.All(key => key.StartsWith(prefix, StringComparison.Ordinal) &&
                                            TextureStorage.GetOrLoadPersistentTexture(key) != null),
            "native Steam jersey textures resolve on the front, back, and both sleeves");
    }

    private static void VerifySubscribedImages()
    {
        var images = WorkshopRegistry.Images.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<WorkshopItemInfo>>();
        var imageRoots = WorkshopRegistry.GetImageRoots().Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<string>>();
        FeatureChecks.Check(images.Count > 0 && imageRoots.Count > 0, "native subscribed images are registered");
        var worldRegistered = false;
        var registered = WorkshopRegistry.Images.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<WorkshopItemInfo>>();
        for (var i = 0; i < images.Count; i++)
        {
            var item = registered[i];
            if (item.FileId == 3789995397UL && item.Subscribed && item.Installed) worldRegistered = true;
        }
        FeatureChecks.Check(worldRegistered, "the original World Updated images Workshop item is installed and subscribed");
        foreach (var id in new[] { "ay0k", "Nikodeon", "deeN" })
            FeatureChecks.Check(CustomAssetOverride.TryLoadOverride(ImageLoaderType.PLAYER, id, id, null, out var image) && image != null,
                "native subscribed portrait resolves for " + id);
    }

    internal static void VerifyStartingFive()
    {
        FeatureChecks.Check(GlobalValues.DataTeam?.Id == "Nuclear TigeRES", "the native test career uses Nuclear TigeRES");
        foreach (var reference in Expected)
        {
            VerifySquad(reference);
        }

        var captain = DataPlayers.Get("sol");
        FeatureChecks.Check(captain?.Nick == "solb" && captain.Name == "Kirill" &&
            captain.Surname == "Simagin", "Kirill Simagin's updated nick retains the same native player ID");
        var awper = DataPlayers.Get("c0ldzy");
        FeatureChecks.Check(awper?.Nick == "c0ldzy" && awper.Name == "Matvey" && awper.Surname == "Zarubin" &&
            awper.TeamId == "Young TigeRES" && awper.MainRole == PlayerMainRole.AWPer,
            "Matvey Zarubin survived import on the intended academy as a native AWPer");
        FeatureChecks.Check(awper!.BirthDate is { Year: 2009, Month: 1, Day: 18 },
            "c0ldzy's birthdate survived native import");
        Plugin.Logger.LogInfo($"NATIVE ACADEMY DELTA PASSED: captain={captain!.Id}/{captain.Nick}; " +
            $"awper={awper.Id}; birth={awper.BirthDate.Year}-{awper.BirthDate.Month}-{awper.BirthDate.Day}; " +
            $"age={awper.Age}; role={awper.MainRole}");
    }

    private static void VerifySquad(AcademyExpectation expectation)
    {
        var academy = DataTeams.Get(expectation.ParentId)?.GetAcademyTeam();
        FeatureChecks.Check(academy?.Id == expectation.AcademyId && academy.OriginTeamId == expectation.ParentId &&
            academy.IsAcademy, $"{expectation.ParentId} links its native academy");
        var starters = RosterRules.TournamentRosterRuleService.MainSquadIds(academy!);
        Plugin.Logger.LogInfo($"ACADEMY DELTA OBSERVED {expectation.AcademyId}: starters={string.Join(",", starters)}; " +
            $"full={academy!.FullSquad.Count}");
        FeatureChecks.Check(starters.SequenceEqual(expectation.Starters) &&
            academy.FullSquad.Count == expectation.Starters.Length &&
            expectation.Starters.All(academy.FullSquad.Contains), $"{expectation.AcademyId} has the full verified starting five");
        var date = GlobalValues.CurrentDate;
        foreach (var id in expectation.Starters)
        {
            var player = DataPlayers.Get(id);
            FeatureChecks.Check(player?.TeamId == expectation.AcademyId && player.Contract != null &&
                player.Contract.IsContract && player.Contract.StartDate.Ticks <= date.Ticks &&
                player.Contract.EndDate.Ticks > date.Ticks, $"{id} has an active native academy contract");
        }
    }
}
#endif
