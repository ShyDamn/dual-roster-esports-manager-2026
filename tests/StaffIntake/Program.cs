using DualRoster.StaffIntake;

const int psychology = 8;
const int analysis = 16;
const int coaching = 1;
const int tierOneClubCount = 32;

var policy = new StaffIntakePolicy(new[] { psychology, analysis, coaching });
var polishPsychologists = new StaffMarketCell("Poland", psychology, tierOneClubCount, 1);
var polishAnalysts = new StaffMarketCell("Poland", analysis, tierOneClubCount, 2);
var mongolianAnalysts = new StaffMarketCell("Mongolia", analysis, 6, 0);
var belgianCoaches = new StaffMarketCell("Belgium", coaching, 2, 0);
var staff = new[] { polishPsychologists, polishAnalysts, mongolianAnalysts, belgianCoaches };
var september = StaffIntakePeriod.Containing(new DateOnly(2028, 9, 30));
var october = StaffIntakePeriod.Containing(new DateOnly(2028, 10, 1));

Check(policy.SelectDomestic("Poland", staff, Array.Empty<StaffMarketCell>()).SequenceEqual(new[] { polishPsychologists }),
    "a home country with one free psychologist gets a second candidate");
Check(policy.SelectInternational("Poland", staff, Array.Empty<StaffMarketCell>()).SequenceEqual(new[] { mongolianAnalysts }),
    "an active national scene with a vacant free-agent specialty gets a candidate");
Check(!policy.SelectInternational("Poland", staff, Array.Empty<StaffMarketCell>()).Contains(belgianCoaches),
    "the international plan avoids thin markets with only two clubs");
Check(policy.SelectDomestic("Poland", staff, new[] { polishPsychologists }).Count == 0,
    "reload cannot repeat a role already funded this quarter");
Check(policy.SelectDomestic("Mongolia", staff, Array.Empty<StaffMarketCell>()).SequenceEqual(new[] { mongolianAnalysts }),
    "domestic scarcity follows the home country of the organization");
var manyScenes = Enumerable.Range(0, 40).Select(number => new StaffMarketCell("Nation" + number, psychology, 12, 0)).ToArray();
Check(policy.SelectInternational("Poland", manyScenes, Array.Empty<StaffMarketCell>()).Count == StaffIntakePolicy.InternationalLimit,
    "the international pool has a fixed growth cap per quarter");
var existingMarkets = manyScenes.Take(3).ToArray();
Check(policy.SelectInternational("Poland", manyScenes, existingMarkets).Count == StaffIntakePolicy.InternationalLimit - 3,
    "a partial batch resumes within its original budget");
Check(september != october && october == StaffIntakePeriod.Containing(new DateOnly(2028, 12, 8)),
    "existing careers use the current quarter without backfilling");
Check(october.StaffId(42, true, 0) == october.StaffId(42, true, 0) &&
    october.StaffId(42, true, 0) != october.StaffId(42, false, 0) &&
    october.StaffId(42, true, 0) != september.StaffId(42, true, 0),
    "native IDs distinguish each slot and remain stable across save/load");

Console.WriteLine("9 STAFF INTAKE POLICY CHECKS PASSED");

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    Console.WriteLine("PASS: " + description);
}
