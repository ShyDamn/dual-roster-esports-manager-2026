using System.Security.Cryptography;
using System.Text;

namespace DualRoster;

internal enum LanTravelLedgerCategory
{
    Visa,
    Other,
    FlightReimbursement,
    HotelProvided
}

internal sealed record LanTravelPosting(
    string Marker,
    LanTravelLedgerCategory Category,
    DateTime DueDate,
    long Amount,
    bool IsCredit);

internal sealed record LanTravelActualSpend(long Flights, long Hotel);

internal sealed record LanTravelPostingResult(
    IReadOnlyList<LanTravelPosting> Due,
    IReadOnlyList<LanTravelPosting> Posted,
    IReadOnlyList<LanTravelPosting> AlreadyPresent);

internal interface ILanTravelLedgerWriter
{
    bool Contains(string exactDescription);
    void Post(LanTravelPosting posting);
}

internal static class LanTravelPostingPolicy
{
    internal static LanTravelPostingResult ProcessDue(
        LanTravelEstimate estimate,
        DateTime today,
        DateTime assignmentDate,
        string wallet,
        LanTravelActualSpend actualSpend,
        ILanTravelLedgerWriter ledger,
        bool dryRun)
    {
        if (estimate == null) throw new ArgumentNullException(nameof(estimate));
        if (actualSpend == null) throw new ArgumentNullException(nameof(actualSpend));
        if (ledger == null) throw new ArgumentNullException(nameof(ledger));
        if (wallet is not ("main" or "academy")) throw new ArgumentException("Wallet must be main or academy.", nameof(wallet));
        if (actualSpend.Flights < 0 || actualSpend.Hotel < 0)
            throw new ArgumentOutOfRangeException(nameof(actualSpend), "Recorded spend cannot be negative.");

        var due = PlanDue(estimate, today.Date, assignmentDate.Date, wallet, actualSpend);
        if (due.Any(x => x.Amount > int.MaxValue))
            throw new ArgumentOutOfRangeException(nameof(actualSpend), "A scheduled amount exceeds the native finance limit; no ledger rows were posted.");
        var posted = new List<LanTravelPosting>();
        var existing = new List<LanTravelPosting>();
        foreach (var item in due)
        {
            if (ledger.Contains(item.Marker))
            {
                existing.Add(item);
                continue;
            }
            if (!dryRun)
            {
                ledger.Post(item);
                posted.Add(item);
            }
        }
        return new(due, posted, existing);
    }

    internal static IReadOnlyList<LanTravelPosting> PlanDue(
        LanTravelEstimate estimate,
        DateTime today,
        DateTime assignmentDate,
        string wallet,
        LanTravelActualSpend actualSpend)
    {
        if (wallet is not ("main" or "academy")) throw new ArgumentException("Wallet must be main or academy.", nameof(wallet));
        var scenario = estimate.Base;
        var plan = new List<LanTravelPosting>(4);
        AddExpense(LanTravelLedgerCategory.Visa, scenario.Visa, scenario.VisaDueDate);
        AddExpense(LanTravelLedgerCategory.Other, scenario.Other, scenario.OtherDueDate);

        var eventStart = scenario.VisaDueDate.AddDays(estimate.Profile.VisaDueDaysBeforeEvent);
        var wasAssignedBeforeEvent = assignmentDate <= eventStart;
        if (wasAssignedBeforeEvent)
        {
            AddCredit(LanTravelLedgerCategory.FlightReimbursement,
                Scale(actualSpend.Flights, estimate.Profile.FlightReimbursementPercent),
                scenario.ReimbursementDueDate);
            AddCredit(LanTravelLedgerCategory.HotelProvided,
                Scale(actualSpend.Hotel, estimate.Profile.HotelProvidedPercent),
                scenario.ReimbursementDueDate);
        }
        return plan;

        void AddExpense(LanTravelLedgerCategory category, long amount, DateTime dueDate)
        {
            if (amount <= 0 || today != dueDate.Date || assignmentDate > dueDate.Date) return;
            plan.Add(new(TransactionMarker(wallet, estimate.TournamentId, estimate.Profile.Id, category, dueDate),
                category, dueDate.Date, amount, IsCredit: false));
        }

        void AddCredit(LanTravelLedgerCategory category, long amount, DateTime dueDate)
        {
            if (amount <= 0 || today != dueDate.Date || assignmentDate > eventStart) return;
            plan.Add(new(TransactionMarker(wallet, estimate.TournamentId, estimate.Profile.Id, category, dueDate),
                category, dueDate.Date, amount, IsCredit: true));
        }
    }

    internal static string TransactionMarker(
        string wallet,
        string tournamentId,
        string profileId,
        LanTravelLedgerCategory category,
        DateTime dueDate)
    {
        if (wallet is not ("main" or "academy")) throw new ArgumentException("Wallet must be main or academy.", nameof(wallet));
        if (string.IsNullOrWhiteSpace(tournamentId) || string.IsNullOrWhiteSpace(profileId))
            throw new ArgumentException("Tournament and profile identity are required.");
        var eventToken = EventToken(tournamentId);
        var raw = $"{wallet}|{eventToken}|{category}|{dueDate:yyyyMMdd}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
        return $"DRLAN|{wallet}|{category}|{dueDate:yyyyMMdd}|{eventToken}|{hash}";
    }

    internal static string EventToken(string tournamentId) => Token(tournamentId);

    internal static string ProfileToken(string profileId) => Token(profileId);

    private static string Token(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Trim()))).Substring(0, 24);

    private static long Scale(long amount, int percentage) =>
        (long)Math.Round((decimal)amount * percentage / 100, MidpointRounding.AwayFromZero);
}

internal static class LanTravelProfileMutationPolicy
{
    internal static bool CanChangeAssignment(string? currentProfileId, string requestedProfileId,
        bool hasRecordedOperation, bool requestedProfileMatchesBooking) =>
        !hasRecordedOperation
        || string.Equals(currentProfileId, requestedProfileId, StringComparison.OrdinalIgnoreCase)
        || (currentProfileId == null && requestedProfileMatchesBooking);

    internal static bool CanEditTerms(bool hasRecordedOperation) => !hasRecordedOperation;
}
