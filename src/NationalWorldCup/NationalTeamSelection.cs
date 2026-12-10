namespace DualRoster.NationalWorldCup;

internal sealed record NationalCandidate(string Id, string Country, string? RankedClubId, int Strength, bool Released);

internal sealed record NationalTeamSelection(string Country, IReadOnlyList<string> PlayerIds, long Strength)
{
    private const int Starters = 5;
    private const int PlayersPerRankedClub = 3;
    internal const int Finalists = 24;
    internal const int DirectPlaces = 8;
    internal const int MainStagePlaces = 16;
    internal const int PaidPlaces = 16;
    private const int ReferencePrizePool = 1_320_000;
    private const int ReferencePaidSeats = Starters + 1;

    internal static int ReleasePlacement(int finalPlace, int historyPlace, bool inMainDraw, bool played)
    {
        if (finalPlace > 0) return finalPlace;
        if (historyPlace > 0) return historyPlace;
        // The game omits some group-stage places. ENC pays positions 9–16 equally.
        return inMainDraw && played ? PaidPlaces : 0;
    }

    internal static int ReleaseFee(int prizeFund, int place) => place is > 0 and <= PaidPlaces
        ? ModeledTeamPrize(prizeFund, place) * 4 / (ReferencePaidSeats * 10) : 0;

    internal static int ModeledTeamPrize(int prizeFund, int place)
    {
        var referencePrize = place switch
        {
            1 => 300_000,
            2 => 180_000,
            3 => 90_000,
            4 => 60_000,
            >= 5 and <= 8 => 43_500,
            >= 9 and <= 16 => 36_000,
            >= 17 and <= 20 => 30_000,
            >= 21 and <= Finalists => 27_000,
            _ => 0
        };
        return (int)((long)Math.Max(prizeFund, 0) * referencePrize / ReferencePrizePool);
    }

    internal static IReadOnlyList<NationalTeamSelection> Build(IEnumerable<NationalCandidate> candidates, int finalistCount)
    {
        if (finalistCount < 0) throw new ArgumentOutOfRangeException(nameof(finalistCount));
        return candidates.Where(player => player.Released && !string.IsNullOrWhiteSpace(player.Id) &&
                !string.IsNullOrWhiteSpace(player.Country))
            .OrderByDescending(player => player.Strength).ThenBy(player => player.Id, StringComparer.Ordinal)
            .ThenBy(player => player.Country, StringComparer.Ordinal)
            .DistinctBy(player => player.Id, StringComparer.Ordinal)
            .GroupBy(player => player.Country, StringComparer.OrdinalIgnoreCase)
            .Select(group => Select(group.Key, group)).OfType<NationalTeamSelection>()
            .OrderByDescending(team => team.Strength).ThenBy(team => team.Country, StringComparer.Ordinal)
            .Take(finalistCount).ToArray();
    }

    internal static bool IsEvent(string? id, string? name)
    {
        if (id?.StartsWith("dr-calendar-", StringComparison.OrdinalIgnoreCase) == true &&
            id.Contains("-enc-", StringComparison.OrdinalIgnoreCase)) return true;
        const string title = "Esports Nations Cup";
        var nameParts = (name ?? "").Trim();
        return nameParts.Equals(title, StringComparison.OrdinalIgnoreCase) ||
            nameParts.StartsWith(title + " ", StringComparison.OrdinalIgnoreCase) &&
            nameParts.Length == title.Length + 5 && int.TryParse(nameParts.AsSpan(title.Length + 1), out var year) &&
            year is >= 2026 and <= 2100;
    }

    private static NationalTeamSelection? Select(string country, IEnumerable<NationalCandidate> players)
    {
        var lineup = new List<NationalCandidate>(Starters);
        var represented = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var player in players)
        {
            if (player.RankedClubId is { Length: > 0 } club)
            {
                var fromClub = represented.GetValueOrDefault(club);
                if (fromClub >= PlayersPerRankedClub) continue;
                represented[club] = fromClub + 1;
            }
            lineup.Add(player);
            if (lineup.Count == Starters)
                return new(country, lineup.Select(member => member.Id).ToArray(), lineup.Sum(member => (long)member.Strength));
        }
        return null;
    }
}
