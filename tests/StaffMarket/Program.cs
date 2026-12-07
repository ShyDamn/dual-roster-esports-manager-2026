using DualRoster.StaffMarket;

var signing = new DateTime(2026, 1, 1, 8, 10, 0);
var date = signing.Date;
const string club = "Phantom";
var free = new StaffArrival(club, "", 0, signing);
var paid = new StaffArrival(club, "Other club", 30_000, signing);
var renewal = new StaffArrival(club, club, 0, date.AddDays(20));
var listedForAnother = new StaffArrival("Other club", null, 0, date.AddDays(22));

Check(date.AddDays(90), [free], date.AddDays(30), "a free hire cannot be resold after one month");
Check(date.AddDays(90), [free, renewal], date.AddDays(89), "extending the same contract retains the original signing hold");
Check(null, [renewal, free], date.AddDays(90), "the hold ends after 90 calendar days");
Check(null, [paid], date.AddDays(30), "staff bought from another club can still be transferred");
Check(null, [paid with { Fee = 0 }], date.AddDays(30), "a fee-free club transfer is different from signing a free agent");
Check(null, [], date.AddDays(30), "existing records without a native acquisition history stay compatible");
Check(null, [listedForAnother], date.AddDays(30), "another club's contract does not affect this club");
Check(null, [free with { Date = date.AddDays(35) }], date.AddDays(30), "a future signed offer is not an existing arrival");
Check(null, [free, paid with { Date = date.AddDays(20) }], date.AddDays(30), "the latest real acquisition supersedes a prior free signing");
Check(date.AddDays(90), [paid with { Date = date.AddDays(-5) }, free], date.AddDays(30), "a fresh free signing supersedes the former buyout");

Console.WriteLine("10 staff-market policy checks passed.");

void Check(DateTime? expected, StaffArrival[] history, DateTime day, string description)
{
    var actual = StaffSalePolicy.FreeSigningHoldEnd(history, club, day);
    if (actual != expected) throw new Exception($"{description}: expected {expected:o}, got {actual:o}.");
}
