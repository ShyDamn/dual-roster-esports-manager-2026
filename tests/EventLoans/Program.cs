using DualRoster.EventLoans;
using System.Text.Json;

var today = new DateTime(2028, 5, 3);
var arrival = today.AddDays(10);
var eventStart = arrival.AddDays(15);
var eventEnd = eventStart.AddDays(12);
var term = new EventLoanTerm("loan-21", "player-1", "navi", "faze", "austin-major", today.Ticks,
    arrival.Ticks, eventEnd.AddDays(1).Ticks, eventEnd.AddMonths(3).Ticks, 0);
int count = 0;
void Check(bool result, string description)
{
    if (!result) throw new InvalidOperationException(description);
    Console.WriteLine("PASS " + description);
    count++;
}

Check(EventLoanDeadline.CanSelect(today, arrival, eventStart, eventEnd, eventEnd.AddMonths(3)), "Select future booked event");
Check(!EventLoanDeadline.CanSelect(today, eventStart.AddDays(1), eventStart, eventEnd, eventEnd.AddMonths(3)), "Cannot arrive after event starts");
Check(!EventLoanDeadline.CanSelect(today, arrival, eventStart, eventEnd, eventEnd), "Cannot outlast owner contract");
Check(EventLoanDeadline.NativeMonths(arrival, eventEnd.AddDays(1), 3, 18) == 3, "Short event uses native minimum pricing reference");
Check(term.MatchesOffer("loan-21", "player-1", "navi", "faze"), "Use real native offer ID and participants");
Check(!term.MatchesOffer("ordinary-loan", "player-1", "navi", "faze"), "Ignore unrelated loan between clubs");
Check(!term.MatchesOffer("loan-21", "player-1", "wrong", "faze"), "Ignore unrelated owner");
Check(!term.MatchesSignedLoan("player-1", "navi", "faze", arrival.Ticks), "Pending terms cannot match an active loan");
var active = term with { SignedStart = arrival.Ticks };
Check(active.MatchesSignedLoan("player-1", "navi", "faze", arrival.Ticks), "Bind signed loan to native start date");
Check(!active.MatchesSignedLoan("player-1", "navi", "faze", arrival.AddDays(2).Ticks), "Ignore a subsequent loan with the same clubs");
Check(active.ReturnDay(eventEnd, EventLoanStatus.Live, eventEnd.Ticks) == eventEnd.AddDays(1), "Keep final match day in the deal");
Check(active.ReturnDay(eventEnd, EventLoanStatus.Live, eventEnd.AddDays(5).Ticks) == eventEnd.AddDays(6), "Use current dates for a postponed event");
Check(active.ReturnDay(eventEnd, EventLoanStatus.Live, eventEnd.AddMonths(5).Ticks) == eventEnd.AddMonths(3),
    "Postponement cannot extend the loan past the owner's contract");
Check(active.ReturnDay(eventStart, EventLoanStatus.Finished, eventEnd.Ticks) == eventStart, "A finished event releases the player");
Check(active.ReturnDay(eventStart, EventLoanStatus.Withdrawn, eventEnd.Ticks) == eventStart, "A withdrawal releases the player");
Check(active.ReturnDay(eventStart, EventLoanStatus.Missing, null) == eventEnd.AddDays(1), "A missing event retains the agreed fallback date");

var directory = Path.Combine(Path.GetTempPath(), "event-loans-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var file = Path.Combine(directory, "book.json");
    Check(EventLoanFile.Read(file).Count == 0, "Existing careers can start with no sidecar");
    EventLoanFile.Write(file, new Dictionary<string, EventLoanTerm> { [active.OfferId] = active });
    Check(EventLoanFile.Read(file)[active.OfferId] == active, "Persist native offer, loan and event identities");
    EventLoanFile.Write(file, new Dictionary<string, EventLoanTerm> { [active.OfferId] = active with { EventId = "other-event" } });
    Check(EventLoanFile.Read(file)[active.OfferId].EventId == "other-event", "Saving twice replaces complete sidecar");
    File.WriteAllText(file, "{");
    try { EventLoanFile.Read(file); throw new InvalidOperationException("Accepted truncated sidecar"); }
    catch (JsonException) { Check(true, "Reject truncated sidecar"); }
}
finally
{
    File.Delete(Path.Combine(directory, "book.json"));
    Directory.Delete(directory);
}
Console.WriteLine($"{count} event loan checks passed.");
