#if DUALROSTER_TESTING
namespace DualRoster.Circuit;

internal static class CircuitRuntimeChecks
{
    internal static void Run()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Circuit runtime checks require the marked test-save copy.");
        var asOf = new DateTime(2028, 3, 31);
        var savedSeason = AnnualCircuitIncentive.BuildSeason(2027, asOf);
        Check(savedSeason.CompletedEventCount > 0, "saved 2027 Circuit event data was loaded");
        Check(savedSeason.Standings.Any(row => row.ViewershipPoints > 0),
            "completed 2027 matches contribute their persisted in-game audience values");

        var club = GlobalValues.DataTeam ?? throw new InvalidOperationException("The test copy has no user club.");
        var clubId = AnnualCircuitIncentive.ClubId(club);
        var ledger = DataFinances.Club ?? throw new InvalidOperationException("The test copy has no club ledger.");
        if (AnnualCircuitIncentive.PaidAmount(2027, ledger) != 0)
            throw new InvalidOperationException("Use a fresh isolated test copy without a 2027 Circuit receipt.");

        var opposingId = clubId + "-circuit-check-opponent";
        var syntheticSeason = CircuitIncentivePolicy.Build(2027,
            new[] { new CircuitClub(clubId, club.Name ?? clubId), new CircuitClub(opposingId, "Circuit check opponent") },
            new[] { new CircuitEvent(2027, "circuit-runtime-check", 12, new[]
            {
                new CircuitClubEventResult(clubId, true, true, 1000),
                new CircuitClubEventResult(opposingId, true, true, 900)
            }) }, allocation: 777);
        var expected = syntheticSeason.Standings.Single(row => row.ClubId == clubId);
        var beforeCount = ledger.Transactions?.Count ?? 0;
        var posted = AnnualCircuitIncentive.TryPostReward(asOf, syntheticSeason, clubId, ledger);
        var firstAmount = AnnualCircuitIncentive.PaidAmount(2027, ledger);
        var firstCount = ledger.Transactions?.Count ?? 0;
        Check(posted && firstAmount == expected.Payout && firstCount == beforeCount + 1,
            "native Year Organization Bonus posts the calculated award once to the club ledger");

        var repeated = AnnualCircuitIncentive.TryPostReward(asOf, syntheticSeason, clubId, ledger);
        Check(!repeated && AnnualCircuitIncentive.PaidAmount(2027, ledger) == firstAmount &&
            (ledger.Transactions?.Count ?? 0) == firstCount,
            "a repeated close call in the same process, without a reload, cannot add a second native award");
        Plugin.Logger.LogInfo("CIRCUIT RUNTIME CHECKS PASSED");
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Circuit check failed: " + label);
        Plugin.Logger.LogInfo("PASS Circuit: " + label);
    }
}
#endif
