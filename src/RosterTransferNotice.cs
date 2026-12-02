using DualRoster.RosterRules;
using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster;

[HarmonyPatch(typeof(PopupCreator), nameof(PopupCreator.ShowSellListing))]
internal static class RosterTransferNotice
{
    [ThreadStatic] private static bool _confirmed;

    private static bool Prefix(PopupCreator __instance, DataUser __0, PlayerTransferWindow __1)
    {
        if (_confirmed || __0?.TryCast<DataPlayer>() == null || string.IsNullOrEmpty(__0.TeamId)) return true;
        var team = DataTeams.Get(__0.TeamId);
        if (team == null || !Rules.IsPlayerTeam(team)) return true;
        var impact = TournamentRosterRuleService.TransferImpact(team, __0.Id);
        if (string.IsNullOrEmpty(impact)) return true;
        __instance.ShowConfirmation(
            UiText.T("Влияние трансфера на заявку", "Transfer impact on tournament entries"),
            impact + "\n\n" + UiText.T("Продолжить выставление на трансфер?", "Continue with the transfer listing?"),
            (Action)(() =>
            {
                _confirmed = true;
                try { __instance.ShowSellListing(__0, __1); }
                finally { _confirmed = false; }
            }));
        return false;
    }
}
