using System.Security.Cryptography;
using System.Text;
using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster.NationalWorldCup;

internal static class NationalReleaseFinance
{
    internal static void Settle(DataTournament tournament)
    {
        if (!NationalWorldCupPolicy.IsNewFormatEvent(tournament) || tournament.State != TournamentState.Finished ||
            tournament.FinalList is not { Count: > 0 } results || FinancesEventEngine.Instance is not { } finances) return;
        try
        {
            if (NationalCupStore.Open()?.Get(tournament.Id) is not { Released: true, ClubsAtCallUp: { } clubs } edition) return;
            var places = results.ToArray().Where(row => row.Place > 0)
                .GroupBy(row => row.TeamId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Min(row => row.Place), StringComparer.Ordinal);
            var history = DataTournaments.GetHistoryRow(tournament.Id)?.Places;
            var amounts = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var roster in edition.Rosters)
            {
                var id = roster.TeamId;
                var historyPlace = history != null && history.TryGetValue(id, out var historical) ? historical : 0;
                var mainDraw = tournament.Participants != null && tournament.Participants.TryGetValue(id, out var participant) &&
                    participant.EntryState is TournamentEntryState.AutoQualified or TournamentEntryState.Qualified;
                var place = NationalTeamSelection.ReleasePlacement(places.GetValueOrDefault(id), historyPlace, mainDraw,
                    tournament.TeamsStats?.ContainsKey(id) == true);
                var amount = NationalTeamSelection.ReleaseFee(tournament.PrizeFund, place);
                foreach (var player in roster.Players)
                    if (clubs.TryGetValue(player, out var club)) amounts[club] = amounts.GetValueOrDefault(club) + amount;
            }
            foreach (var (club, amount) in amounts) Post(finances, tournament, club, amount);
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"ENC release compensation was not settled for {tournament.Id}: {error.Message}"); }
    }

    private static void Post(FinancesEventEngine finances, DataTournament tournament, string clubId, long amount)
    {
        if (amount is <= 0 or > int.MaxValue || DataTeams.Get(clubId) is not { } club || !Rules.IsPlayerTeam(club) ||
            DataFinances.LedgerOfUserSquad(club) is not { Transactions: { } transactions } ledger) return;
        if ((long)ledger.Get(finances.GetBudgetTypeByFinance(FinanceType.TOURNAMENT)) + amount > int.MaxValue) return;
        var marker = ReceiptMarker(tournament.Id, clubId);
        foreach (var transaction in transactions)
            if (transaction?.TypeTransaction == FinanceType.TOURNAMENT &&
                transaction.Description?.EndsWith(marker, StringComparison.Ordinal) == true) return;

        var title = UiText.T("Компенсация за вызов игроков в сборную", "National-team player release compensation");
        var previous = FinanceJournal.CurrentEvent;
        FinanceJournal.CurrentEvent = new(tournament.Id, tournament.Name, tournament.DateEnd.ToString("yyyy-MM"));
        try { finances.FinanceOperation((int)amount, FinanceType.TOURNAMENT, $"{title} · {tournament.Name} {marker}", ledger); }
        finally { FinanceJournal.CurrentEvent = previous; }
    }

    internal static string ReceiptMarker(string eventId, string clubId)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes($"{eventId.Length}:{eventId}{clubId}"));
        return "[ENC-" + Convert.ToHexString(digest.AsSpan(0, 16)) + "]";
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.Finish))]
internal static class NationalReleaseFinancePatch
{
    private static void Postfix(DataTournament __instance) => NationalReleaseFinance.Settle(__instance);
}
