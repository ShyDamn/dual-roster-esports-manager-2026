namespace DualRoster.CareerPeople;

internal static class MatchParticipation
{
    internal static IEnumerable<DataMatch> OfficialSeries(DateTime from, DateTime through)
    {
        var end = through.Date.AddDays(1);
        var matches = MatchStorage.GetByDateRange(NativeDate(from), NativeDate(end), null);
        if (matches == null) yield break;
        for (var i = 0; i < matches.Count; i++)
        {
            var match = matches[i];
            if (match == null || !match.IsMatchOver || match.ByTechicalIssue || string.IsNullOrEmpty(match.TournamentId) ||
                (match.Type & TypeMatch.TRAINING) != 0 || match.Date.Ticks >= end.Ticks) continue;
            yield return match;
        }
    }

    internal static bool Played(DataMatch match, string playerId)
    {
        var maps = match.MapStats;
        if (maps == null) return false;
        for (var i = 0; i < maps.Count; i++)
            if (maps[i]?.PlayerStats?.ContainsKey(playerId) == true) return true;
        return false;
    }

    internal static Il2CppSystem.DateTime NativeDate(DateTime date) => new(date.Date.Ticks);
}
