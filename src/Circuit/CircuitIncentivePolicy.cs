namespace DualRoster.Circuit;

internal sealed record CircuitClub
{
    internal string Id { get; }
    internal string Name { get; }

    internal CircuitClub(string id, string name)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A club needs a stable ID.", nameof(id));
        Id = id;
        Name = string.IsNullOrWhiteSpace(name) ? id : name;
    }
}

internal sealed record CircuitClubEventResult
{
    internal string ClubId { get; }
    internal bool Invited { get; }
    internal bool Attended { get; }
    internal long AverageViewers { get; }

    internal CircuitClubEventResult(string clubId, bool invited, bool attended, long averageViewers)
    {
        if (string.IsNullOrWhiteSpace(clubId)) throw new ArgumentException("An event result needs a club ID.", nameof(clubId));
        if (averageViewers < 0 || (!attended && averageViewers != 0))
            throw new ArgumentOutOfRangeException(nameof(averageViewers), "Only an attending club can have nonnegative audience data.");
        ClubId = clubId;
        Invited = invited;
        Attended = attended;
        AverageViewers = averageViewers;
    }
}

internal sealed record CircuitEvent
{
    internal int Year { get; }
    internal string Id { get; }
    internal int PointsForTopFour { get; }
    internal bool IsMajor { get; }
    internal IReadOnlyList<CircuitClubEventResult> Results { get; }

    internal CircuitEvent(int year, string id, int pointsForTopFour, IEnumerable<CircuitClubEventResult> results,
        bool isMajor = false)
    {
        if (year < 1900 || year > 9998) throw new ArgumentOutOfRangeException(nameof(year));
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("An event needs a stable ID.", nameof(id));
        if (pointsForTopFour < 1 || pointsForTopFour > 100)
            throw new ArgumentOutOfRangeException(nameof(pointsForTopFour));
        Year = year;
        Id = id;
        PointsForTopFour = pointsForTopFour;
        IsMajor = isMajor;
        Results = Array.AsReadOnly((results ?? throw new ArgumentNullException(nameof(results))).ToArray());
    }
}

internal sealed record CircuitTransaction(string Description, bool IsAnnualClubBonus, long Amount);

internal sealed record CircuitStanding(string ClubId, string Name, int EventsAttended, int EventsSkipped,
    int RollingDeclines, int RollingDeclineLimit, decimal ViewershipPoints, decimal ContributionPoints,
    bool Eligible, int? AwardRank, long Payout);

internal sealed record CircuitSeason(int Year, long Allocation, long Distributed, long Forfeited, int CompletedEventCount,
    int RollingDeclineLimit, IReadOnlyList<CircuitStanding> Standings);

internal static class CircuitIncentivePolicy
{
    internal const int AwardLimit = 16;
    internal const int MaxAnnualDeclines = 2;
    internal const long AnnualAllocation = 3_150_000;
    private const string ReceiptPrefix = "[DualRoster:CircuitIncentive:";

    internal static CircuitSeason Build(int year, IReadOnlyCollection<CircuitClub> clubs,
        IEnumerable<CircuitEvent> events, long allocation = AnnualAllocation, int winnerLimit = AwardLimit)
    {
        if (year < 1900 || year > 9998) throw new ArgumentOutOfRangeException(nameof(year));
        if (clubs == null) throw new ArgumentNullException(nameof(clubs));
        if (events == null) throw new ArgumentNullException(nameof(events));
        if (allocation < 0) throw new ArgumentOutOfRangeException(nameof(allocation));
        if (winnerLimit < 1 || winnerLimit > 1000) throw new ArgumentOutOfRangeException(nameof(winnerLimit));

        var clubById = new Dictionary<string, CircuitClub>(StringComparer.Ordinal);
        foreach (var club in clubs)
            if (!clubById.TryAdd(club.Id, club)) throw new ArgumentException("Club IDs must be unique.", nameof(clubs));

        var relevantEvents = events.Where(item => item.Year == year || item.Year == year - 1)
            .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
        var eventIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in relevantEvents)
            if (!eventIds.Add(item.Id)) throw new ArgumentException("Event IDs must be unique within a season.", nameof(events));

