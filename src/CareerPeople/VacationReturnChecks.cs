#if DUALROSTER_TESTING
using System.Text.Json;
using NativeIds = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.CareerPeople;

internal static class VacationReturnChecks
{
    private static string Marker => Path.Combine(MessagePackStorage.PATH, "vacation-return-test.json");

    internal static void Run()
    {
        RequireTestCopy();
        var team = GlobalValues.DataTeam;
        var starters = StartingFive(team);
        FeatureChecks.Check(starters.Length == 5, "the native career has a starting five");
        var player = DataPlayers.Get(starters[2]);
        RestoreHealth(player);

        VerifyVacancy(team, player, starters);
        EnsureBench(team, starters, 2);
        VerifyReplacement(team, player, starters);
        VerifyManagerEdit(team, player, starters);
        VerifyNewInjury(team, player, starters);
        VerifyLeavingTheClub(team, player, starters);

        player.PhysicalStatus.SetVacation(3);
        var temporary = StartingFive(team);
        FeatureChecks.Check(temporary.Length == starters.Length && temporary[2] != player.Id,
            "the pending absence has a temporary reserve before saving");
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        File.WriteAllText(Marker, JsonSerializer.Serialize(new[] { team.Id, player.Id,
            string.Join("|", starters), string.Join("|", temporary) }));
        Plugin.Logger.LogInfo("VACATION RETURN CHECKS PASSED");
    }

    internal static void VerifyReloaded()
    {
        RequireTestCopy();
        var expected = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Marker))
            ?? throw new InvalidOperationException("Missing vacation fixture.");
        var team = GlobalValues.DataTeam;
        var player = DataPlayers.Get(expected[1]);
        FeatureChecks.Check(team.Id == expected[0] && player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Vacation &&
            StartingFive(team).SequenceEqual(expected[3].Split('|')), "the native reload preserved leave and its exact temporary lineup");
        FinishVacation(player);
        FeatureChecks.Check(StartingFive(team).SequenceEqual(expected[2].Split('|')),
            "the native vacation end after reload restored the original starter and order");
        Plugin.Logger.LogInfo("VACATION RETURN RELOAD CHECKS PASSED");
    }

    private static void VerifyVacancy(DataTeam team, DataPlayer player, string[] starters)
    {
        var full = team.FullSquad;
        team.FullSquad = NativeList(starters);
        try
        {
            player.PhysicalStatus.SetVacation(3);
            FeatureChecks.Check(StartingFive(team).SequenceEqual(starters.Where(id => id != player.Id)),
                "a starter's place is vacant when no reserve is available");
            FinishVacation(player);
            FeatureChecks.Check(StartingFive(team).SequenceEqual(starters), "the starter returns to the exact vacant position");
        }
        finally { team.FullSquad = full; }
    }

    private static void VerifyReplacement(DataTeam team, DataPlayer player, string[] starters)
    {
        player.PhysicalStatus.SetVacation(3);
        var covered = StartingFive(team);
        FeatureChecks.Check(covered.Length == 5 && covered[2] != player.Id &&
            covered.Where((_, index) => index != 2).SequenceEqual(starters.Where((_, index) => index != 2)),
            "one native healthy reserve occupies only the absent starter's place");
        FinishVacation(player);
        FeatureChecks.Check(StartingFive(team).SequenceEqual(starters) && !team.MainSquad.Contains(covered[2]),
            "the temporary reserve returns to the bench when the starter is healthy");
    }

    private static void VerifyManagerEdit(DataTeam team, DataPlayer player, string[] starters)
    {
        player.PhysicalStatus.SetVacation(3);
        var temporary = team.MainSquad[2];
        team.RemovePlayerFromMainSquad(temporary);
        var manual = team.FullSquad.ToArray().First(id => id != temporary && id != player.Id && !team.MainSquad.Contains(id));
        team.AddPlayerToMainSquad(manual);
        var selected = StartingFive(team);
        FinishVacation(player);
        FeatureChecks.Check(StartingFive(team).SequenceEqual(selected) && !team.MainSquad.Contains(player.Id),
            "the returning player does not displace a manually selected replacement");
        team.MainSquad = NativeList(starters);
    }

    private static void VerifyNewInjury(DataTeam team, DataPlayer player, string[] starters)
    {
        player.PhysicalStatus.SetVacation(3);
        var temporary = StartingFive(team);
        player.PhysicalStatus.SetStatus(PhysicalStatusType.Injured, PhysicalStatusChangeReason.Injury, 5);
        FeatureChecks.Check(StartingFive(team).SequenceEqual(temporary) && !team.MainSquad.Contains(player.Id),
            "a new injury blocks vacation return");
        RestoreHealth(player);
        FeatureChecks.Check(StartingFive(team).SequenceEqual(temporary),
            "later injury recovery cannot reclaim the cancelled vacation slot");
        team.MainSquad = NativeList(starters);
    }

    private static void VerifyLeavingTheClub(DataTeam team, DataPlayer player, string[] starters)
    {
        player.PhysicalStatus.SetVacation(3);
        var temporary = StartingFive(team);
        team.RemoveUser(player);
        FeatureChecks.Check(!team.FullSquad.Contains(player.Id), "the native transfer path removes the absent player from the club");
        team.AddUser(player);
        team.MainSquad = NativeList(temporary);
        FinishVacation(player);
        FeatureChecks.Check(StartingFive(team).SequenceEqual(temporary),
            "rejoining after a transfer does not reactivate the old vacation slot");
        team.MainSquad = NativeList(starters);
    }

    private static void FinishVacation(DataPlayer player)
    {
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(4);
        UserEventEngine.EndExpiredPhysicalStatus(player, new Il2CppSystem.Collections.Generic.HashSet<string>());
        FeatureChecks.Check(player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Active, "the native expiry makes the player active");
    }

    private static void RestoreHealth(DataPlayer player)
    {
        if (player.PhysicalStatus.CurrentStatus != PhysicalStatusType.Active)
            player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
    }

    private static void EnsureBench(DataTeam team, string[] starters, int count)
    {
        var known = team.FullSquad.ToArray().Where(id => !starters.Contains(id, StringComparer.Ordinal)).ToArray();
        foreach (var id in known) RestoreHealth(DataPlayers.Get(id));
        var remaining = count - known.Length;
        var world = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>();
        for (var index = 0; index < world.Count && remaining > 0; index++)
        {
            var candidate = DataPlayers.List[index];
            if (candidate is not { Retired: false } || !string.IsNullOrEmpty(candidate.TeamId) ||
                candidate.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active) continue;
            team.AddUser(candidate);
            remaining--;
        }
        FeatureChecks.Check(remaining <= 0, "the copied career supplies healthy reserves for both test cases");
        team.MainSquad = NativeList(starters);
    }

    private static NativeIds NativeList(IEnumerable<string> players)
    {
        var ids = new NativeIds();
        foreach (var player in players) ids.Add(player);
        return ids;
    }

    private static string[] StartingFive(DataTeam team) => RosterRules.TournamentRosterRuleService.MainSquadIds(team);

    private static void RequireTestCopy() => FeatureChecks.Check(Plugin.TestMode &&
        File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
        "vacation return uses only a marked test copy");
}
#endif
