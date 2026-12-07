#if DUALROSTER_TESTING
#if DUALROSTER_TESTING
using System.Text;

namespace DualRoster.AcademyVrs;

// Read-only probe for an isolated Phantom career. It reports native ERS values,
// completed tournaments, and the records consumed by DataStandings.
internal static class AcademyErsDiagnostics
{
    internal static void Run()
    {
        var main = GlobalValues.DataTeam ?? throw new InvalidOperationException("No active club.");
        var academy = main.GetAcademyTeam() ?? throw new InvalidOperationException("No academy team.");
        LogTeam("main", main);
        LogTeam("academy", academy);

        var today = GlobalValues.CurrentDate;
        var start = today.AddDays(-180);
        var tournaments = DataTournaments.GetByDateRange(start, today.AddDays(1), null).ToArray();
        Plugin.Logger.LogInfo($"[AcademyERS] date={FormatDate(today)} eventsInWindow={tournaments.Length}");

        foreach (var tournament in tournaments.OrderByDescending(value => value.DateEnd.Ticks))
        {
            TeamTournamentState? participation = null;
            if (tournament.Participants != null) tournament.Participants.TryGetValue(academy.Id, out participation);
            TournamentFinalData? final = null;
            if (tournament.FinalList != null)
                for (var i = 0; i < tournament.FinalList.Count; i++)
                    if (tournament.FinalList[i]?.TeamId == academy.Id) { final = tournament.FinalList[i]; break; }
            if (participation == null && final == null) continue;

            var place = 0;
            var resultHistory = DataTournaments.GetHistoryRow(tournament.Id);
            if (resultHistory?.Places != null) resultHistory.Places.TryGetValue(academy.Id, out place);
            Plugin.Logger.LogInfo($"[AcademyERS] tournament id={tournament.Id} name={tournament.Name} tier={tournament.Tier} state={tournament.State} end={FormatDate(tournament.DateEnd)} participant={participation != null} active={participation?.IsActive} startERS={participation?.StartERS} change={participation?.ErsChange?.ToString() ?? "null"} rank={participation?.RankBefore}->{participation?.RankAfter} finalPlace={final?.Place} finalMoney={final?.Money} finalERS={final?.ERS} historyPlace={place}");
        }

        var ledger = DataStandings.Ledger;
        Plugin.Logger.LogInfo($"[AcademyERS] ledger matches={ledger?.Matches?.Count ?? 0} events={ledger?.Events?.Count ?? 0}");
        if (ledger?.Events != null)
        {
            var emitted = 0;
            for (var i = ledger.Events.Count - 1; i >= 0 && emitted < 24; i--)
            {
                var value = ledger.Events[i];
                var academyPrize = 0;
                var hasAcademyPrize = false;
                if (value?.Prizes != null)
                    for (var j = 0; j < value.Prizes.Count; j++)
                        if (value.Prizes[j]?.TeamId == academy.Id)
                        {
                            academyPrize = value.Prizes[j].Money;
                            hasAcademyPrize = true;
                            break;
                        }
                if (!hasAcademyPrize && value != null && value.EndDate.Ticks < start.Ticks) continue;
                Plugin.Logger.LogInfo($"[AcademyERS] ledgerEvent id={value?.TournamentId} date={(value == null ? "null" : FormatDate(value.EndDate))} tier={value?.Tier} pool={value?.PrizePool} lan={value?.IsLan} academyPrize={(hasAcademyPrize ? academyPrize.ToString() : "none")}");
                emitted++;
            }
        }

        if (ledger?.Matches != null)
        {
            var emitted = 0;
            for (var i = ledger.Matches.Count - 1; i >= 0 && emitted < 24; i--)
            {
                var match = ledger.Matches[i];
                if (match == null || (match.WinnerId != academy.Id && match.LoserId != academy.Id)) continue;
                Plugin.Logger.LogInfo($"[AcademyERS] ledgerMatch id={match.MatchId} date={FormatDate(match.Date)} event={match.TournamentId} win={match.WinnerId == academy.Id} winner={match.WinnerId} loser={match.LoserId}");
                emitted++;
            }
        }
    }

    private static void LogTeam(string label, DataTeam team)
    {
        var ers = team.ERSData;
        var rank = DataTeams.GetERSPlace(team);
        Plugin.Logger.LogInfo($"[AcademyERS] team={label} id={team.Id} name={team.Name} isAcademy={team.IsAcademy} origin={team.OriginTeamId} ERS={team.ERS} current={ers?.CurrentValue} start={team.StartERS} min={DataTeam.MinERS} historyCount={ers?.History?.Count ?? 0} ersPlace={rank}");
        if (ers?.History is not { } history) return;
        var first = Math.Max(0, history.Count - 6);
        var values = new StringBuilder();
        for (var i = first; i < history.Count; i++)
        {
            if (values.Length > 0) values.Append(',');
            values.Append(history[i].ToString("0.0"));
        }
        Plugin.Logger.LogInfo($"[AcademyERS] team={label} recentHistory=[{values}]");
    }

    private static string FormatDate(Il2CppSystem.DateTime value) => new System.DateTime(value.Ticks).ToString("yyyy-MM-dd");
}
#endif
#endif
