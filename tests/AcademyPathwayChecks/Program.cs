using DualRoster.AcademyPathway;

var today = new DateTime(2028, 4, 1);
Assert(PathwayPolicy.CanApply(17, false, true, false), "Free academy prospect is eligible.");
Assert(!PathwayPolicy.CanApply(21, false, true, false), "Age limit is enforced.");
Assert(!PathwayPolicy.CanApply(18, false, false, false), "Another club's player cannot join the open tryout.");
Assert(!PathwayPolicy.CanApply(18, false, true, true), "Agreed pending contract prevents a second recruitment.");
var trial = new AcademyTrial("test", today, 27);
Assert(trial.State(today.AddDays(13), true) == TrialState.InProgress, "Trial needs fourteen complete days.");
Assert(trial.State(today.AddDays(14), true) == TrialState.Ready, "Completed trial permits negotiations.");
Assert(trial.State(today.AddDays(14), false) == TrialState.Unavailable, "A signed candidate becomes unavailable.");
var listing = new AcademyListing("deal", "academy", new[] { "a", "b", "c", "d", "e" }, "coach", 120000, today);
Assert(!listing.CanReceiveOffers(today.AddDays(6)), "A buyer cannot respond on listing day.");
Assert(listing.CanReceiveOffers(today.AddDays(7)), "Offers open after seven days.");
Assert(!listing.CanReceiveOffers(today.AddDays(22)), "Old offers expire.");
Assert(listing.HasIdenticalMembers(new[] { "e", "a", "b", "d", "c" }, "coach"), "Starter ordering does not invalidate an offer.");
Assert(!listing.HasIdenticalMembers(new[] { "e", "a", "b", "d", "f" }, "coach"), "Replacing a starter invalidates the quoted bundle.");
Assert(!listing.HasIdenticalMembers(new[] { "e", "a", "b", "d", "c" }, "different"), "Changing the coach invalidates the quote.");
Console.WriteLine("Academy pathway checks passed.");

static void Assert(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
}
