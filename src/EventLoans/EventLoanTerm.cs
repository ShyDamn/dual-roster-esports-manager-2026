namespace DualRoster.EventLoans;

internal enum EventLoanStatus { Live, Finished, Withdrawn, Missing }

internal sealed record EventLoanTerm(string OfferId, string PlayerId, string OwnerId, string BorrowerId,
    string EventId, long Submitted, long Arrival, long AgreedReturn, long OwnerEnd, long SignedStart)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(OfferId) && !string.IsNullOrWhiteSpace(PlayerId) &&
        !string.IsNullOrWhiteSpace(OwnerId) && !string.IsNullOrWhiteSpace(BorrowerId) && OwnerId != BorrowerId &&
        !string.IsNullOrWhiteSpace(EventId) && ValidDate(Submitted) && ValidDate(Arrival) && ValidDate(AgreedReturn) &&
        ValidDate(OwnerEnd) && Submitted <= Arrival && Arrival < AgreedReturn && AgreedReturn <= OwnerEnd &&
        (SignedStart == 0 || ValidDate(SignedStart));

    internal bool MatchesOffer(string offerId, string player, string owner, string borrower) =>
        OfferId == offerId && player == PlayerId && owner == OwnerId && borrower == BorrowerId;

    internal bool MatchesSignedLoan(string player, string owner, string borrower, long start) =>
        SignedStart > 0 && SignedStart == start && player == PlayerId && owner == OwnerId && borrower == BorrowerId;

    internal DateTime ReturnDay(DateTime today, EventLoanStatus status, long? eventEnd) => status switch
    {
        EventLoanStatus.Finished or EventLoanStatus.Withdrawn => today.Date,
        EventLoanStatus.Live when eventEnd is { } end && ValidDate(end) =>
            new DateTime(Math.Min(new DateTime(end).Date.AddDays(1).Ticks, OwnerEnd)),
        _ => new DateTime(AgreedReturn)
    };

    private static bool ValidDate(long ticks) => ticks > 0 && ticks < DateTime.MaxValue.Date.Ticks;
}

internal static class EventLoanDeadline
{
    internal static bool CanSelect(DateTime today, DateTime arrival, DateTime starts, DateTime ends, DateTime ownerEnds) =>
        today.Date <= arrival.Date && arrival.Date <= starts.Date && starts.Date <= ends.Date &&
        ends.Date < ownerEnds.Date && ends.Date < arrival.Date.AddMonths(18);

    internal static int NativeMonths(DateTime arrival, DateTime returnDay, int minimum, int maximum)
    {
        var months = (returnDay.Year - arrival.Year) * 12 + returnDay.Month - arrival.Month;
        if (arrival.AddMonths(months) < returnDay) months++;
        return Math.Clamp(months, minimum, maximum);
    }
}
