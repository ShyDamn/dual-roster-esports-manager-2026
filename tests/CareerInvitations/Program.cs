using DualRoster.CareerInvitations;

var cologne = InvitationSchedule.ForMajor(new DateTime(2026, 6, 2), new DateTime(2026, 5, 29));
Check(cologne == new InvitationWindow(new DateTime(2026, 4, 6), new DateTime(2026, 4, 13)), "Cologne's published timetable");
var singapore = InvitationSchedule.ForMajor(new DateTime(2026, 11, 24), new DateTime(2026, 11, 21));
Check(singapore == new InvitationWindow(new DateTime(2026, 11, 2), new DateTime(2026, 11, 6)), "Singapore's published timetable");
var future = InvitationSchedule.ForMajor(new DateTime(2039, 6, 1), new DateTime(2039, 5, 28));
Check(future.Opens <= future.Deadline && future.Deadline < new DateTime(2039, 5, 28), "future seasons have an advance planning window");
var defaultWindow = InvitationSchedule.ForDirectEvent(new DateTime(2039, 5, 28));
Check(defaultWindow.Opens.AddDays(7) == defaultWindow.Deadline && defaultWindow.Deadline < new DateTime(2039, 5, 28),
    "direct-invite events give a week to respond before the native registration window");

var minor = Slot(12, 15, 2);
var minorWithClash = Slot(10, 13, 1);
var recent = Slot(6, 10, 3);
var major = Slot(20, 25, 4);
Check(ParticipationPolicy.ShouldDecline(minor, 9, new[] { minorWithClash }, Array.Empty<EventCommitment>()), "a booking collision leads to a refusal");
Check(ParticipationPolicy.ShouldDecline(minor, 9, new[] { recent }, new[] { major }), "an elite team rests before a likely Major");
Check(!ParticipationPolicy.ShouldDecline(minor, 49, new[] { recent }, new[] { major }), "an up-and-coming team still takes a valuable invite");
Check(!ParticipationPolicy.ShouldDecline(minor, 9, new[] { recent }, Array.Empty<EventCommitment>()), "a dense schedule alone is not an arbitrary rejection");
Check(!ParticipationPolicy.ShouldDecline(minor with { Lan = false }, 9, new[] { recent }, new[] { major }), "online play has no travel rejection");
Check(!ParticipationPolicy.ShouldDecline(major, 9, new[] { recent }, new[] { Slot(26, 29, 4) }), "a Major avoids optional fatigue refusals");

Check(!ParticipationPolicy.CanTakeDirectInvite(2, 1) && !ParticipationPolicy.CanTakeDirectInvite(2, 12) &&
    ParticipationPolicy.CanTakeDirectInvite(2, 13), "tier-two direct invites begin below the global top twelve");
Check(ParticipationPolicy.CanTakeDirectInvite(3, 1), "tier-one invitation priority includes the world leader");
Check(!ParticipationPolicy.ShouldEnterChallengerCup(1) && !ParticipationPolicy.ShouldEnterChallengerCup(24) &&
    ParticipationPolicy.ShouldEnterChallengerCup(25), "the elite AI skips the low-prize European open cups");
Check(ParticipationPolicy.ShouldEnterChallengerCup(0) && ParticipationPolicy.ShouldEnterChallengerCup(80),
    "unknown and developing rosters are still open-cup candidates");
Check(ParticipationPolicy.ShouldDecline(minor, 20, Array.Empty<EventCommitment>(), new[] { Slot(14, 19, 3) }),
    "a ranked contender protects an overlapping marquee LAN before it formally registers");
Check(!ParticipationPolicy.ShouldDecline(minor, 50, Array.Empty<EventCommitment>(), new[] { Slot(14, 19, 3) }),
    "a developing team still accepts when an elite event overlaps");

Console.WriteLine("16 INVITATION POLICY CHECKS PASSED");

static EventCommitment Slot(int start, int end, int prestige) => new(new DateTime(2031, 9, start), new DateTime(2031, 9, end), prestige, true);

static void Check(bool passed, string behavior)
{
    if (!passed) throw new InvalidOperationException(behavior);
    Console.WriteLine("PASS: " + behavior);
}
