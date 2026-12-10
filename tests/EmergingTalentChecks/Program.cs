using DualRoster.CareerPeople;
using DualRoster.NationalYouth;

static void Expect(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS {label}");
}

Expect(EmergingTalentPolicy.IsCandidate(15, .70f) && EmergingTalentPolicy.IsCandidate(17, .96f),
    "Teenage rookies with independently high potential can qualify");
Expect(!EmergingTalentPolicy.IsCandidate(14, .98f) && !EmergingTalentPolicy.IsCandidate(18, .98f),
    "The early profile is reserved for the intended age range");
Expect(!EmergingTalentPolicy.IsCandidate(16, .69f) && !EmergingTalentPolicy.IsCandidate(16, float.NaN),
    "An ordinary or invalid potential is not boosted");
var day = new DateOnly(2027, 1, 10).DayNumber;
Expect(EmergingTalentPolicy.CanPrepareOn(day, null) && !EmergingTalentPolicy.CanPrepareOn(day, day),
    "The first profile is available and its day cannot be repeated");
Expect(!EmergingTalentPolicy.CanPrepareOn(day, day - 329) && EmergingTalentPolicy.CanPrepareOn(day, day - 330),
    "The saved cadence permits at most one profile in 330 days");
Expect(EmergingTalentPolicy.CanPrepareOn(day, day + 1) && !EmergingTalentPolicy.CanPrepareOn(0, null),
    "Rewinding before a future marker allows an honest replay");
var first = EmergingTalentPolicy.Profile(123, "native-first");
var second = EmergingTalentPolicy.Profile(123, "native-second");
Expect(first == EmergingTalentPolicy.Profile(123, "native-first") && first != second,
    "Native identifiers and world seed give reproducible, individual profiles");
Expect(first.Skill is >= .90f and < .94f && first.MainWeapon >= .93f && first.OtherWeapon < .62f &&
    first.Potential is >= .94f and <= .98f, "Early skill remains below the maximum and the weaker weapon stays a weakness");
Expect(first.Reaction >= .90f && first.Clutch >= .84f,
    "A breakthrough profile includes elite reaction and clutch play alongside its raw skill");
Expect(EmergingTalentPolicy.ApplyFloor(10f, .90f, 0f, 20f) == 18f &&
    EmergingTalentPolicy.ApplyFloor(19f, .90f, 0f, 20f) == 19f &&
    EmergingTalentPolicy.ApplyFloor(12f, float.NaN, 0f, 20f) == 12f,
    "Floors use native attribute points without reducing existing ability or applying invalid data");

var october = new DateOnly(2029, 10, 1);
var polishFive = Enumerable.Repeat("Poland", 5).ToArray();
Expect(NationalYouthPolicy.CountryOf("Poland", polishFive) == "Poland" &&
    NationalYouthPolicy.CountryOf("Germany", polishFive) == null &&
    NationalYouthPolicy.CountryOf("Poland", polishFive.Take(4).Append("Germany").ToArray()) == null,
    "A title counts for the home country only with a full national lineup");
var titles = new[]
{
    new NationalTitle("polish-t1", october.AddMonths(-4), "Poland", TitleWeight.TopTier),
    new NationalTitle("polish-t2", october.AddMonths(-5), "Poland", TitleWeight.SecondTier),
    new NationalTitle("polish-t2", october.AddMonths(-5), "Poland", TitleWeight.SecondTier),
    new NationalTitle("too-new", october.AddMonths(-2), "Poland", TitleWeight.Major),
    new NationalTitle("too-old", october.AddMonths(-19), "Poland", TitleWeight.Major),
    new NationalTitle("german-t2", october.AddMonths(-4), "Germany", TitleWeight.SecondTier)
};
var waves = NationalYouthPolicy.ForMonth(october, titles);
Expect(waves is [{ Country: "Poland", ExtraDraws: 900 }],
    "Tier weights accrue once per title after three months and expire after eighteen");
Expect(Enumerable.Range(0, 10_000).Count(draw => NationalYouthPolicy.Choose(waves, draw) == "Poland") == 900,
    "Success increases Poland's share of native replacements by reserving extra draws");
var crowded = new[] { new YouthWave("France", 1800), new YouthWave("Poland", 1800) };
Expect(Enumerable.Range(0, 10_000).Count(draw => NationalYouthPolicy.Choose(crowded, draw) != null) == 3000 &&
    NationalYouthPolicy.Choose(Array.Empty<YouthWave>(), 0) == null,
    "The global cap leaves at least seventy percent of country draws to the stock distribution");
Expect(NationalYouthPolicy.Draw(108, october.DayNumber, 0) == NationalYouthPolicy.Draw(108, october.DayNumber, 0) &&
    Enumerable.Range(0, 32).Select(index => NationalYouthPolicy.Draw(108, october.DayNumber, index)).Distinct().Count() >= 30,
    "A save date and birth index produce reproducible, varied draws");
