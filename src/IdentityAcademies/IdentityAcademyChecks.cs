#if DUALROSTER_TESTING
namespace DualRoster.IdentityAcademies;

internal static class IdentityAcademyChecks
{
    internal static void Run()
    {
        if (!Plugin.TestMode || !File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")))
            throw new InvalidOperationException("Use a marked isolated stock career.");

        var verifiedNativeKeys = 0;
        foreach (var link in HistoricalAcademyLinks.Candidates)
        {
            var parent = DataTeams.Get(link.ParentId);
            var child = DataTeams.Get(link.ChildId);
            var resolved = parent?.GetAcademyTeam();
            var matches = Matches(parent, link.ParentId, link.ParentName) && Matches(child, link.ChildId, link.ChildName);
            if (matches) verifiedNativeKeys++;
            Plugin.Logger.LogInfo($"IDENTITY ACADEMY CANDIDATE parent=[{Describe(parent)}]; exportedLabel={link.ExportedLabel}; child=[{Describe(child)}]; resolved=[{Describe(resolved)}]; exactKeys={matches}");
        }

        var known = DataTeams.Get("Siprit");
        var knownChild = known?.GetAcademyTeam();
        Plugin.Logger.LogInfo($"IDENTITY ACADEMY CONTROL parent=[{Describe(known)}]; resolved=[{Describe(knownChild)}]");
        var missing = DataTeams.Get("STAZ");
        var absentChild = DataTeams.Get("STAZ Talent");
        Plugin.Logger.LogInfo($"IDENTITY ACADEMY CONTROL parent=[{Describe(missing)}]; exportedChild=[{Describe(absentChild)}]; resolved=[{Describe(missing?.GetAcademyTeam())}]");

        FeatureChecks.Check(verifiedNativeKeys == HistoricalAcademyLinks.Candidates.Count,
            "the six exact archive matches resolve to the expected stock team IDs and names");
        FeatureChecks.Check(Matches(known, "Siprit", "Team Siprit") &&
            Matches(knownChild, "Siprit Academy", "Team Siprit Academy") &&
            knownChild!.IsAcademy && string.Equals(knownChild.OriginTeamId, known!.Id, StringComparison.Ordinal),
            "the existing Team Spirit academy links back to its stock parent");
        FeatureChecks.Check(Matches(missing, "STAZ", "STAZ Esport") && absentChild == null,
            "the unrelated STAZ label still has no corresponding stock child ID");

        var missingBeforeRestore = HistoricalAcademyLinks.Candidates.Count(link => DataTeams.Get(link.ParentId)?.GetAcademyTeam() == null);
        FeatureChecks.Check(HistoricalAcademyLinks.Restore() == missingBeforeRestore,
            "the import repair restores exactly the detached native relationships");
        foreach (var link in HistoricalAcademyLinks.Candidates)
        {
            var parent = DataTeams.Get(link.ParentId);
            var academy = parent?.GetAcademyTeam();
            FeatureChecks.Check(academy != null && academy.Id == link.ChildId && academy.IsAcademy && academy.OriginTeamId == link.ParentId,
                $"native academy navigation resolves {link.ParentId} to {link.ChildId}");
        }
        FeatureChecks.Check(HistoricalAcademyLinks.Restore() == 0 && known?.GetAcademyTeam()?.Id == knownChild?.Id && missing?.GetAcademyTeam() == null,
            "repeating the import repair preserves original and unresolved slots");
        Plugin.Logger.LogInfo("IDENTITY ACADEMY GRAPH CHECKS PASSED");
    }

    private static bool Matches(DataTeam? team, string id, string name) => team != null &&
        string.Equals(team.Id, id, StringComparison.Ordinal) && string.Equals(team.Name, name, StringComparison.Ordinal);

    private static string Describe(DataTeam? team) => team == null ? "missing" :
        $"id={team.Id},name={team.Name},nick={team.Nick},academyLabel={team.AcademyTeamName},isAcademy={team.IsAcademy},originTeamId={team.OriginTeamId}";
}
#endif
