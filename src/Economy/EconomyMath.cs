namespace DualRoster;

internal sealed record RoyaltyAllocation(
    int Placement,
    int PlacementBasisPoints,
    long GrossEventRevenue,
    long TeamPool,
    long OrganizationRevenue,
    long PlayerPool,
    IReadOnlyList<long> PlayerShares);

internal static class MajorRoyaltyCalculator
{
    internal const int PlacementPoolBasisPoints = 4500;
    internal const int GrossBasisPoints = 10000;
    internal const int DefaultPlayerCount = 5;

    // Valve's published Cologne allocation. Singapore 2026 confirmed the 50% split,
    // but did not publish a new placement schedule; these weights remain configurable.
    internal static readonly int[] DefaultPlacementBasisPoints =
    {
        285, 253, 225, 225, 200, 200, 200, 200, 178, 178, 178, 156, 156, 156, 135, 135,
        115, 115, 115, 100, 100, 100, 90, 90, 81, 81, 81, 76, 76, 76, 72, 72
    };

    internal static int[] NormalizePlacementWeights(IReadOnlyList<int>? weights)
    {
        if (weights == null || weights.Count != 32 || weights.Any(x => x <= 0))
            return DefaultPlacementBasisPoints.ToArray();

        long sum = weights.Sum(x => (long)x);
        if (sum <= 0) return DefaultPlacementBasisPoints.ToArray();

        var normalized = new int[weights.Count];
        var assigned = 0;
        for (var i = 0; i < weights.Count; i++)
        {
            normalized[i] = (int)Math.Round((double)weights[i] * PlacementPoolBasisPoints / sum, MidpointRounding.AwayFromZero);
            assigned += normalized[i];
        }
        normalized[^1] += PlacementPoolBasisPoints - assigned;
        if (normalized.Any(x => x <= 0)) return DefaultPlacementBasisPoints.ToArray();
        return normalized;
    }

    internal static RoyaltyAllocation? Calculate(
        long grossEventRevenue,
        int placement,
        IReadOnlyList<int>? placementWeights = null,
        int organizationPercent = 50,
        int playerCount = DefaultPlayerCount)
    {
        if (grossEventRevenue < 0 || placement < 1 || placement > 32 || playerCount < 1 || organizationPercent is < 0 or > 100)
            return null;

        var weights = NormalizePlacementWeights(placementWeights);
        var placementBasisPoints = weights[placement - 1];
        var pool = (long)Math.Floor((decimal)grossEventRevenue * placementBasisPoints / GrossBasisPoints);
        var organization = (long)Math.Floor((decimal)pool * organizationPercent / 100);
        var players = pool - organization;
        var shares = SplitEqually(players, playerCount);
        return new(placement, placementBasisPoints, grossEventRevenue, pool, organization, players, shares);
    }

    internal static long[] SplitEqually(long amount, int count)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (count < 1) throw new ArgumentOutOfRangeException(nameof(count));
        var each = amount / count;
        var remainder = amount % count;
        return Enumerable.Range(0, count).Select(i => each + (i < remainder ? 1 : 0)).ToArray();
    }

    internal static (int Placement, bool ConservativeFallback) ResolvePlacement(
        int? finalListIndex,
        int? historyPlace,
        bool registered)
    {
        if (finalListIndex is >= 0 and < 32) return (finalListIndex.Value + 1, false);
        if (historyPlace is >= 1 and <= 32) return (historyPlace.Value, false);
        return registered ? (32, true) : (0, false);
    }

    internal static long PlayerShareForMonth(
        long playerPool,
        long organizationTotal,
        long organizationPaidBefore,
        long organizationPaidThisMonth)
    {
        if (playerPool <= 0 || organizationTotal <= 0 || organizationPaidThisMonth <= 0) return 0;
        var before = Math.Clamp(organizationPaidBefore, 0, organizationTotal);
        var after = Math.Clamp(before + organizationPaidThisMonth, 0, organizationTotal);
        var playerBefore = (long)Math.Floor((decimal)playerPool * before / organizationTotal);
        var playerAfter = (long)Math.Floor((decimal)playerPool * after / organizationTotal);
        return Math.Max(0, playerAfter - playerBefore);
    }
}

internal sealed record TravelEstimate(long Flights, long Hotel);
internal sealed record TravelCoverage(int FlightsPercent, int HotelPercent);

internal static class TravelCostCalculator
{
    internal static TravelEstimate Estimate(
        long nativeFlights,
        long nativeHotel,
        int rosterPlayers,
        int additionalTravelers,
        int hotelRoomCapacity,
        int flightsCoveragePercent,
        int hotelCoveragePercent,
        bool enabled)
    {
        if (nativeFlights < 0 || nativeHotel < 0) throw new ArgumentOutOfRangeException("Native travel costs cannot be negative.");
        if (!enabled) return new(nativeFlights, nativeHotel);
        if (rosterPlayers < 1 || additionalTravelers < 0 || hotelRoomCapacity < 1)
            throw new ArgumentOutOfRangeException("Travel party settings are outside their supported range.");
        if (flightsCoveragePercent is < 0 or > 100 || hotelCoveragePercent is < 0 or > 100)
            throw new ArgumentOutOfRangeException("Organizer coverage must be between 0 and 100 percent.");

        var party = rosterPlayers + additionalTravelers;
        var nativeRooms = DivideRoundUp(rosterPlayers, hotelRoomCapacity);
        var partyRooms = DivideRoundUp(party, hotelRoomCapacity);
        var flights = ScaleAndCover(nativeFlights, party, rosterPlayers, flightsCoveragePercent);
        var hotel = ScaleAndCover(nativeHotel, partyRooms, nativeRooms, hotelCoveragePercent);
        return new(flights, hotel);
    }

    internal static long ScaleAndCover(long amount, int numerator, int denominator, int coveragePercent)
    {
        if (amount <= 0 || numerator <= 0 || denominator <= 0 || coveragePercent is < 0 or > 100) return 0;
        var covered = (decimal)amount * numerator * (100 - coveragePercent) / denominator / 100;
        return (long)Math.Round(covered, MidpointRounding.AwayFromZero);
    }

    private static int DivideRoundUp(int value, int divisor) => (value + divisor - 1) / divisor;
}
