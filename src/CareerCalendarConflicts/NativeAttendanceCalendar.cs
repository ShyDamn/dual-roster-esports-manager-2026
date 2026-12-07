using DualRoster.CareerPeople;
using DualRoster.IdentityMessaging;

namespace DualRoster.CareerCalendarConflicts;

internal static class NativeAttendanceCalendar
{
    private const int SearchDays = 90;

    internal static CalendarCommitment? Conflict(DataTeam team, DateTime start, int nativeDuration)
    {
        var through = AttendanceCalendarPolicy.LastDay(start, nativeDuration);
        return AttendanceCalendarPolicy.FindConflict(team.Id, start, nativeDuration,
            TeamMatches(team, start.Date, through).Concat(TeamTournaments(team, start.Date, through)));
    }

    internal static DateTime? FirstClearStart(DataTeam team, DateTime earliest, int nativeDuration)
    {
        var lastStart = earliest.Date.AddDays(SearchDays - 1);
        var through = AttendanceCalendarPolicy.LastDay(lastStart, nativeDuration);
        var commitments = TeamMatches(team, earliest.Date, through).Concat(TeamTournaments(team, earliest.Date, through)).ToArray();
        return AttendanceCalendarPolicy.FirstFreeStart(team.Id, earliest, lastStart, nativeDuration, commitments);
    }

    private static IEnumerable<CalendarCommitment> TeamMatches(DataTeam team, DateTime from, DateTime through)
    {
        var matches = MatchStorage.GetByDateRange(MatchParticipation.NativeDate(from),
            MatchParticipation.NativeDate(through.AddDays(1)), null);
        if (matches == null) yield break;
        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index];
            if (match != null && ForMatch(team, match) is { } commitment) yield return commitment;
        }
    }

    internal static CalendarCommitment? ForMatch(DataTeam team, DataMatch match)
    {
        if ((match.Team1Id != team.Id && match.Team2Id != team.Id) ||
            (match.Type & TypeMatch.TRAINING) != 0 || string.IsNullOrEmpty(match.TournamentId)) return null;
        var day = new DateTime(match.Date.Ticks).Date;
        return new CalendarCommitment(team.Id, day, day, EventName(DataTournaments.Get(match.TournamentId)));
    }

    private static IEnumerable<CalendarCommitment> TeamTournaments(DataTeam team, DateTime from, DateTime through)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tournament in CalendarEvents(from, through))
        {
            if (tournament == null || !seen.Add(tournament.Id) || tournament.State == TournamentState.Finished ||
                tournament.Participants == null || !tournament.IsActiveParticipant(team.Id)) continue;
            var first = new DateTime(tournament.DateStart.Ticks).Date;
            var last = new DateTime(tournament.DateEnd.Ticks).Date;
            if (last >= from && first <= through)
                yield return new CalendarCommitment(team.Id, first, last, EventName(tournament));
        }
    }

    private static IEnumerable<DataTournament> CalendarEvents(DateTime from, DateTime through)
    {
        var earliestSeason = new DateTime(Math.Max(1, from.Year - 1), 1, 1);
        var stored = DataTournaments.GetByDateRange(MatchParticipation.NativeDate(earliestSeason),
            MatchParticipation.NativeDate(through.AddDays(1)), null);
        if (stored != null)
            for (var index = 0; index < stored.Count; index++) yield return stored[index];
        var active = DataTournaments.ActiveTournaments;
        if (active == null) yield break;
        var count = active.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTournament>>().Count;
        for (var index = 0; index < count; index++) yield return active[index];
    }

    private static string EventName(DataTournament? tournament) => tournament == null ? "" :
        IdentityMessageDisplay.RestoreVisibleNames(tournament.Name);
}
