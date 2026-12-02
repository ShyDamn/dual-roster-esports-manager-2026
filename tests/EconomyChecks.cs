using DualRoster;

static void Equal<T>(T expected, T actual, string label)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{label}: expected {expected}, got {actual}");
    Console.WriteLine($"PASS {label}");
}

Equal(4500, MajorRoyaltyCalculator.DefaultPlacementBasisPoints.Sum(), "published placement weights total 45 percent");
var first = MajorRoyaltyCalculator.Calculate(30_000_000, 1)!;
Equal(855_000L, first.TeamPool, "first place receives its 2.85 percent event-wide team pool");
Equal(427_500L, first.OrganizationRevenue, "organization receives half of first-place pool");
Equal(427_500L, first.PlayerPool, "players receive the other half of first-place pool");
Equal(427_500L, first.PlayerShares.Sum(), "five autograph allocations reconcile to player pool");
Equal(85_500L, first.PlayerShares[0], "each player receives an equal share");
var last = MajorRoyaltyCalculator.Calculate(30_000_000, 32)!;
Equal(216_000L, last.TeamPool, "32nd place uses the published 0.72 percent rate");
Equal(108_000L, last.OrganizationRevenue, "32nd place organization share is half the team pool");
Equal(4_500, MajorRoyaltyCalculator.NormalizePlacementWeights(new[] { 1, 2 }) .Sum(), "invalid schedule falls back to normalized published weights");
Equal(10L, MajorRoyaltyCalculator.SplitEqually(10, 3).Sum(), "equal player split preserves remainder");
Equal(4L, MajorRoyaltyCalculator.SplitEqually(10, 3)[0], "first player receives one-unit remainder");
Equal((1, false), MajorRoyaltyCalculator.ResolvePlacement(0, 0, true), "finalist rank comes from the ordered native final list");
Equal((17, false), MajorRoyaltyCalculator.ResolvePlacement(null, 17, true), "valid native history rank is retained");
Equal((32, true), MajorRoyaltyCalculator.ResolvePlacement(null, 0, true), "unranked registered team receives conservative bottom-place allocation");
Equal((0, false), MajorRoyaltyCalculator.ResolvePlacement(null, null, false), "nonparticipant is not assigned a royalty place");
var monthlyOne = MajorRoyaltyCalculator.PlayerShareForMonth(101, 100, 0, 50);
var monthlyTwo = MajorRoyaltyCalculator.PlayerShareForMonth(101, 100, 50, 50);
Equal(50L, monthlyOne, "first displayed month allocates a proportional autograph half");
Equal(51L, monthlyTwo, "final displayed month receives the rounding remainder");
Equal(201L, (50 + monthlyOne) + (50 + monthlyTwo), "monthly organization and autograph rows reconcile to lifetime royalties");
Equal(100L, MajorRoyaltyCalculator.SplitEqually(monthlyOne, 5).Sum() + 50L,
    "native monthly sticker rows preserve the combined organization and player denominator");
Equal(101L, MajorRoyaltyCalculator.SplitEqually(monthlyTwo, 5).Sum() + 50L,
    "native monthly sticker rows include the final rounding remainder");

var travel = TravelCostCalculator.Estimate(10_000, 10_000, 5, 3, 2, 50, 50, true);
Equal(8_000L, travel.Flights, "flight cost includes support party and 50 percent organizer coverage");
Equal(6_667L, travel.Hotel, "hotel cost uses twin rooms and 50 percent organizer coverage");
var legacy = TravelCostCalculator.Estimate(10_000, 10_000, 5, 3, 2, 50, 50, false);
Equal(10_000L, legacy.Flights, "disabled travel policy preserves native flight expense");
Equal(10_000L, legacy.Hotel, "disabled travel policy preserves native hotel expense");

Console.WriteLine("ECONOMY CHECKS PASSED");
