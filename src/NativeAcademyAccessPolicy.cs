namespace DualRoster;

/// <summary>Restricts academy actions to a native page for the player's own main team.</summary>
internal static class NativeAcademyAccessPolicy
{
    internal static bool CanManageAcademy(string? viewedTeamId, string? playerMainTeamId, string? ownedAcademyTeamId) =>
        !string.IsNullOrWhiteSpace(viewedTeamId) &&
        !string.IsNullOrWhiteSpace(playerMainTeamId) &&
        !string.IsNullOrWhiteSpace(ownedAcademyTeamId) &&
        (StringComparer.Ordinal.Equals(viewedTeamId, playerMainTeamId) ||
         StringComparer.Ordinal.Equals(viewedTeamId, ownedAcademyTeamId));

    internal static bool CanOpenYouthReport(bool isPlayerScoutingTab, string? playerMainTeamId) =>
        isPlayerScoutingTab && !string.IsNullOrWhiteSpace(playerMainTeamId);
}
