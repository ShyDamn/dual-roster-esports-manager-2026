using DualRoster.TournamentDiscovery;

Check(TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.All, false,
    mainAvailable: false, academyAvailable: false, hasEntry: false), "all events remain visible by default");
Check(TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.MainAvailable, true,
    mainAvailable: true, academyAvailable: false, hasEntry: false), "main-eligible events are included");
Check(!TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.MainAvailable, true,
    mainAvailable: false, academyAvailable: true, hasEntry: false), "academy access does not imply main access");
Check(TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.AcademyAvailable, true,
    mainAvailable: false, academyAvailable: true, hasEntry: false), "academy-eligible events are included");
Check(TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.EitherRosterAvailable, true,
    mainAvailable: true, academyAvailable: false, hasEntry: false), "either-roster access includes the main roster");
Check(TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.EitherRosterAvailable, true,
    mainAvailable: false, academyAvailable: true, hasEntry: false), "either-roster access includes the academy");
Check(TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.NoRosterAvailable, true,
    mainAvailable: false, academyAvailable: false, hasEntry: false), "the unavailable filter shows closed access during registration");
Check(!TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.NoRosterAvailable, false,
    mainAvailable: false, academyAvailable: false, hasEntry: false), "future events are not mislabeled as blocked entries");
Check(!TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.NoRosterAvailable, true,
    mainAvailable: false, academyAvailable: false, hasEntry: true), "entered events are not labeled unavailable");
Check(TournamentEligibilityFilterPolicy.Matches(TournamentEligibilityFilter.EnteredOrParticipating, true,
    mainAvailable: false, academyAvailable: false, hasEntry: true), "submitted entries appear in the participation filter");

Console.WriteLine("10 tournament eligibility filter checks passed.");

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}
