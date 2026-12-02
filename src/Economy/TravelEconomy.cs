namespace DualRoster;

internal static class TravelEconomy
{
    internal static int AdjustNativeExpense(DataTournament? tournament, DataTeam? team, FinanceType type, int nativeAmount)
    {
        if (tournament == null || team == null || !tournament.IsLan || nativeAmount <= 0
            || type is not (FinanceType.TICKETS or FinanceType.HOTEL)) return nativeAmount;

        var options = EconomySettings.Current.Travel;
        if (!options.Enabled) return nativeAmount;
        var coverage = CoverageFor(tournament, options);
        var estimate = type == FinanceType.TICKETS
            ? TravelCostCalculator.Estimate(nativeAmount, 0, options.RosterPlayers, options.AdditionalTravelers,
                options.HotelRoomCapacity, coverage.FlightsPercent, coverage.HotelPercent, true).Flights
            : TravelCostCalculator.Estimate(0, nativeAmount, options.RosterPlayers, options.AdditionalTravelers,
                options.HotelRoomCapacity, coverage.FlightsPercent, coverage.HotelPercent, true).Hotel;
        return (int)Math.Clamp(estimate, 0, int.MaxValue);
    }

    // Forecasts price the base native economy/four-star choices, unless the settings
    // file explicitly requests premium travel. Existing roster charges are excluded.
    internal static (long Flights, long Hotel) EstimateNativeTravelCosts(DataTournament tournament, DataTeam team)
    {
        if (tournament == null || team == null || !tournament.IsLan || !Rules.IsPlayerTeam(team)
            || !Rules.Registered(tournament, team) || tournament.State == TournamentState.Finished)
            return (0, 0);

        var options = EconomySettings.Current.Travel;
        var engine = FinancesEventEngine.Instance;
        if (engine == null) return (0, 0);

        var ledger = DataFinances.LedgerOfUserSquad(team);
        var wallet = team.IsAcademy ? "academy" : "main";
        var flightsPaid = HasLinkedExpense(ledger, wallet, tournament, FinanceType.TICKETS);
        var hotelPaid = HasLinkedExpense(ledger, wallet, tournament, FinanceType.HOTEL);

        // The game's native flags describe the whole event, so use them only when the
        // exact roster transaction is unavailable (for example, an older save journal).
        if (!flightsPaid && tournament.IsHaveTickets) flightsPaid = true;
        if (!hotelPaid && tournament.IsHaveReservation) hotelPaid = true;

        var nativeFlights = options.ForecastBusinessClass ? engine._businessTicketsPrice : engine._firstTicketsPrice;
        var nativeHotel = options.ForecastFiveStarHotel ? engine._fiveHotelPrice : engine._fourHotelPrice;
        var coverage = CoverageFor(tournament, options);
        var estimate = TravelCostCalculator.Estimate(nativeFlights, nativeHotel, options.RosterPlayers,
            options.AdditionalTravelers, options.HotelRoomCapacity, coverage.FlightsPercent,
            coverage.HotelPercent, options.Enabled);
        return (flightsPaid ? 0 : estimate.Flights, hotelPaid ? 0 : estimate.Hotel);
    }

    private static bool HasLinkedExpense(BudgetLedger? ledger, string wallet, DataTournament tournament, FinanceType type)
    {
        var transactions = ledger?.Transactions;
        if (transactions == null) return false;
        for (var i = 0; i < transactions.Count; i++)
        {
            var transaction = transactions[i];
            if (transaction.TypeTransaction != type) continue;
            if (FinanceJournal.Lookup(wallet, transaction)?.Id == tournament.Id) return true;
        }
        return false;
    }

    private static TravelCoverage CoverageFor(DataTournament tournament, TravelExpenseOptions options) =>
        options.OrganizerCoverageByTier.TryGetValue(tournament.Tier.ToString(), out var coverage)
            ? coverage : new TravelCoverage(0, 0);
}