        var seasonEvents = relevantEvents.Where(item => item.Year == year).ToArray();
        var rollingDeclineLimit = relevantEvents.Any(item => item.IsMajor) ? 2 : 3;
        var totals = clubById.Values.ToDictionary(club => club.Id,
            club => new ClubTotal(club.Id, club.Name), StringComparer.Ordinal);
        foreach (var item in relevantEvents) ApplyEvent(item, totals, clubById, year);

        foreach (var row in totals.Values)
        {
            row.Contribution = row.ViewershipPoints * row.EventsAttended;
            row.RollingDeclines = row.EventsSkipped + row.PreviousEventsSkipped;
            row.Eligible = row.EventsAttended > 0 && row.EventsSkipped <= MaxAnnualDeclines &&
                row.RollingDeclines <= rollingDeclineLimit && row.Contribution > 0;
        }

        var provisionalWinners = totals.Values.Where(row => row.Contribution > 0)
            .OrderByDescending(row => row.Contribution)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .ThenBy(row => row.Id, StringComparer.Ordinal)
            .Take(winnerLimit).ToArray();
        Allocate(provisionalWinners, allocation);
        var forfeited = provisionalWinners.Where(row => !row.Eligible).Sum(row => row.Payout);
        foreach (var row in totals.Values) row.Payout = 0;

        var winners = totals.Values.Where(row => row.Eligible)
            .OrderByDescending(row => row.Contribution)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .ThenBy(row => row.Id, StringComparer.Ordinal)
            .Take(winnerLimit).ToArray();
        Allocate(winners, allocation - forfeited);

        var ranks = winners.Select((row, index) => (row.Id, Rank: index + 1))
            .ToDictionary(pair => pair.Id, pair => pair.Rank, StringComparer.Ordinal);
        var standings = totals.Values.Select(row => new CircuitStanding(
                row.Id, row.Name, row.EventsAttended, row.EventsSkipped, row.RollingDeclines, rollingDeclineLimit,
                row.ViewershipPoints, row.Contribution, row.Eligible,
                ranks.TryGetValue(row.Id, out var rank) ? rank : null, row.Payout))
            .OrderBy(row => row.AwardRank.HasValue ? 0 : row.Eligible ? 1 : 2)
            .ThenBy(row => row.AwardRank ?? int.MaxValue)
            .ThenByDescending(row => row.ContributionPoints)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .ThenBy(row => row.ClubId, StringComparer.Ordinal)
            .ToArray();

