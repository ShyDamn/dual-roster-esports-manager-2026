namespace DualRoster;

internal sealed record LanTravelProfile(
    string Id,
    string DisplayName,
    int RosterPlayersCovered,
    int SupportTravelersCovered,
    int HotelRooms,
    int HotelRoomCapacity,
    int FlightReimbursementPercent,
    int HotelProvidedPercent,
    int AdvanceDiscountPercent,
    int AdvanceHotelDiscountPercent,
    long VisaEstimatePerTraveler,
    long OtherEstimatePerTraveler,
    int AdvanceBookingLeadDays,
    int BaseBookingLeadDays,
    int VisaDueDaysBeforeEvent,
    int OtherDueDaysBeforeEvent,
    int ReimbursementDelayDays,
    string[] ExactTournamentIds,
    string[] ExactTournamentNames,
    string[] ExactOrganizerNames,
    string SourceDocumentTitle,
    string SourceUrl,
    string SourceEvidence,
    string SourceEvidenceRussian,
    string FlightClassNote,
    string FlightClassNoteRussian,
    bool HasApproximateValues)
{
    internal int DefaultTravelParty => RosterPlayersCovered + SupportTravelersCovered;

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || Id.Length > 64)
            throw new ArgumentException("Profile ID must contain 1 to 64 characters.", nameof(Id));
        if (string.IsNullOrWhiteSpace(DisplayName) || DisplayName.Length > 120)
            throw new ArgumentException("Profile name must contain 1 to 120 characters.", nameof(DisplayName));
        if (RosterPlayersCovered is < 1 or > 25 || SupportTravelersCovered is < 0 or > 25
            || HotelRooms is < 0 or > 25 || HotelRoomCapacity is < 1 or > 8)
            throw new ArgumentOutOfRangeException(nameof(RosterPlayersCovered), "Travel party settings are outside their supported range.");
        ValidatePercent(FlightReimbursementPercent, nameof(FlightReimbursementPercent));
        ValidatePercent(HotelProvidedPercent, nameof(HotelProvidedPercent));
        ValidatePercent(AdvanceDiscountPercent, nameof(AdvanceDiscountPercent));
        ValidatePercent(AdvanceHotelDiscountPercent, nameof(AdvanceHotelDiscountPercent));
        var maxPerTraveler = int.MaxValue / 50;
        if (VisaEstimatePerTraveler < 0 || VisaEstimatePerTraveler > maxPerTraveler
            || OtherEstimatePerTraveler < 0 || OtherEstimatePerTraveler > maxPerTraveler)
            throw new ArgumentOutOfRangeException(nameof(VisaEstimatePerTraveler), "Travel extras must fit a native finance transaction for up to fifty travelers.");
        if (AdvanceBookingLeadDays is < 0 or > 365 || BaseBookingLeadDays is < 0 or > 365
            || AdvanceBookingLeadDays < BaseBookingLeadDays
            || VisaDueDaysBeforeEvent is < 0 or > 365 || OtherDueDaysBeforeEvent is < 0 or > 365
            || ReimbursementDelayDays is < 0 or > 365)
            throw new ArgumentOutOfRangeException(nameof(AdvanceBookingLeadDays), "Travel dates are outside their supported range.");
        if (ExactTournamentIds == null || ExactTournamentNames == null || ExactOrganizerNames == null)
            throw new ArgumentException("Exact-match profile aliases cannot be null.");
        if (SourceUrl == null || SourceUrl.Length > 512)
            throw new ArgumentException("Source URL is too long.", nameof(SourceUrl));
        if (SourceUrl.Length > 0 && (!Uri.TryCreate(SourceUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || !string.Equals(uri.Host, "assets.blast.tv", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Only the official BLAST assets host is allowed as a source link.", nameof(SourceUrl));
    }

    private static void ValidatePercent(int value, string name)
    {
        if (value is < 0 or > 100) throw new ArgumentOutOfRangeException(name, "Percentages must be between zero and one hundred.");
    }
}

internal static class LanTravelProfileCatalog
{
    internal const string LegacyProfileId = "legacy";
    private const string BlastHandbookUrl = "https://assets.blast.tv/rulebook/FFP_and_Organisation_Handbook_2026.pdf";

    internal static LanTravelProfile BlastPremier2026 { get; } = new(
        Id: "blast-premier-2026",
        DisplayName: "BLAST Premier 2026",
        RosterPlayersCovered: 5,
        SupportTravelersCovered: 3,
        HotelRooms: 4,
        HotelRoomCapacity: 2,
        FlightReimbursementPercent: 100,
        HotelProvidedPercent: 100,
        AdvanceDiscountPercent: 10,
        AdvanceHotelDiscountPercent: 5,
        VisaEstimatePerTraveler: 0,
        OtherEstimatePerTraveler: 0,
        AdvanceBookingLeadDays: 60,
        BaseBookingLeadDays: 14,
        VisaDueDaysBeforeEvent: 30,
        OtherDueDaysBeforeEvent: 7,
        ReimbursementDelayDays: 0,
        ExactTournamentIds: Array.Empty<string>(),
        ExactTournamentNames: new[] { "BLAST Premier Bounty", "BLAST Premier Open", "BLAST Premier Rivals" },
        ExactOrganizerNames: new[] { "BLAST Premier" },
        SourceDocumentTitle: "FFP & Organisation Handbook 2026 (WIP)",
        SourceUrl: BlastHandbookUrl,
        SourceEvidence: "Clause 24.1 specifies reimbursement of travel excluding visas for five roster players, one coach and two support staff; four twin rooms are provided. The handbook gives no monetary caps or payment dates.",
        SourceEvidenceRussian: "Пункт 24.1 предусматривает возмещение дороги, кроме виз, для 5 игроков, тренера и двух сотрудников; предоставляются 4 двухместных номера. Числовых лимитов и сроков платежей нет.",
        FlightClassNote: "The handbook specifies economy plus for flights over four hours and economy below four hours. Route duration is unavailable here, so the native game quote is used as an estimate.",
        FlightClassNoteRussian: "В документе указаны economy plus для перелётов дольше 4 часов и economy для более коротких. Длительность маршрута неизвестна, поэтому используется игровая цена-оценка.",
        HasApproximateValues: true);

    internal static IReadOnlyList<LanTravelProfile> BuiltIns { get; } = new[] { BlastPremier2026 };

    internal static bool HasTrustedSource(LanTravelProfile profile) =>
        profile.Id == BlastPremier2026.Id && profile.SourceUrl == BlastPremier2026.SourceUrl;
}

internal static class LanTravelProfileResolver
{
    internal static LanTravelProfile? ResolveExact(
        LanTravelProfile profile,
        string? tournamentId,
        string? tournamentName,
        string? organizerName)
    {
        profile.Validate();
        if (Matches(profile.ExactTournamentIds, tournamentId, StringComparison.OrdinalIgnoreCase)
            || Matches(profile.ExactTournamentNames, tournamentName, StringComparison.OrdinalIgnoreCase)
            || Matches(profile.ExactOrganizerNames, organizerName, StringComparison.OrdinalIgnoreCase)) return profile;
        return null;
    }

    internal static LanTravelProfile? ResolveSelected(string? profileId, IEnumerable<LanTravelProfile> profiles)
    {
        if (string.IsNullOrWhiteSpace(profileId)
            || string.Equals(profileId, LanTravelProfileCatalog.LegacyProfileId, StringComparison.OrdinalIgnoreCase)) return null;

        foreach (var profile in profiles)
        {
            if (!string.Equals(profile.Id, profileId.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            profile.Validate();
            return profile;
        }
        return null;
    }

    private static bool Matches(IEnumerable<string> values, string? candidate, StringComparison comparison)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return false;
        var exact = candidate.Trim();
        return values.Any(value => !string.IsNullOrWhiteSpace(value)
            && string.Equals(value.Trim(), exact, comparison));
    }
}

internal sealed record LanTravelEstimateRequest(
    string TournamentId,
    string TournamentName,
    string OrganizerName,
    DateTime EventStart,
    DateTime EventEnd,
    long NativeFlightQuote,
    long NativeHotelQuote,
    LanTravelProfile Profile,
    int RosterPlayers,
    int AdditionalTravelers,
    int HotelRoomCapacity);

internal sealed record LanTravelScenarioEstimate(
    long Flights,
    long Hotel,
    long Visa,
    long Other,
    long FlightReimbursement,
    long HotelProvidedValue,
    long GrossTravel,
    long NetCost,
    DateTime FlightsDueDate,
    DateTime HotelDueDate,
    DateTime VisaDueDate,
    DateTime OtherDueDate,
    DateTime ReimbursementDueDate);

internal enum LanTravelForecastKind
{
    Flights,
    Hotel,
    Visa,
    Other,
    FlightReimbursement,
    HotelProvided
}

internal sealed record LanTravelForecastInput(DateTime DueDate, long Amount, LanTravelForecastKind Kind);

internal sealed record LanTravelEstimate(
    string TournamentId,
    string TournamentName,
    string OrganizerName,
    LanTravelProfile Profile,
    LanTravelScenarioEstimate Advance,
    LanTravelScenarioEstimate Base,
    bool TimingIsSimulated,
    IReadOnlyList<string> Caveats)
{
    internal IEnumerable<LanTravelForecastInput> ForecastInputs(bool useAdvanceEstimate)
    {
        var scenario = useAdvanceEstimate ? Advance : Base;
        if (scenario.Flights != 0) yield return new(scenario.FlightsDueDate, -scenario.Flights, LanTravelForecastKind.Flights);
        if (scenario.Hotel != 0) yield return new(scenario.HotelDueDate, -scenario.Hotel, LanTravelForecastKind.Hotel);
        if (scenario.Visa != 0) yield return new(scenario.VisaDueDate, -scenario.Visa, LanTravelForecastKind.Visa);
        if (scenario.Other != 0) yield return new(scenario.OtherDueDate, -scenario.Other, LanTravelForecastKind.Other);
        if (scenario.FlightReimbursement != 0)
            yield return new(scenario.ReimbursementDueDate, scenario.FlightReimbursement, LanTravelForecastKind.FlightReimbursement);
        if (scenario.HotelProvidedValue != 0)
            yield return new(scenario.ReimbursementDueDate, scenario.HotelProvidedValue, LanTravelForecastKind.HotelProvided);
    }
}
