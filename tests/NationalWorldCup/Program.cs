using DualRoster.NationalWorldCup;

var field = NationalTeamSelection.Build(new[]
{
    Candidate("p1", "Poland", "club-a", 20), Candidate("p2", "Poland", "club-a", 19),
    Candidate("p3", "Poland", "club-a", 18), Candidate("p4", "Poland", "club-a", 17),
    Candidate("p5", "Poland", "club-b", 14, requiresRelease: true),
    Candidate("p6", "Poland", null, 13), Candidate("p6", "Poland", null, 13),
    Candidate("p7", "Poland", "club-c", 12)
}.Concat(Teams("Mongolia", 12)).Concat(Teams("Australia", 10)), 2);
Check(field.Count == 2 && field.Select(team => team.Country).SequenceEqual(new[] { "Poland", "Mongolia" }),
    "two distinct countries qualify and the third is reserve");
Check(field[0].PlayerIds.SequenceEqual(new[] { "p1", "p2", "p3", "p6", "p7" }),
    "three from ranked club, unduplicated free agents allowed, unreleased players excluded");
var alternate = new[] { Candidate("only", "Poland", null, 20) }.Concat(Teams("Mongolia", 10)).Concat(Teams("Australia", 8));
Check(NationalTeamSelection.Build(alternate, 2).Count == 2,
    "a country without five is skipped and another country fills its finalist slot");
var ranks = Enumerable.Range(1, 26).SelectMany(i => Teams($"Country {i:00}", 100 - i));
Check(NationalTeamSelection.Build(ranks, 24).Select(team => team.Country).Distinct().Count() == 24,
    "the full 24-team field contains distinct countries");
Check(NationalTeamSelection.IsEvent("dr-calendar-2028-enc-riyadh", "Unlocalized placeholder") &&
    NationalTeamSelection.IsEvent("other", "Esports Nations Cup 2027") &&
    !NationalTeamSelection.IsEvent("dr-calendar-2028-ewc-riyadh", "Esports World Cup 2028"),
    "only ENC gets national team rules");
Check(NationalTeamSelection.ReleaseFee(1_320_000, 1) == 20_000 &&
    NationalTeamSelection.ReleaseFee(1_320_000, 16) == 2_400 &&
    NationalTeamSelection.ReleaseFee(1_320_000, 17) == 0 && NationalTeamSelection.ReleaseFee(-10, 1) == 0,
    "release club receives 40 percent of a player's modeled share only for top 16 placements");
Check(Enumerable.Range(1, 24).Sum(place => NationalTeamSelection.ModeledTeamPrize(1_320_000, place)) == 1_320_000 &&
    Enumerable.Range(1, 24).Sum(place => NationalTeamSelection.ModeledTeamPrize(2_640_000, place)) == 2_640_000,
    "all modeled ENC placement shares sum to the tournament prize pool");
Check(NationalTeamSelection.ReleasePlacement(0, 0, inMainDraw: true, played: true) == 16 &&
    NationalTeamSelection.ReleasePlacement(0, 0, inMainDraw: false, played: true) == 0 &&
    NationalTeamSelection.ReleasePlacement(0, 0, inMainDraw: true, played: false) == 0 &&
    NationalTeamSelection.ReleasePlacement(0, 8, inMainDraw: true, played: true) == 8 &&
    NationalTeamSelection.ReleasePlacement(17, 8, inMainDraw: true, played: true) == 17,
    "missing group places use the ENC 9–16 band only for played main-stage teams; known results take precedence");
Console.WriteLine("8 ESPORTS NATIONS CUP POLICY CHECKS PASSED");

static NationalCandidate Candidate(string id, string country, string? rankedClub, int strength,
    bool requiresRelease = false) => new(id, country, rankedClub, strength, !requiresRelease);

static IEnumerable<NationalCandidate> Teams(string country, int strength) => Enumerable.Range(1, 5)
    .Select(index => Candidate($"{country}-{index}", country, null, strength));

static void Check(bool passed, string behavior)
{
    if (!passed) throw new InvalidOperationException(behavior);
    Console.WriteLine("PASS: " + behavior);
}