        return new CircuitSeason(year, allocation, standings.Sum(row => row.Payout), forfeited, seasonEvents.Length,
            rollingDeclineLimit, Array.AsReadOnly(standings));
    }

    internal static bool IsPayoutWindow(DateTime date, int seasonYear) =>
        seasonYear >= 1900 && seasonYear < 9999 && date.Year == seasonYear + 1 && date.Month <= 3;

    internal static string ReceiptTag(int year)
    {
        if (year < 1900 || year > 9998) throw new ArgumentOutOfRangeException(nameof(year));
        return ReceiptPrefix + year.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]";
    }

    internal static bool HasReceipt(int year, IEnumerable<CircuitTransaction> transactions) =>
        FindReceipt(year, transactions) != null;

    internal static long ReceiptAmount(int year, IEnumerable<CircuitTransaction> transactions) =>
        FindReceipt(year, transactions)?.Amount ?? 0;

    internal static string Description(int year, string localizedTitle) =>
        $"{localizedTitle} · {year.ToString(System.Globalization.CultureInfo.InvariantCulture)} {ReceiptTag(year)}";

    private static CircuitTransaction? FindReceipt(int year, IEnumerable<CircuitTransaction> transactions)
    {
        if (transactions == null) throw new ArgumentNullException(nameof(transactions));
        var tag = ReceiptTag(year);
        return transactions.LastOrDefault(item => item.IsAnnualClubBonus &&
            (item.Description ?? "").IndexOf(tag, StringComparison.Ordinal) >= 0);
    }

    private static void ApplyEvent(CircuitEvent item, IDictionary<string, ClubTotal> totals,
        IReadOnlyDictionary<string, CircuitClub> clubs, int currentYear)
    {
        var eventClubs = item.Results.Where(result => clubs.ContainsKey(result.ClubId))
            .GroupBy(result => result.ClubId, StringComparer.Ordinal)
            .Select(group => new EventClub(group.Key, group.Any(row => row.Invited), group.Any(row => row.Attended),
                group.Where(row => row.Attended).Select(row => row.AverageViewers).DefaultIfEmpty().Max()))
            .ToArray();

        var countForCurrentYear = item.Year == currentYear;
        foreach (var row in eventClubs)
        {
            var total = totals[row.Id];
            if (row.Invited && !row.Attended)
            {
                if (countForCurrentYear) total.EventsSkipped++;
                else total.PreviousEventsSkipped++;
            }
            if (countForCurrentYear && row.Attended) total.EventsAttended++;
        }

        if (!countForCurrentYear) return;

        var audienceRows = eventClubs.Where(row => row.Attended && row.AverageViewers > 0)
            .OrderByDescending(row => row.AverageViewers)
            .ThenBy(row => row.Id, StringComparer.Ordinal).ToArray();
        var first = 0;
        while (first < audienceRows.Length)
        {
            var end = first + 1;
            while (end < audienceRows.Length && audienceRows[end].AverageViewers == audienceRows[first].AverageViewers) end++;
            var tiedPoints = 0m;
            for (var rank = first + 1; rank <= end; rank++) tiedPoints += PointsAtRank(item.PointsForTopFour, rank);
            var pointsPerClub = tiedPoints / (end - first);
            for (var index = first; index < end; index++) totals[audienceRows[index].Id].ViewershipPoints += pointsPerClub;
            first = end;
        }
    }

    private static decimal PointsAtRank(int topFourPoints, int rank) => rank <= 4 ? topFourPoints
        : rank <= 8 ? topFourPoints * .75m
        : rank <= 12 ? topFourPoints * .5m
        : 0m;

    private static void Allocate(IReadOnlyList<ClubTotal> winners, long allocation)
    {
        if (winners.Count == 0 || allocation == 0) return;
        var totalPoints = winners.Sum(row => row.Contribution);
        if (totalPoints <= 0) return;

        var fractions = new Dictionary<string, decimal>(StringComparer.Ordinal);
        long assigned = 0;
        foreach (var row in winners)
        {
            var exact = allocation * row.Contribution / totalPoints;
            row.Payout = (long)decimal.Floor(exact);
            fractions[row.Id] = exact - row.Payout;
            assigned += row.Payout;
        }

        var remaining = allocation - assigned;
        foreach (var row in winners.OrderByDescending(row => fractions[row.Id])
                     .ThenByDescending(row => row.Contribution)
                     .ThenBy(row => row.Name, StringComparer.Ordinal)
                     .ThenBy(row => row.Id, StringComparer.Ordinal).Take((int)remaining))
            row.Payout++;
    }

    private sealed class ClubTotal
    {
        internal string Id { get; }
        internal string Name { get; }
        internal int EventsAttended;
        internal int EventsSkipped;
        internal int PreviousEventsSkipped;
        internal int RollingDeclines;
        internal decimal ViewershipPoints;
        internal decimal Contribution;
        internal bool Eligible;
        internal long Payout;

        internal ClubTotal(string id, string name) { Id = id; Name = name; }
    }

    private sealed record EventClub(string Id, bool Invited, bool Attended, long AverageViewers);
}
