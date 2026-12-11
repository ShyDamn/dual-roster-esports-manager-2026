using DualRoster.TournamentFormats;

namespace DualRoster;

internal static class TravelEconomy
{
    internal static int AdjustNativeExpense(DataTournament? tournament, DataTeam? team, FinanceType type, int nativeAmount,
        LanTravelProfile? profile = null)
    {
        if (tournament == null || team == null || !tournament.IsLan || nativeAmount >= 0
            || type is not (FinanceType.TICKETS or FinanceType.HOTEL)) return nativeAmount;

        var options = EconomySettings.Current.Travel;
        if (profile == null && !options.Enabled) return nativeAmount;
        var coverage = profile == null ? CoverageFor(tournament, options) : new TravelCoverage(0, 0);
        var roster = profile?.RosterPlayersCovered ?? options.RosterPlayers;
        var support = profile?.SupportTravelersCovered ?? options.AdditionalTravelers;
        var rooms = profile?.HotelRoomCapacity ?? options.HotelRoomCapacity;
        var baseQuote = -(long)nativeAmount;
        var estimate = type == FinanceType.TICKETS
            ? TravelCostCalculator.Estimate(baseQuote, 0, roster, support, rooms, coverage.FlightsPercent, coverage.HotelPercent, true).Flights
            : TravelCostCalculator.Estimate(0, baseQuote, roster, support, rooms, coverage.FlightsPercent, coverage.HotelPercent, true).Hotel;
        return -(int)Math.Clamp(estimate, 0, int.MaxValue);
    }

    // Forecasts price the base native economy/four-star choices, unless the settings
    // file explicitly requests premium travel. Existing roster charges are excluded.
    internal static (long Flights, long Hotel) EstimateNativeTravelCosts(DataTournament tournament, DataTeam team)
    {
        if (tournament == null || team == null || !tournament.IsLan || !Rules.IsPlayerTeam(team)
            || !Rules.Registered(tournament, team) || tournament.State == TournamentState.Finished ||
            !EplPlayoffTravel.AllowsBooking(tournament, team))
            return (0, 0);

        var options = EconomySettings.Current.Travel;
        var engine = FinancesEventEngine.Instance;
        if (engine == null) return (0, 0);

        var flightsPaid = HasLinkedBooking(team, tournament, FinanceType.TICKETS);
        var hotelPaid = HasLinkedBooking(team, tournament, FinanceType.HOTEL);

        // The game's native flags describe the whole event, so use them only when the
        // exact roster transaction is unavailable (for example, an older save journal).
        if (!EplPlayoffTravel.AppliesTo(tournament))
        {
            flightsPaid |= tournament.IsHaveTickets;
            hotelPaid |= tournament.IsHaveReservation;
        }

        var nativeFlights = options.ForecastBusinessClass ? engine._businessTicketsPrice : engine._firstTicketsPrice;
        var nativeHotel = options.ForecastFiveStarHotel ? engine._fiveHotelPrice : engine._fourHotelPrice;
        var coverage = CoverageFor(tournament, options);
        var estimate = TravelCostCalculator.Estimate(nativeFlights, nativeHotel, options.RosterPlayers,
            options.AdditionalTravelers, options.HotelRoomCapacity, coverage.FlightsPercent,
            coverage.HotelPercent, options.Enabled);
        var standard = StandardQuote(tournament, team);
        var flights = !options.ForecastBusinessClass && standard != null
            ? StandardTravelQuote.NativePrice(standard.Flights, nativeFlights, false) : estimate.Flights;
        var hotel = !options.ForecastFiveStarHotel && standard != null
            ? StandardTravelQuote.NativePrice(standard.Hotel, nativeHotel, false) : estimate.Hotel;
        return (flightsPaid ? 0 : flights, hotelPaid ? 0 : hotel);
    }

    internal static TravelEstimate? StandardQuote(DataTournament? tournament, DataTeam team)
    {
        if (tournament == null || !tournament.IsLan || tournament.State == TournamentState.Finished ||
            string.IsNullOrWhiteSpace(team.Country) || string.IsNullOrWhiteSpace(tournament.Country)) return null;
        var options = EconomySettings.Current.Travel;
        if (!options.Enabled || LanTravelProfileStore.Assignment(tournament.Id) != null) return null;
        var start = EplPlayoffTravel.FirstMatchDay(tournament) ?? new DateTime(tournament.DateStart.Ticks).Date;
        var end = new DateTime(tournament.DateEnd.Ticks).Date;
        if (start == DateTime.MinValue || end < start) return null;
        var nights = Math.Min(31, (end - start).Days + 1);
        return StandardTravelQuote.Estimate(team.Country, tournament.Country, tournament.City, nights,
            options.RosterPlayers + options.AdditionalTravelers, options.HotelRoomCapacity, CoverageFor(tournament, options));
    }

    internal static bool HasLinkedBooking(DataTeam team, DataTournament tournament, FinanceType type)
    {
        var transactions = DataFinances.LedgerOfUserSquad(team)?.Transactions;
        if (transactions == null) return false;
        var wallet = team.IsAcademy ? "academy" : "main";
        var marker = EplPlayoffTravel.ReceiptMarker(tournament);
        for (var i = 0; i < transactions.Count; i++)
        {
            var transaction = transactions[i];
            if (transaction.TypeTransaction != type || transaction.Amount > 0) continue;
            if (marker != null && transaction.Description?.EndsWith(marker, StringComparison.Ordinal) == true) return true;
            if (FinanceJournal.Lookup(wallet, transaction)?.Id == tournament.Id) return true;
        }
        return false;
    }

    internal static void BookStandard(FinancesEventEngine engine, DataTournament? tournament, DataTeam team,
        FinanceType type, bool automaticBooking, Action book)
    {
        var quote = StandardQuote(tournament, team);
        if (quote == null) { book(); return; }

        // Temporarily replace the exact field native code uses for both the email and debit.
        var flight = type == FinanceType.TICKETS;
        var original = flight ? engine._firstTicketsPrice : engine._fourHotelPrice;
        var price = StandardTravelQuote.NativePrice(flight ? quote.Flights : quote.Hotel, original, automaticBooking);
        if (flight) engine._firstTicketsPrice = price;
        else engine._fourHotelPrice = price;
        try { book(); }
        finally
        {
            if (flight) engine._firstTicketsPrice = original;
            else engine._fourHotelPrice = original;
        }
    }

    private static TravelCoverage CoverageFor(DataTournament tournament, TravelExpenseOptions options) =>
        options.OrganizerCoverageByTier.TryGetValue(tournament.Tier.ToString(), out var coverage)
            ? coverage : new TravelCoverage(0, 0);
}
