using DualRoster.NationalWorldCup;

var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "POLAND", "SERBIA", "MONGOLIA", "KAZAKHSTAN", "AUSTRALIA", "RUSSIA", "BRAZIL", "UKRAINE"
};

Check(NationalClubRosterPolicy.Evaluate(Roster("Poland", "Poland", "POLAND", "Poland", "Poland", "Poland"), known, Canonical)
    == NationalClubEligibility.Eligible, "a Polish home club with five Polish starters qualifies");
Check(NationalClubRosterPolicy.Evaluate(Roster("Serbia", "Russia", "Russia", "Russia", "Russia", "Russia"), known, Canonical)
    == NationalClubEligibility.MixedNationalities, "a Serbian Team Spirit roster of Russian players is excluded");
Check(NationalClubRosterPolicy.Evaluate(Roster("PL", "Poland", "Poland", "Poland", "Poland", "Poland"), known, Canonical)
    == NationalClubEligibility.Eligible, "country-code aliases resolve before the national check");
Check(NationalClubRosterPolicy.Evaluate(Roster("Mongolia", "Mongolia", "Mongolia", "Mongolia", "Kazakhstan", "Australia"), known, Canonical)
    == NationalClubEligibility.MixedNationalities, "a three-country roster is not national by majority");
Check(NationalClubRosterPolicy.Evaluate(new("Poland", Players("Poland", 4)), known, Canonical)
    == NationalClubEligibility.MissingFiveStarters, "incomplete lineups cannot qualify");
Check(NationalClubRosterPolicy.Evaluate(new("Poland", Enumerable.Repeat(new NationalClubPlayer("same", "Poland"), 5).ToArray()), known, Canonical)
    == NationalClubEligibility.DuplicateStarter, "five slots cannot be filled by repeated player identities");
Check(NationalClubRosterPolicy.Evaluate(Roster("Atlantis", "Atlantis", "Atlantis", "Atlantis", "Atlantis", "Atlantis"), known, Canonical)
    == NationalClubEligibility.UnknownCountry, "unknown club or player countries do not qualify");
Check(NationalClubRosterPolicy.Evaluate(Roster("Poland", "Atlantis", "Atlantis", "Atlantis", "Atlantis", "Atlantis"), known, Canonical)
    == NationalClubEligibility.UnknownCountry, "unknown player countries are rejected even when the club country is valid");
Check(!NationalClubRosterPolicy.CanAutoSelect(true, true, false, true), "national player clubs are not entered automatically");
Check(NationalClubRosterPolicy.CanAutoSelect(true, false, false, true), "eligible AI national clubs can fill the field");
Check(!NationalClubRosterPolicy.CanAutoSelect(true, false, false, false), "ineligible AI clubs never fill a national field");
Check(NationalClubRosterPolicy.CanAutoSelect(true, true, true, false), "an existing player commitment is retained until close revalidation");
Check(NationalClubRosterPolicy.CanAutoSelect(false, false, false, false), "non-EWC fields defer to native selection");
Check(NationalClubRosterPolicy.IsEwcTournamentIdentity("dr-calendar-2028-ewc-riyadh", "Future Event"), "stable EWC catalog ids are recognized");
Check(NationalClubRosterPolicy.IsEwcTournamentIdentity("legacy-cup-1", "Dominion Pro Circuit"), "the stock career name is recognized");
Check(NationalClubRosterPolicy.IsEwcTournamentIdentity("legacy-cup-2", "Esports World Cup 2027"), "the official event title is recognized");
Check(!NationalClubRosterPolicy.IsEwcTournamentIdentity("world-cup-1", "Regional World Cup"), "unrelated world cups are untouched");

Console.WriteLine("17 NATIONAL WORLD CUP POLICY CHECKS PASSED");

static NationalClubRoster Roster(string home, string a, string b, string c, string d, string e) =>
    new(home, new[] { a, b, c, d, e }.Select((country, index) => new NationalClubPlayer($"p{index}", country)).ToArray());

static IReadOnlyList<NationalClubPlayer> Players(string country, int count) =>
    Enumerable.Range(0, count).Select(index => new NationalClubPlayer($"p{index}", country)).ToArray();

static string Canonical(string value) => value.Trim().ToUpperInvariant() switch
{
    "PL" => "POLAND",
    "POLSKA" => "POLAND",
    var country => country
};

static void Check(bool passed, string behavior)
{
    if (!passed) throw new InvalidOperationException(behavior);
    Console.WriteLine("PASS: " + behavior);
}
