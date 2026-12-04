namespace DualRoster.IdentityAcademies;

internal static class VerifiedAcademyStartingFive
{
    private static readonly Lineup[] Verified =
    {
        new("MOUZ", "MOUZ NXT", "opdust", new[] { "opdust", "ay0k", "Nikodeon", "eSx", "mixer" },
            new[] { "ay0k", "Nikodeon", "eSx", "mixer", "deeN" }),
        new("Vitality", "Vitality Academy", "Dafra1D", new[] { "lucaZ", "Reqqen", "Dafra1D", "Katkame", "patrenzo" },
            new[] { "lucaZ", "Reqqen", "Katkame", "patrenzo", "Yoghi" }),
    };

    internal static void Refresh()
    {
        foreach (var lineup in Verified)
            if (TryApply(lineup)) Plugin.Logger.LogInfo($"Updated the starting five of {lineup.Academy} during World Updated import.");
    }

    private static bool TryApply(Lineup lineup)
    {
        var academy = DataTeams.Get(lineup.Parent)?.GetAcademyTeam();
        if (academy == null || academy.Id != lineup.Academy || academy.OriginTeamId != lineup.Parent || !academy.IsAcademy ||
            academy.FullSquad == null || academy.FullSquad.Count != 6 ||
            !lineup.Starters.Append(lineup.Reserve).All(id => academy.FullSquad.Contains(id)) ||
            !RosterRules.TournamentRosterRuleService.MainSquadIds(academy).SequenceEqual(lineup.PreviousStarters))
            return false;

        // The source database already assigns both the incoming starter and reserve to this academy.
        var nativeStarters = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var id in lineup.Starters) nativeStarters.Add(id);
        academy.MainSquad = nativeStarters;
        academy.SyncBenchedDates();
        return true;
    }

    private sealed record Lineup(string Parent, string Academy, string Reserve, string[] PreviousStarters, string[] Starters);
}
