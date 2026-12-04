using HarmonyLib;
#if DUALROSTER_TESTING
using System.Security.Cryptography;
#endif

namespace DualRoster;

[HarmonyPatch(typeof(ImportDataPlayer), nameof(ImportDataPlayer.ImportCSVData))]
internal static class WorkshopRosterImport
{
    private static readonly Lazy<WorkshopRosterDelta> Delta = new(WorkshopRosterDelta.Load);

    private static void Prefix()
    {
        try
        {
            var path = EmdbCsvOverride.CurrentPath;
#if DUALROSTER_TESTING
            if (Plugin.TestMode && Environment.GetEnvironmentVariable("DUALROSTER_ADVANCED_CAREER_CHECKS") == "workshop-academies")
                Plugin.Logger.LogInfo($"World Updated import source: {path}; native overrides: {EmdbCsvOverride.Count}.");
#endif
            if (!IsWorldUpdated(path) || !EmdbCsvOverride.TryGet("Teams.csv", out var teams) ||
                !EmdbCsvOverride.TryGet("Players.csv", out var players)) return;
            var patched = Delta.Value.Apply(teams, players, out var applied);
            if (applied.Count == 0) return;

            EmdbCsvOverride.Set("Players.csv", patched);
            Plugin.Logger.LogInfo("World Updated academy starters applied: " + string.Join(", ", applied));
        }
        catch (Exception exception)
        {
            Plugin.Logger.LogWarning("World Updated academy update skipped: " + exception.Message);
        }
    }

    private static bool IsWorldUpdated(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        var normalized = path.Replace('\\', '/');
        if (normalized.EndsWith("/steamapps/workshop/content/2749950/3789978860/Database/World_Updated.emdb",
                StringComparison.OrdinalIgnoreCase)) return true;
#if DUALROSTER_TESTING
        if (Plugin.TestMode && string.Equals(path, EmdbDefaultLoader.PathForTests, StringComparison.OrdinalIgnoreCase))
        {
            using var fixture = File.OpenRead(path);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(fixture)) == "662A39A1B83462C65DFF96929FDE21E8F7FA7DD17BA39134DD15F53D7A7F20F9";
        }
#endif
        return false;
    }
}
