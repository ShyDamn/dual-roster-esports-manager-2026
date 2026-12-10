using DualRoster.CareerPeople;
using DualRoster.Shared;

namespace DualRoster.NationalYouth;

internal static class NationalYouthHistory
{
    private static MonthlyWaves? _current;

    internal static IReadOnlyList<YouthWave> Waves(DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        var ledger = DataStandings.Ledger;
        if (ledger?.Matches == null) return Array.Empty<YouthWave>();
        var key = new HistoryKey(SlotController.CurrentSlot, GlobalValues.WorldSeed, ledger.Pointer, first);
        if (_current?.Key == key) return _current.Waves;
        var waves = NationalYouthPolicy.ForMonth(first, ReadTitles(first, ledger));
        _current = new MonthlyWaves(key, waves);
        return waves;
    }

    internal static NationalTitle[] ReadTitles(DateOnly first, StandingsLedger ledger)
    {
        var from = MatchParticipation.NativeDate(first.AddMonths(-18).ToDateTime(TimeOnly.MinValue));
        var through = MatchParticipation.NativeDate(first.AddMonths(-3).AddDays(1).ToDateTime(TimeOnly.MinValue));
        var candidates = DataTournaments.GetByDateRange(from, through, null).ToArray()
            .Where(tournament => tournament.State == TournamentState.Finished && Weight(tournament.Tier).HasValue)
            .Select(tournament => (Tournament: tournament, Winner: tournament.FinalList?.ToArray().FirstOrDefault(row => row.Place == 1)?.TeamId))
            .Where(candidate => !string.IsNullOrEmpty(candidate.Winner))
            .ToDictionary(candidate => candidate.Tournament.Id, candidate => candidate);
        if (candidates.Count == 0 || ledger.Matches == null) return Array.Empty<NationalTitle>();

        var latestWin = new Dictionary<string, StandingsMatch>(StringComparer.Ordinal);
        foreach (var match in ledger.Matches)
        {
            if (match?.TournamentId == null || !candidates.TryGetValue(match.TournamentId, out var candidate) ||
                candidate.Winner != match.WinnerId) continue;
            if (!latestWin.TryGetValue(match.TournamentId, out var already) || match.Date.Ticks >= already.Date.Ticks)
                latestWin[match.TournamentId] = match;
        }

        var titles = new List<NationalTitle>();
        foreach (var (id, match) in latestWin)
        {
            var tournament = candidates[id].Tournament;
            var club = DataTeams.Get(match.WinnerId);
            var home = club is { IsAcademy: true } ? DataTeams.Get(club.OriginTeamId)?.Country : club?.Country;
            var five = match.WinnerLineup?.ToArray();
            if (five == null || five.Length != 5 || five.Distinct(StringComparer.Ordinal).Count() != 5) continue;
            var starterCountries = five.Select(id => CountryOf(DataPlayers.Get(id)?.Country)).ToArray();
            var country = NationalYouthPolicy.CountryOf(CountryOf(home), starterCountries);
            if (country != null && Weight(tournament.Tier) is { } weight)
                titles.Add(new NationalTitle(id, DateOnly.FromDateTime(new DateTime(tournament.DateEnd.Ticks)), country, weight));
        }
        return titles.ToArray();
    }

    private static string? CountryOf(string? country) =>
        string.IsNullOrWhiteSpace(country) ? null : CountrySpellings.Canonical(country);

    private static TitleWeight? Weight(TournamentType tier) => tier switch
    {
        TournamentType.Major => TitleWeight.Major,
        TournamentType.T1 => TitleWeight.TopTier,
        TournamentType.T2 => TitleWeight.SecondTier,
        _ => null
    };

    private readonly record struct HistoryKey(string Slot, int Seed, IntPtr Ledger, DateOnly FirstDay);
    private sealed record MonthlyWaves(HistoryKey Key, IReadOnlyList<YouthWave> Waves);
}
