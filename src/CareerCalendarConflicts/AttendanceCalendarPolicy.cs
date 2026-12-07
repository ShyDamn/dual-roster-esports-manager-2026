namespace DualRoster.CareerCalendarConflicts;

internal sealed record CalendarCommitment(string TeamId, DateTime FirstDay, DateTime LastDay, string EventName);

internal static class AttendanceCalendarPolicy
{
    internal static DateTime LastDay(DateTime start, int nativeDuration) => start.Date.AddDays(Math.Max(1, nativeDuration) - 1);

    internal static CalendarCommitment? FindConflict(string teamId, DateTime start, int nativeDuration,
        IEnumerable<CalendarCommitment> commitments)
    {
        var last = LastDay(start, nativeDuration);
        return commitments.Where(commitment => commitment.TeamId == teamId && commitment.FirstDay.Date <= last &&
                commitment.LastDay.Date >= start.Date && commitment.LastDay.Date >= commitment.FirstDay.Date)
            .OrderBy(commitment => commitment.FirstDay).FirstOrDefault();
    }

    internal static DateTime? FirstFreeStart(string teamId, DateTime earliest, DateTime lastStart, int nativeDuration,
        IReadOnlyCollection<CalendarCommitment> commitments)
    {
        for (var day = earliest.Date; day <= lastStart.Date; day = day.AddDays(1))
        {
            var conflict = FindConflict(teamId, day, nativeDuration, commitments);
            if (conflict == null) return day;
            day = conflict.LastDay.Date;
        }
        return null;
    }
}
