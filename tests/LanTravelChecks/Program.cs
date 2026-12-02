using DualRoster;

static void Equal<T>(T expected, T actual, string label)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"{label}: expected {expected}, got {actual}");
    Console.WriteLine($"PASS {label}");
}

static void True(bool actual, string label)
{
    if (!actual) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS {label}");
}

var blast = LanTravelProfileCatalog.BlastPremier2026;
Equal(5, blast.RosterPlayersCovered, "BLAST profile covers the five-player roster");
Equal(3, blast.SupportTravelersCovered, "BLAST profile covers the coach and two support staff");
Equal(4, blast.HotelRooms, "BLAST profile models four twin rooms");
Equal(100, blast.FlightReimbursementPercent, "BLAST travel reimbursement is fully covered in the estimate");
Equal(100, blast.HotelProvidedPercent, "BLAST hotel is modelled as provided in kind");
True(blast.SourceUrl.Contains("FFP_and_Organisation_Handbook_2026.pdf", StringComparison.Ordinal), "BLAST profile carries its rulebook source");
True(blast.HasApproximateValues, "BLAST profile identifies modelled prices and payment dates as approximate");
try
{
    (blast with { SourceUrl = "javascript:alert(1)" }).Validate();
    throw new InvalidOperationException("Untrusted profile source URLs must be rejected.");
}
catch (ArgumentException)
{
    Console.WriteLine("PASS source links reject non-HTTPS or untrusted hosts");
}

var exactLeague = LanTravelProfileResolver.ResolveExact(
    blast, "fictional-123", "Bounty Finals", "BLAST Premier");
True(exactLeague != null, "official organizer text can match exactly");
var exactEvent = LanTravelProfileResolver.ResolveExact(
    blast, "fictional-123", "BLAST Premier Bounty", "Unknown League");
True(exactEvent != null, "known event text can match exactly");
var fuzzy = LanTravelProfileResolver.ResolveExact(
    blast, "other", "BLAST Premier Bounty 2026", "Unrelated League with BLAST Premier in the name");
Equal<LanTravelProfile?>(null, fuzzy, "unknown aliases do not fuzzy-match a profile");
True(LanTravelProfileMutationPolicy.CanChangeAssignment(null, "regional", false, false),
    "profile can be configured before a finance marker exists");
True(!LanTravelProfileMutationPolicy.CanChangeAssignment("blast", "regional", true, false),
    "profile changes lock after a native booking or debit");
True(LanTravelProfileMutationPolicy.CanChangeAssignment("blast", "blast", true, false),
    "the selected profile remains readable after booking");
True(LanTravelProfileMutationPolicy.CanChangeAssignment(null, "blast", true, true),
    "an automatic profile can be attached to its own already marked booking");
True(!LanTravelProfileMutationPolicy.CanEditTerms(true), "profile terms lock after a financial marker");
True(LanTravelProfileMutationPolicy.CanEditTerms(false), "profile terms remain editable before booking");

var custom = blast with
{
    Id = "regional-league",
    DisplayName = "Regional League",
    FlightReimbursementPercent = 25,
    HotelProvidedPercent = 50,
    AdvanceDiscountPercent = 10,
    VisaEstimatePerTraveler = 200,
    OtherEstimatePerTraveler = 50,
    ReimbursementDelayDays = 14
};
var request = new LanTravelEstimateRequest(
    "event-1", "Regional LAN", "Regional League",
    new DateTime(2026, 10, 15), new DateTime(2026, 10, 18),
    NativeFlightQuote: 10_000, NativeHotelQuote: 10_000,
    custom, RosterPlayers: 5, AdditionalTravelers: 3, HotelRoomCapacity: 2);
var estimate = LanTravelEstimator.Estimate(request);
Equal(16_000L, estimate.Base.Flights, "base flight estimate scales from five to eight travelers");
Equal(14_400L, estimate.Advance.Flights, "advance flights apply the approximate ten percent saving");
Equal(13_333L, estimate.Base.Hotel, "base hotel estimate scales to four twin rooms");
Equal(6_667L, estimate.Base.HotelProvidedValue, "provided hotel value is kept separate from cash reimbursement");
Equal(4_000L, estimate.Base.FlightReimbursement, "flight reimbursement is applied to estimated base airfare");
Equal(2_000L, estimate.Base.Visa + estimate.Base.Other, "visa and other estimates remain out-of-pocket");
Equal(12_666L, estimate.Advance.Hotel, "advance hotel amount uses its modelled discount");
Equal(new DateTime(2026, 8, 16), estimate.Advance.FlightsDueDate, "advance booking date is relative to event start");
Equal(new DateTime(2026, 11, 1), estimate.Base.ReimbursementDueDate, "reimbursement timing is explicit in the estimate");
Equal(29_333L, estimate.Base.GrossTravel, "gross travel includes flights and hotel");
Equal(20_666L, estimate.Base.NetCost, "net cash cost subtracts travel refund and hotel provided in kind");
True(estimate.TimingIsSimulated, "estimated booking and reimbursement dates are marked simulated");
var blastEstimate = LanTravelEstimator.Estimate(request with { Profile = blast });
Equal(blastEstimate.Base.Flights, blastEstimate.Base.FlightReimbursement, "BLAST model reimburses estimated airfare in full");
Equal(blastEstimate.Base.Hotel, blastEstimate.Base.HotelProvidedValue, "BLAST model offsets the estimated hotel value in full");
Equal(0L, blastEstimate.Base.NetCost, "published BLAST coverage leaves no estimated ticket or hotel cost before visa extras");

