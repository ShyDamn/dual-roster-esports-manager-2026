using DualRoster.CareerCalendarConflicts;

static void Check(bool passed, string text)
{
    if (!passed) throw new InvalidOperationException(text);
    Console.WriteLine("PASS " + text);
}

var from = new DateTime(2027, 8, 2);
var matchDay = new DateTime(2027, 8, 7);
var phantom = "Phantom";
var registered = new CalendarCommitment(phantom, matchDay, matchDay.AddDays(8), "IEM Cologne");
var exactMatch = new CalendarCommitment(phantom, matchDay, matchDay, "IEM Cologne");
var anotherClub = new CalendarCommitment("BIG", from, from.AddDays(10), "IEM Cologne");
var window = AttendanceCalendarPolicy.FindConflict(phantom, from, 7, new[] { registered, anotherClub });
Check(window == registered, "A seven-day PR activity on August 2 cannot overlap Phantom's registered August 7 event");
Check(AttendanceCalendarPolicy.FindConflict(phantom, from, 7, new[] { exactMatch }) == exactMatch,
    "An official match blocks even without an indexed tournament period");
Check(AttendanceCalendarPolicy.FindConflict(phantom, from, 7, new[] { anotherClub }) == null,
    "World fixtures at the same event do not count against Phantom");
Check(AttendanceCalendarPolicy.FindConflict(phantom, from, 5, new[] { registered }) == null,
    "Activity that ends before the first tournament day fits");
Check(AttendanceCalendarPolicy.FindConflict(phantom, matchDay, 0, new[] { registered }) == registered,
    "Same-day promotions do not use status duration to bypass the match calendar");
Check(AttendanceCalendarPolicy.FindConflict(phantom, registered.LastDay.AddDays(1), 7, new[] { registered }) == null,
    "A free day after the tournament can execute the deferred activity");
Check(AttendanceCalendarPolicy.FindConflict(phantom, matchDay.AddDays(8), 1, new[] { registered }) == registered,
    "The final occupied calendar day is included");
Check(AttendanceCalendarPolicy.FindConflict(phantom, from, 7, new[] {
    registered with { FirstDay = matchDay.AddDays(1) }, exactMatch }) == exactMatch,
    "The earliest rooted conflict is explained even if a tournament is listed first");

var firstClear = registered.LastDay.AddDays(1);
Check(AttendanceCalendarPolicy.FirstFreeStart(phantom, from.AddDays(1), from.AddMonths(1), 7,
    new[] { registered, anotherClub }) == firstClear, "A seven-day activity moves to the first complete free period");
Check(AttendanceCalendarPolicy.FirstFreeStart(phantom, from.AddDays(1), matchDay, 7,
    new[] { registered }) == null, "A full period with no booking window remains waiting");
var scheduled = new DeferredAttendance(3, firstClear);
foreach (var russian in new[] { true, false })
{
    var pending = AttendanceLetterText.Pending(scheduled, russian);
    Check(AttendanceLetterText.TryReadPending(pending, russian, out var restored) && restored == scheduled,
        "The readable native inbox text preserves the exact date and activity");
    var waiting = AttendanceLetterText.Pending(scheduled with { StartsOn = null }, russian);
    Check(AttendanceLetterText.TryReadPending(waiting, russian, out restored) && restored.StartsOn == null,
        "A postponed activity can persist without a known date");
    Check(!AttendanceLetterText.TryReadPending(AttendanceLetterText.Started(3, firstClear, russian), russian, out _) &&
          !AttendanceLetterText.TryReadPending(AttendanceLetterText.Failed(3, russian), russian, out _),
        "A marked native start or a failed execution cannot be applied again");
}
