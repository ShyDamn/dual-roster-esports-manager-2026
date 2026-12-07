using DualRoster.CareerPeople;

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
