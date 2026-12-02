using DualRoster.Identity;
using HarmonyLib;
using TMPro;

namespace DualRoster;

internal static class IdentityDisplay
{
    internal static void PlayerNick(DataPlayer? player, TMP_Text? label)
    {
        if (player == null || label == null) return;
        var current = label.text;
        var replacement = IdentityAliasRuntime.PlayerNick(player, current);
        if (!string.Equals(current, replacement, StringComparison.Ordinal)) label.text = replacement;
    }

    internal static void PlayerStats(DataPlayer? player, TMP_Text? nick, TMP_Text? fullName)
    {
        PlayerNick(player, nick);
        if (player == null || fullName == null) return;
        var current = fullName.text;
        var replacement = IdentityAliasRuntime.PlayerFullName(player, current);
        if (!string.Equals(current, replacement, StringComparison.Ordinal)) fullName.text = replacement;
    }

    internal static void TeamName(DataTeam? team, TMP_Text? label)
    {
        if (team == null || label == null) return;
        var current = label.text;
        var replacement = IdentityAliasRuntime.TeamDisplayName(team, current);
        if (!string.Equals(current, replacement, StringComparison.Ordinal)) label.text = replacement;
    }
}

[HarmonyPatch(typeof(ChooseOrganizationVC), nameof(ChooseOrganizationVC.Initialize))]
internal static class OrganizationChoiceIdentityPatch
{
    private static void Postfix(ChooseOrganizationVC __instance, DataTeam __0) =>
        IdentityDisplay.TeamName(__0, __instance._organizationName);
}

[HarmonyPatch(typeof(ChooseOrganizationVC), nameof(ChooseOrganizationVC.SyncOrganization))]
internal static class OrganizationChoiceSyncIdentityPatch
{
    private static void Postfix(ChooseOrganizationVC __instance, DataTeam __0) =>
        IdentityDisplay.TeamName(__0, __instance._organizationName);
}

[HarmonyPatch(typeof(PlayerOverview), nameof(PlayerOverview.Init))]
internal static class PlayerOverviewIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(PlayerOverview __instance) =>
        IdentityDisplay.PlayerNick(__instance._player, __instance._nameTxt);
}

[HarmonyPatch(typeof(PlayerOverview), nameof(PlayerOverview.Renew))]
internal static class PlayerOverviewRenewIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(PlayerOverview __instance) =>
        IdentityDisplay.PlayerNick(__instance._player, __instance._nameTxt);
}

[HarmonyPatch(typeof(SquadPlayerRow), nameof(SquadPlayerRow.Init))]
internal static class SquadPlayerRowIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(SquadPlayerRow __instance) =>
        IdentityDisplay.PlayerNick(__instance._player, __instance._nick);
}

[HarmonyPatch(typeof(PlayerSquadCard), nameof(PlayerSquadCard.Init))]
internal static class PlayerSquadCardIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(PlayerSquadCard __instance) =>
        IdentityDisplay.PlayerNick(__instance._player, __instance._nick);
}

[HarmonyPatch(typeof(TrainingPlayerRow), nameof(TrainingPlayerRow.Init))]
internal static class TrainingPlayerRowIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(TrainingPlayerRow __instance) =>
        IdentityDisplay.PlayerNick(__instance._player, __instance._nick);
}

[HarmonyPatch(typeof(TournamentPlayerStatsRow), nameof(TournamentPlayerStatsRow.Initialize))]
internal static class TournamentPlayerStatsIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(TournamentPlayerStatsRow __instance) =>
        IdentityDisplay.PlayerStats(__instance.Player, __instance._name, __instance._fullName);
}

[HarmonyPatch(typeof(OrganizationWindow), nameof(OrganizationWindow.Renew))]
internal static class OrganizationWindowRenewIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(OrganizationWindow __instance) =>
        IdentityDisplay.TeamName(__instance._team, __instance._nameText);
}

[HarmonyPatch(typeof(HomeTeamRow), nameof(HomeTeamRow.Init))]
internal static class HomeTeamRowIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(HomeTeamRow __instance)
    {
        if (string.IsNullOrEmpty(__instance._id)) return;
        IdentityDisplay.TeamName(DataTeams.Get(__instance._id), __instance._nameTxt);
    }
}

[HarmonyPatch(typeof(StatisticTeamRow), nameof(StatisticTeamRow.Initialize))]
internal static class StatisticTeamRowIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(StatisticTeamRow __instance) =>
        IdentityDisplay.TeamName(__instance.Team, __instance._name);
}

[HarmonyPatch(typeof(TournamentTeamStatsRow), nameof(TournamentTeamStatsRow.Initialize))]
internal static class TournamentTeamStatsIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(TournamentTeamStatsRow __instance) =>
        IdentityDisplay.TeamName(__instance.Team, __instance._name);
}
