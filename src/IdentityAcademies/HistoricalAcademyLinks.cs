using HarmonyLib;

namespace DualRoster.IdentityAcademies;

internal sealed record HistoricalAcademyLink(string ParentId, string ParentName, string ExportedLabel, string ChildId, string ChildName);

internal static class HistoricalAcademyLinks
{
    // Exact joins from the August 3, 2026 stock export to build 26012398 by identity.
    internal static IReadOnlyList<HistoricalAcademyLink> Candidates { get; } = Array.AsReadOnly(new HistoricalAcademyLink[]
    {
        new("Falcnoi", "Falcnoi Esports", "Falcnoi Force", "Falonsfrce", "Falonsfrce"),
        new("J2R", "J2R Esports", "J2R Ares", "G3 rees", "G3 rees Esports"),
        new("UNioTYy", "UNioTYy esports", "Daryr Digears", "Tak tigera", "Tak tigera"),
        new("VPYY", "Vritus.prx", "VPYY.Prodigy", "Vb.Pdoigy", "Vb.Pdoigy"),
        new("REDC anidi", "REDC anidi", "REDC anidi Academy", "Red canidza cademy", "Red canidza cademy"),
        new("Nuclear TiigREx", "Nuclear TiigREx", "Young diegRES", "Yuanag TigeRES", "Yuanag TigeRES"),
    });

    internal static int Restore()
    {
        var restored = 0;
        foreach (var candidate in Candidates)
        {
            var parent = DataTeams.Get(candidate.ParentId);
            var academy = DataTeams.Get(candidate.ChildId);
            if (!CanRestore(candidate, parent, academy)) continue;

            // The native database importer represents an academy with the same three fields.
            academy!.OriginTeamId = parent!.Id;
            academy.IsAcademy = true;
            parent.AcademyTeamName = academy.Id;
            restored++;
        }
        return restored;
    }

    private static bool CanRestore(HistoricalAcademyLink candidate, DataTeam? parent, DataTeam? academy) =>
        parent != null && academy != null && !parent.IsAcademy && !academy.IsAcademy &&
        string.IsNullOrEmpty(academy.OriginTeamId) && string.IsNullOrEmpty(academy.AcademyTeamName) &&
        parent.Id == candidate.ParentId && parent.Name == candidate.ParentName && parent.AcademyTeamName == candidate.ExportedLabel &&
        academy.Id == candidate.ChildId && academy.Name == candidate.ChildName && parent.GetAcademyTeam() == null;
}

[HarmonyPatch(typeof(ImportQueue), nameof(ImportQueue.FillTeams))]
internal static class HistoricalAcademyImportPatch
{
    private static void Postfix()
    {
        IdentityMessaging.IdentityMessageCatalog.Invalidate();
        var restored = HistoricalAcademyLinks.Restore();
        if (restored != 0) Plugin.Logger.LogInfo($"Restored {restored} verified historical academy links during world import.");
        VerifiedAcademyStartingFive.Refresh();
    }
}
