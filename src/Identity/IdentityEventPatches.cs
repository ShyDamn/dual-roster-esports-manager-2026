using HarmonyLib;
using TMPro;

namespace DualRoster.Identity;

internal static class IdentityEventTeams
{
    internal static void Label(string? id, TMP_Text? label)
    {
        if (!string.IsNullOrEmpty(id)) IdentityDisplay.TeamName(DataTeams.Get(id), label);
    }

    internal static void Match(DataMatch? match, TMP_Text? first, TMP_Text? second)
    {
        if (match == null) return;
        Label(match.Team1Id, first);
        Label(match.Team2Id, second);
    }

    internal static void Transfer(ContractOffer? offer, TMP_Text? from, TMP_Text? to)
    {
        if (offer == null) return;
        Label(offer.TeamOutput, from);
        Label(offer.TeamInput, to);
    }
}

[HarmonyPatch(typeof(ScheduleRowMini), nameof(ScheduleRowMini.Init))]
internal static class ScheduleMatchIdentityPatch
{
    private static void Postfix(ScheduleRowMini __instance, DataMatch __0) =>
        IdentityEventTeams.Match(__0, __instance._team1Name, __instance._team2Name);
}

[HarmonyPatch(typeof(WinLossPopup), nameof(WinLossPopup.Init))]
internal static class MatchResultIdentityPatch
{
    private static void Postfix(WinLossPopup __instance, DataMatch __0) =>
        IdentityEventTeams.Match(__0, __instance._team1, __instance._team2);
}

[HarmonyPatch(typeof(VersusAnimate), nameof(VersusAnimate.Init))]
internal static class MatchPreviewIdentityPatch
{
    private static void Postfix(VersusAnimate __instance, DataTeam __0, DataTeam __1)
    {
        IdentityDisplay.TeamName(__0, __instance._team1);
        IdentityDisplay.TeamName(__1, __instance._team2);
    }
}

[HarmonyPatch(typeof(TopMenuSimulation), nameof(TopMenuSimulation.Init))]
internal static class MatchScoreboardIdentityPatch
{
    private static void Postfix(TopMenuSimulation __instance, DataTeam __0, DataTeam __1)
    {
        IdentityDisplay.TeamName(__0, __instance._team1NameTextYellow);
        IdentityDisplay.TeamName(__0, __instance._team1NameTextBlue);
        IdentityDisplay.TeamName(__1, __instance._team2NameTextYellow);
        IdentityDisplay.TeamName(__1, __instance._team2NameTextBlue);
    }
}

[HarmonyPatch(typeof(TransferRow), nameof(TransferRow.Init))]
internal static class TransferClubIdentityPatch
{
    private static void Postfix(TransferRow __instance, ContractOffer __0) =>
        IdentityEventTeams.Transfer(__0, __instance._teamFrom, __instance._teamTo);
}

[HarmonyPatch(typeof(TransferRowMini), nameof(TransferRowMini.Init))]
internal static class TransferSummaryClubIdentityPatch
{
    private static void Postfix(TransferRowMini __instance, ContractOffer __0) =>
        IdentityEventTeams.Transfer(__0, __instance._teamFrom, __instance._teamTo);
}

[HarmonyPatch(typeof(SponsoredTeamPrefab), nameof(SponsoredTeamPrefab.Init))]
internal static class SponsorClubIdentityPatch
{
    private static void Postfix(SponsoredTeamPrefab __instance, DataTeam __0) =>
        IdentityDisplay.TeamName(__0, __instance._text);
}
