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

    internal static void PlayerCaption(DataPlayer? player, TMP_Text? label)
    {
        if (player == null || label == null) return;
        var current = label.text;
        var nick = IdentityAliasRuntime.PlayerNick(player);
        var replacement = IdentityCaptionAlias.ReplaceNick(current, player.Nick, nick);
        if (replacement == current)
            replacement = IdentityCaptionAlias.ReplaceFullCaption(current, player.Name, player.Nick, player.Surname,
                IdentityAliasRuntime.PlayerFullName(player), nick);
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

    internal static void PlayerOverview(PlayerOverview profile)
    {
        var player = profile._player;
        PlayerNick(player, profile._nameTxt);
        PlayerTeam(player, profile._team);
        var biography = profile._biography;
        if (player == null || biography == null || string.IsNullOrEmpty(biography.text)) return;

        var nativeIdentity = $"{player.Name} {player.Nick} {player.Surname}";
        var text = biography.text;
        if (!text.StartsWith(nativeIdentity + " (", StringComparison.Ordinal)) return;
        var nick = IdentityAliasRuntime.PlayerNick(player);
        var fullName = IdentityAliasRuntime.PlayerFullName(player);
        if (nick != player.Nick || fullName != $"{player.Name} {player.Surname}")
            biography.text = $"{fullName} ({nick})" + text[nativeIdentity.Length..];
    }

    internal static void PlayerTeam(DataPlayer? player, TMP_Text? label)
    {
        if (label == null) return;
        var current = label.text;
        var replacement = PlayerTeamNameText(player, current);
        if (!string.Equals(current, replacement, StringComparison.Ordinal)) label.text = replacement;
    }

    internal static string PlayerTeamNameText(DataPlayer? player, string? fallback = null) =>
        player == null || string.IsNullOrEmpty(player.TeamId)
            ? fallback ?? string.Empty
            : TeamNameText(DataTeams.Get(player.TeamId), fallback);

    internal static void TeamName(DataTeam? team, TMP_Text? label)
    {
        if (team == null || label == null) return;
        var current = label.text;
        var replacement = TeamNameText(team, current);
        if (!string.Equals(current, replacement, StringComparison.Ordinal)) label.text = replacement;
    }

    internal static string TeamNameText(DataTeam? team, string? fallback = null) =>
        IdentityAliasRuntime.TeamDisplayName(team, fallback);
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

[HarmonyPatch(typeof(DataOrgView), nameof(DataOrgView.Setup))]
internal static class OrganizationListItemIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(DataOrgView __instance, DataTeam __0) =>
        IdentityDisplay.TeamName(__0, __instance._name);
}

[HarmonyPatch(typeof(TopMenuLogoAndName), nameof(TopMenuLogoAndName.Init))]
internal static class GlobalTeamLabelIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(TopMenuLogoAndName __instance)
    {
        IdentityDisplay.TeamName(GlobalValues.DataTeam, __instance._team);
        DualRoster.ClubManagement.CareerClubMenu.Bind(__instance);
    }
}

[HarmonyPatch(typeof(SquadWindow), nameof(SquadWindow.Renew))]
internal static class SquadWindowTeamNameIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(SquadWindow __instance)
    {
        IdentityDisplay.TeamName(__instance._team, __instance._teamName);
        IdentityDisplay.TeamName(__instance._team?.GetAcademyTeam(), __instance._academyName);
    }
}

[HarmonyPatch(typeof(PlayerOverview), nameof(PlayerOverview.Init))]
internal static class PlayerOverviewIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(PlayerOverview __instance) => IdentityDisplay.PlayerOverview(__instance);
}

[HarmonyPatch(typeof(PlayerOverview), nameof(PlayerOverview.Renew))]
internal static class PlayerOverviewRenewIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(PlayerOverview __instance) => IdentityDisplay.PlayerOverview(__instance);
}

[HarmonyPatch(typeof(ComparisonListView), nameof(ComparisonListView.Setup))]
internal static class PlayerAttributeComparisonIdentityPatch
{
    private static void Postfix(ComparisonListView __instance)
    {
        var rows = __instance._lines;
        if (rows == null || rows.Count == 0) return;
        var aliases = IdentityMessaging.IdentityMessageCatalog.Current;
        foreach (var row in rows)
        {
            var label = row?._name;
            if (label == null || string.IsNullOrEmpty(label.text)) continue;
            var name = aliases.Rewrite(label.text);
            if (label.text != name) label.text = name;
        }
    }
}

[HarmonyPatch(typeof(OrganizationWindow), nameof(OrganizationWindow.OpenKitEditor))]
internal static class KitEditorTeamNameIdentityPatch
{
    private static void Postfix(OrganizationWindow __instance)
    {
        var team = __instance._team;
        var navigation = MainWindows.Instance;
        if (team == null || navigation == null || navigation.CurrentWindowName != "kit") return;
        var correctName = IdentityDisplay.TeamNameText(team, team.Name);
        foreach (var label in new[] { navigation._nameWindow, navigation._twoNameWindow })
        {
            if (label == null) continue;
            var oldText = label.text;
            var text = IdentityCaptionAlias.ReplaceNick(oldText, team.Name, correctName);
            if (text != oldText) label.text = text;
        }
    }
}

[HarmonyPatch(typeof(MainWindows), nameof(MainWindows.ClickPlayer), new[] { typeof(string) })]
internal static class PlayerProfileCaptionIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(MainWindows __instance, string __0)
    {
        var player = DataPlayers.Get(__0);
        IdentityDisplay.PlayerCaption(player, __instance._nameWindow);
        IdentityDisplay.PlayerCaption(player, __instance._twoNameWindow);
    }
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

[HarmonyPatch(typeof(HomeRankObj), nameof(HomeRankObj.Setup), new[]
{
    typeof(string), typeof(int), typeof(int), typeof(string), typeof(int), typeof(bool), typeof(UnityEngine.Color)
})]
internal static class HomeRankTeamIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(HomeRankObj __instance, string __0) =>
        IdentityDisplay.TeamName(DataTeams.Get(__0), __instance.nameTxt);
}
