namespace DualRoster;

internal static class LanTravelEstimator
{
    internal static LanTravelEstimate Estimate(LanTravelEstimateRequest request)
    {
        Validate(request);
        var profile = request.Profile;
        var travelers = request.RosterPlayers + request.AdditionalTravelers;
        var nativeRooms = DivideRoundUp(request.RosterPlayers, request.HotelRoomCapacity);
        var partyRooms = profile.HotelRooms > 0 ? profile.HotelRooms : DivideRoundUp(travelers, request.HotelRoomCapacity);
        var partyFlights = TravelCostCalculator.ScaleAndCover(request.NativeFlightQuote, travelers, request.RosterPlayers, 0);
        var partyHotel = TravelCostCalculator.ScaleAndCover(request.NativeHotelQuote, partyRooms, nativeRooms, 0);
        var start = request.EventStart.Date;
        var end = request.EventEnd.Date;
        var visa = ScalePerTraveler(profile.VisaEstimatePerTraveler, travelers);
        var other = ScalePerTraveler(profile.OtherEstimatePerTraveler, travelers);

        var advance = Scenario(
            request, partyFlights, partyHotel, visa, other,
            profile.AdvanceDiscountPercent, profile.AdvanceHotelDiscountPercent,
            start.AddDays(-profile.AdvanceBookingLeadDays));
        var baseEstimate = Scenario(
            request, partyFlights, partyHotel, visa, other,
            discountPercent: 0, hotelDiscountPercent: 0,
            start.AddDays(-profile.BaseBookingLeadDays));

        return new LanTravelEstimate(
            request.TournamentId,
            request.TournamentName,
            request.OrganizerName,
            profile,
            advance,
            baseEstimate,
            TimingIsSimulated: true,
            Caveats: new[]
            {
                "Flight and hotel prices are estimates derived from the native game quote.",
                "Advance savings, visa and other extras, and payment dates are model inputs, not published organizer terms.",
                profile.SourceEvidence
            });
    }

    private static LanTravelScenarioEstimate Scenario(
        LanTravelEstimateRequest request,
        long partyFlights,
        long partyHotel,
        long visa,
        long other,
        int discountPercent,
        int hotelDiscountPercent,
        DateTime bookingDate)
    {
        var profile = request.Profile;
        var flights = ApplyDiscount(partyFlights, discountPercent);
        var hotel = ApplyDiscount(partyHotel, hotelDiscountPercent);
        var flightRefund = ApplyPercent(flights, profile.FlightReimbursementPercent);
        var hotelProvided = ApplyPercent(hotel, profile.HotelProvidedPercent);
        var grossValue = (decimal)flights + hotel;
        var netValue = grossValue + visa + other - flightRefund - hotelProvided;
        if (grossValue > long.MaxValue || netValue > long.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(request), "The estimate exceeds the supported amount range.");
        var grossTravel = (long)grossValue;
        var net = (long)Math.Max(0, netValue);
        var start = request.EventStart.Date;
        var end = request.EventEnd.Date;
        return new LanTravelScenarioEstimate(
            flights,
            hotel,
            visa,
            other,
            flightRefund,
            hotelProvided,
            grossTravel,
            net,
            bookingDate,
            bookingDate,
            start.AddDays(-profile.VisaDueDaysBeforeEvent),
            start.AddDays(-profile.OtherDueDaysBeforeEvent),
            end.AddDays(profile.ReimbursementDelayDays));
    }

    private static long ApplyDiscount(long amount, int discountPercent) =>
        (long)Math.Round((decimal)amount * (100 - discountPercent) / 100, MidpointRounding.AwayFromZero);

    private static long ApplyPercent(long amount, int percentage) =>
        (long)Math.Round((decimal)amount * percentage / 100, MidpointRounding.AwayFromZero);

    private static int DivideRoundUp(int value, int divisor) => (value + divisor - 1) / divisor;

    private static long ScalePerTraveler(long amount, int travelers)
    {
        var scaled = (decimal)amount * travelers;
        if (scaled > long.MaxValue) throw new ArgumentOutOfRangeException(nameof(amount));
        return (long)Math.Round(scaled, MidpointRounding.AwayFromZero);
    }

    private static void Validate(LanTravelEstimateRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.TournamentId) || string.IsNullOrWhiteSpace(request.TournamentName))
            throw new ArgumentException("Tournament identity is required.", nameof(request));
        if (request.EventEnd.Date < request.EventStart.Date)
            throw new ArgumentOutOfRangeException(nameof(request), "Tournament end date cannot precede its start date.");
        if (request.NativeFlightQuote < 0) throw new ArgumentOutOfRangeException(nameof(request.NativeFlightQuote));
        if (request.NativeHotelQuote < 0) throw new ArgumentOutOfRangeException(nameof(request.NativeHotelQuote));
        request.Profile.Validate();
    }
}