var forecast = estimate.ForecastInputs(useAdvanceEstimate: false).ToArray();
Equal(-16_000L, forecast.Single(x => x.Kind == LanTravelForecastKind.Flights).Amount, "90-day forecast exposes signed flight expense");
Equal(4_000L, forecast.Single(x => x.Kind == LanTravelForecastKind.FlightReimbursement).Amount, "90-day forecast exposes future reimbursement credit");
Equal(6, forecast.Length, "forecast separates expenses and organizer offsets");
var ticketMarker = LanTravelPostingPolicy.TransactionMarker("main", "event-1", "profile-a", LanTravelLedgerCategory.FlightReimbursement, new DateTime(2026, 11, 1));
Equal(ticketMarker, LanTravelPostingPolicy.TransactionMarker("main", "event-1", "profile-b", LanTravelLedgerCategory.FlightReimbursement, new DateTime(2026, 11, 1)),
    "once-only credit marker survives a profile change");
True(ticketMarker != LanTravelPostingPolicy.TransactionMarker("academy", "event-1", "profile-a", LanTravelLedgerCategory.FlightReimbursement, new DateTime(2026, 11, 1)),
    "native once-only markers are isolated per wallet");

var ledger = new MemoryLedger();
var spend = new LanTravelActualSpend(20_000, 15_000);
var dueDate = estimate.Base.ReimbursementDueDate;
var firstPass = LanTravelPostingPolicy.ProcessDue(estimate, dueDate, new DateTime(2026, 9, 1), "main", spend, ledger, dryRun: false);
Equal(2, firstPass.Posted.Count, "native posting plan credits paid travel and provided hotel once");
Equal(5_000L, firstPass.Posted.Single(x => x.Category == LanTravelLedgerCategory.FlightReimbursement).Amount,
    "reimbursement uses the native ticket spend capped by profile percent");
Equal(7_500L, firstPass.Posted.Single(x => x.Category == LanTravelLedgerCategory.HotelProvided).Amount,
    "hotel offset uses the native hotel spend and profile percentage");
var secondPass = LanTravelPostingPolicy.ProcessDue(estimate, dueDate, new DateTime(2026, 9, 1), "main", spend, ledger, dryRun: false);
Equal(0, secondPass.Posted.Count, "native transaction markers prevent duplicate credits");
Equal(2, secondPass.AlreadyPresent.Count, "native ledger markers prove both prior credits");
var dryRunLedger = new MemoryLedger();
var dryRun = LanTravelPostingPolicy.ProcessDue(estimate, dueDate, new DateTime(2026, 9, 1), "academy", spend, dryRunLedger, dryRun: true);
Equal(2, dryRun.Due.Count, "dry run reports due entries");
Equal(0, dryRunLedger.Transactions.Count, "dry run makes no ledger changes");
var lateSelection = LanTravelPostingPolicy.ProcessDue(estimate, dueDate, new DateTime(2026, 10, 20), "main", spend, new MemoryLedger(), dryRun: false);
Equal(0, lateSelection.Due.Count, "selection after the event never changes a past itinerary");
var oversizedLedger = new MemoryLedger();
try
{
    LanTravelPostingPolicy.ProcessDue(estimate, dueDate, new DateTime(2026, 9, 1), "main",
        new LanTravelActualSpend(20_000_000_000, 20_000_000_000), oversizedLedger, dryRun: false);
    throw new InvalidOperationException("Oversized native finance entries must be rejected before posting.");
}
catch (ArgumentOutOfRangeException)
{
    Equal(0, oversizedLedger.Transactions.Count, "oversized finance entries cannot partially post");
}

try
{
    LanTravelEstimator.Estimate(request with { NativeFlightQuote = -1 });
    throw new InvalidOperationException("Negative native quotes must be rejected.");
}
catch (ArgumentOutOfRangeException)
{
    Console.WriteLine("PASS negative native quotes are rejected");
}

Console.WriteLine("LAN TRAVEL CHECKS PASSED");

sealed class MemoryLedger : ILanTravelLedgerWriter
{
    internal readonly List<LanTravelPosting> Transactions = new();
    public bool Contains(string exactDescription) => Transactions.Any(x => x.Marker == exactDescription);
    public void Post(LanTravelPosting posting) => Transactions.Add(posting);
}
