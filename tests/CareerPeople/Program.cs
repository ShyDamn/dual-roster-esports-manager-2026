using DualRoster.CareerPeople;

static void Expect(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS {label}");
}

var date = new DateTime(2026, 3, 1);
Expect(RestPolicy.Assess(0, 0, 0, true) == RestReason.None, "An inactive player with low morale does not request a break from competition");
Expect(RestPolicy.Assess(8, 2, 1, false) == RestReason.Schedule, "A dense match schedule can trigger a player's request");
Expect(RestPolicy.Assess(6, 2, 2, false) == RestReason.Schedule, "Separate LAN trips contribute to accumulated workload");
Expect(RestPolicy.Assess(3, 2, 1, true) == RestReason.LowMorale, "Low morale after actual matches lowers the request threshold");
Expect(RestPolicy.FindGap(date, day => day == date.AddDays(1) || day == date.AddDays(3)) == date.AddDays(4),
    "The first three consecutive free dates are selected");
Expect(RestPolicy.FindGap(date, day => (day - date).Days % 2 == 0) == null, "Scattered free days do not count as a vacation gap");
Expect(RestPolicy.FindGap(date, day => day < date.AddDays(RestPolicy.SearchDays)) == null,
    "A request cannot schedule an unbounded break");
var lowerTier = TalentPolicy.Assess(new TalentEvidence(19, 8, 0, 2, 0, 7));
var topTier = TalentPolicy.Assess(new TalentEvidence(20, 3, 6, 1, 2, 6));
Expect(lowerTier.Reputation > 0 && lowerTier.SkillProgress > 0, "Consistent standouts in smaller events advance");
Expect(topTier.Reputation > lowerTier.Reputation && topTier.SkillProgress <= .02f,
    "Form against a stronger field advances no more than two points on the displayed skill scale");
Expect(TalentPolicy.Assess(new TalentEvidence(19, 10, 0, 8, 0, 1)) == default, "One opponent cannot farm prospect progression");
Expect(TalentPolicy.Assess(new TalentEvidence(23, 10, 9, 5, 5, 10)) == default, "Established players do not get the youth bonus");
Expect(TalentPolicy.Assess(new TalentEvidence(19, 20, 1, 0, 1, 12)) == default, "Appearances alone do not create a star");
Expect(TalentPolicy.BalancedWonderkidProbability(.02f, 1500, 0, 0, 12) > .02f, "An aging world receives a bounded native prospect bias");
Expect(TalentPolicy.BalancedWonderkidProbability(.14f, 1500, 0, 0, 12) <= .15f, "The bias remains within the cap");
Expect(TalentPolicy.BalancedWonderkidProbability(.02f, 1500, 160, 20, 12) == .02f, "A healthy youth pool keeps normal native odds");
Expect(TalentPolicy.BalancedWonderkidProbability(.02f, 1500, 0, 0, 0) == .02f, "The mod does not manufacture recruitment when retirement owes no players");
Console.WriteLine("16 career people policy checks passed.");
