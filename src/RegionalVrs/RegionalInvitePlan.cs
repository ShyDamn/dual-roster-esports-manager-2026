namespace DualRoster.RegionalVrs;

internal sealed record RegionalRoster(string Id, string SeatKey, VrsRegion Region, int Standing, string[] Players);
internal sealed record RegionalMajorSeat(int Stage, RegionalRoster Team);

internal sealed class MajorRegionalQuotas
{
    private static readonly int[] Opening = { 6, 6, 4 };
    private readonly int[][] _stages;

    private MajorRegionalQuotas(int[] second, int[] third) => _stages = new[] { Opening, second, third };

    internal int For(VrsRegion region, int stage) => _stages[stage - 1][(int)region];

    // Played 2026 editions have organizer-verified regional allocations. Until a
    // later in-career Major finishes, the second edition supplies the baseline.
    internal static MajorRegionalQuotas ForSeason(DateTime starts) => starts.Year == 2026 && starts.Month <= 7
        ? new(second: new[] { 5, 3, 0 }, third: new[] { 6, 1, 1 })
        : new(second: new[] { 6, 1, 1 }, third: new[] { 6, 2, 0 });

    internal static MajorRegionalQuotas? FromPrevious(IReadOnlyCollection<VrsRegion> stageTwoAdvancers,
        IReadOnlyCollection<VrsRegion> playoffTeams) => stageTwoAdvancers.Count == 8 && playoffTeams.Count == 8
        ? new(CountByRegion(stageTwoAdvancers), CountByRegion(playoffTeams))
        : null;

    private static int[] CountByRegion(IEnumerable<VrsRegion> teams) =>
        VrsRegions.All.Select(region => teams.Count(team => team == region)).ToArray();
}

internal sealed class RegionalInvitePlan
{
    private readonly RegionalRoster[] _pool;
    internal IReadOnlyList<RegionalMajorSeat> Initial { get; }

    private RegionalInvitePlan(RegionalRoster[] pool, List<RegionalMajorSeat> seats)
    {
        _pool = pool;
        Initial = seats.AsReadOnly();
    }

    internal static RegionalInvitePlan? Create(IEnumerable<RegionalRoster> teams, MajorRegionalQuotas quotas)
    {
        var pool = teams.OrderBy(team => team.Standing).ThenBy(team => team.Id, StringComparer.Ordinal)
            .DistinctBy(team => team.Id, StringComparer.Ordinal).ToArray();
        var occupied = new HashSet<string>(StringComparer.Ordinal);
        var initial = new List<RegionalMajorSeat>(32);
        for (var stage = 3; stage >= 1; stage--)
            foreach (var region in VrsRegions.All)
                if (!Allocate(pool, occupied, initial, stage, region, quotas.For(region, stage))) return null;
        return new RegionalInvitePlan(pool, initial);
    }

    internal IReadOnlyList<RegionalMajorSeat>? Resolve(Func<RegionalRoster, bool> isEligible)
    {
        var selected = Initial.Where(seat => isEligible(seat.Team)).ToArray();
        var selectedIds = selected.Select(seat => seat.Team.Id).ToHashSet(StringComparer.Ordinal);
        var occupied = selected.Select(seat => seat.Team.SeatKey).ToHashSet(StringComparer.Ordinal);
        var reserves = _pool.Where(isEligible).ToArray();
        var field = new List<RegionalMajorSeat>(32);
        foreach (var seat in Initial)
        {
            if (selectedIds.Contains(seat.Team.Id)) field.Add(seat);
            else if (!Allocate(reserves, occupied, field, seat.Stage, seat.Team.Region, 1)) return null;
        }
        return field.AsReadOnly();
    }

    internal static bool HasSameFive(RegionalRoster roster, IEnumerable<string> playerIds) =>
        roster.Players.ToHashSet(StringComparer.Ordinal).SetEquals(playerIds);

    private static bool Allocate(IEnumerable<RegionalRoster> pool, HashSet<string> occupied, List<RegionalMajorSeat> seats,
        int stage, VrsRegion region, int count)
    {
        var chosen = pool.Where(team => team.Region == region && !occupied.Contains(team.SeatKey))
            .DistinctBy(team => team.SeatKey, StringComparer.Ordinal).Take(count).ToArray();
        foreach (var team in chosen)
        {
            occupied.Add(team.SeatKey);
            seats.Add(new RegionalMajorSeat(stage, team));
        }
        return chosen.Length == count;
    }
}
