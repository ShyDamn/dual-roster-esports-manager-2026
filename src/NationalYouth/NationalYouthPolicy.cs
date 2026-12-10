namespace DualRoster.NationalYouth;

internal enum TitleWeight { SecondTier = 2, TopTier = 4, Major = 8 }

internal sealed record NationalTitle(string Id, DateOnly Finished, string Country, TitleWeight Weight);
internal sealed record YouthWave(string Country, int ExtraDraws);

internal static class NationalYouthPolicy
{
    private const int DrawCount = 10_000;
    private const int MaxWorldDraws = 3000;
    private const int MaxCountryDraws = 1800;
    private const int DrawsPerPoint = 150;

    internal static string? CountryOf(string? home, IReadOnlyList<string?> starters) =>
        !string.IsNullOrEmpty(home) && starters.Count == 5 &&
        starters.All(value => string.Equals(value, home, StringComparison.OrdinalIgnoreCase)) ? home : null;

    internal static YouthWave[] ForMonth(DateOnly firstDay, IEnumerable<NationalTitle> results)
    {
        var latest = firstDay.AddMonths(-3);
        var earliest = firstDay.AddMonths(-18);
        return results.Where(result => result.Finished <= latest && result.Finished > earliest)
            .DistinctBy(result => result.Id, StringComparer.Ordinal)
            .GroupBy(result => result.Country, StringComparer.OrdinalIgnoreCase)
            .Select(group => (Country: group.Key, Points: group.Sum(result => (int)result.Weight)))
            .Where(result => result.Points >= (int)TitleWeight.TopTier)
            .OrderByDescending(result => result.Points).ThenBy(result => result.Country, StringComparer.Ordinal)
            .Select(result => new YouthWave(result.Country, Math.Min(MaxCountryDraws, result.Points * DrawsPerPoint)))
            .ToArray();
    }

    internal static string? Choose(IReadOnlyList<YouthWave> waves, int roll)
    {
        var total = waves.Sum(wave => wave.ExtraDraws);
        var limit = Math.Min(total, MaxWorldDraws);
        if (roll < 0 || roll >= limit) return null;
        var offset = roll * total / limit;
        foreach (var wave in waves)
        {
            offset -= wave.ExtraDraws;
            if (offset < 0) return wave.Country;
        }
        return null;
    }

    internal static int Draw(int worldSeed, int day, int index)
    {
        var bits = unchecked((uint)worldSeed ^ ((uint)day * 0x9e3779b9u) ^ ((uint)index * 0x85ebca6bu));
        bits = unchecked((bits ^ (bits >> 16)) * 0x7feb352du);
        bits = unchecked((bits ^ (bits >> 15)) * 0x846ca68bu);
        return (int)((bits ^ (bits >> 16)) % DrawCount);
    }
}
