using DualRoster.CareerPeople;

static void Expect(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS {label}");
}

var date = new DateTime(2026, 3, 1);
var starters = new[] { "entry", "awp", "rifle", "support", "anchor" };
var afterLeave = new[] { "entry", "rifle", "support", "anchor" };
var vacant = VacationLineup.Start(null, starters, "awp", date.Ticks, null);
Expect(vacant!.Order().SequenceEqual(afterLeave) &&
       vacant.End(afterLeave, "awp", date.Ticks, true)!.Order().SequenceEqual(starters),
    "A returning starter fills the original slot when the bench has no eligible reserve");
var covered = VacationLineup.Start(null, starters, "awp", date.Ticks, "reserve");
var coveredOrder = new[] { "entry", "reserve", "rifle", "support", "anchor" };
Expect(covered!.Order().SequenceEqual(coveredOrder) &&
       covered.End(coveredOrder, "awp", date.Ticks, true)!.Order().SequenceEqual(starters),
    "Returning from leave replaces only the known temporary reserve");
var manualOrder = new[] { "entry", "manager-pick", "rifle", "support", "anchor" };
Expect(covered.End(manualOrder, "awp", date.Ticks, true) == null,
    "A manager's changed starting five prevents automatic restoration");
Expect(covered.End(coveredOrder, "awp", date.AddDays(1).Ticks, true) == null,
    "A different vacation cannot use a stale restoration record");
Expect(covered.End(coveredOrder, "awp", date.Ticks, false)!.Order().SequenceEqual(coveredOrder),
    "Injury or early interruption keeps the temporary order and cancels restoration");
var overlap = VacationLineup.Start(covered, coveredOrder, "support", date.AddDays(1).Ticks, "second-reserve")!;
var afterFirstReturn = overlap.End(overlap.Order(), "awp", date.Ticks, true)!;
Expect(afterFirstReturn.Order().SequenceEqual(new[] { "entry", "awp", "rifle", "second-reserve", "anchor" }) &&
       afterFirstReturn.End(afterFirstReturn.Order(), "support", date.AddDays(1).Ticks, true)!.Order().SequenceEqual(starters),
    "Overlapping vacations return each starter independently");
var temporaryVacation = VacationLineup.Start(covered, coveredOrder, "reserve", date.AddDays(1).Ticks, "new-reserve")!;
Expect(temporaryVacation.Order()[1] == "new-reserve" &&
       temporaryVacation.End(temporaryVacation.Order(), "awp", date.Ticks, true)!.Order().SequenceEqual(starters),
    "Leave taken by a temporary reserve keeps the original starter's claim");
var statePath = Path.Combine(Path.GetTempPath(), "DualRoster-vacation-" + Guid.NewGuid().ToString("N") + ".json");
try
{
    VacationLineupFile.Save(statePath, new Dictionary<string, VacationLineup> { ["main"] = covered, ["academy"] = vacant });
    var stored = VacationLineupFile.Load(statePath);
    Expect(stored["main"].End(coveredOrder, "awp", date.Ticks, true)!.Order().SequenceEqual(starters) &&
           stored["academy"].Order().SequenceEqual(afterLeave),
        "A saved vacation can restore after reload and keeps academy and main states separate");
}
finally
{
    if (File.Exists(statePath)) File.Delete(statePath);
}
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
Expect(lowerTier.Reputation > 0 && lowerTier.SkillProgressFraction > 0, "Consistent standouts in smaller events advance");
Expect(topTier.Reputation > lowerTier.Reputation && topTier.SkillProgressFraction <= .02f,
    "Form against a stronger field advances no more than two percent of the skill scale");
Expect(Math.Abs(TalentPolicy.SkillAfterReward(10f, .70f, 0f, 20f, lowerTier) - 10.20f) < .001f,
    "Native skill 10 grows by 0.20 under a 70-percent ceiling");
Expect(Math.Abs(TalentPolicy.SkillAfterReward(10f, .70f, 0f, 20f, topTier) - 10.30f) < .001f,
    "The stronger reward adds 0.30 native skill");
Expect(TalentPolicy.SkillAfterReward(13.95f, .70f, 0f, 20f, topTier) == 14f,
    "An earned reward stops at the normalized ceiling converted to native skill");
Expect(TalentPolicy.SkillAfterReward(15f, .70f, 0f, 20f, topTier) == 15f,
    "An existing skill above the ceiling is preserved");
Expect(TalentPolicy.SkillAfterReward(19.90f, 1f, 0f, 20f, topTier) == 20f,
    "The native maximum is still the absolute cap");
Expect(TalentPolicy.SkillAfterReward(10f, float.NaN, 0f, 20f, topTier) == 10f,
    "Invalid native growth data does not mutate the attribute");
Expect(TalentPolicy.Assess(new TalentEvidence(19, 10, 0, 8, 0, 1)) == default, "One opponent cannot farm prospect progression");
Expect(TalentPolicy.Assess(new TalentEvidence(23, 10, 9, 5, 5, 10)) == default, "Established players do not get the youth bonus");
Expect(TalentPolicy.Assess(new TalentEvidence(19, 20, 1, 0, 1, 12)) == default, "Appearances alone do not create a star");
Expect(TalentPolicy.BalancedWonderkidProbability(.02f, 1500, 0, 0, 12) > .02f, "An aging world receives a bounded native prospect bias");
Expect(TalentPolicy.BalancedWonderkidProbability(.14f, 1500, 0, 0, 12) <= .15f, "The bias remains within the cap");
Expect(TalentPolicy.BalancedWonderkidProbability(.02f, 1500, 160, 20, 12) == .02f, "A healthy youth pool keeps normal native odds");
Expect(TalentPolicy.BalancedWonderkidProbability(.02f, 1500, 0, 0, 0) == .02f, "The mod does not manufacture recruitment when retirement owes no players");
var upperBreakout = new BreakoutEvidence(17, .94f, 9, 17, 7, 2, 4, 2, 360, 285, 222);
var academyBreakout = new BreakoutEvidence(16, .91f, 11, 22, 8, 3, 0, 4, 420, 349, 255);
var breakthrough = BreakoutDevelopmentPolicy.Assess(upperBreakout);
Expect(breakthrough.Skill.SkillProgressFraction > topTier.SkillProgressFraction &&
    breakthrough.WeaponProgressFraction > 0 && breakthrough.ReactionProgressFraction > 0 &&
    breakthrough.ClutchProgressFraction > 0,
    "A teenager proving sustained form in stronger events earns faster native development");
Expect(BreakoutDevelopmentPolicy.Assess(academyBreakout) != default,
    "Exceptional academy form can qualify before a top-tier invitation");
Expect(BreakoutDevelopmentPolicy.Assess(academyBreakout with { Mvps = 1 }) == default,
    "Ordinary academy form is not enough to accelerate development");
Expect(BreakoutDevelopmentPolicy.Assess(upperBreakout with { Opponents = 2 }) == default,
    "Repeated series against the same opponents cannot unlock acceleration");
Expect(BreakoutDevelopmentPolicy.Assess(upperBreakout with { RecentImpactSeries = 1 }) == default,
    "A prior hot streak cannot keep paying after form cools");
Expect(BreakoutDevelopmentPolicy.Assess(upperBreakout with { Maps = 4 }) == default,
    "One strong tournament run with a small map sample cannot unlock acceleration");
Expect(BreakoutDevelopmentPolicy.Assess(upperBreakout with { Kills = 220, Deaths = 130 }) == default,
    "A passive high kill-death ratio is insufficient without round impact");
Expect(BreakoutDevelopmentPolicy.Assess(upperBreakout with { Potential = .79f }) == default &&
    BreakoutDevelopmentPolicy.Assess(upperBreakout with { Age = 20 }) == default,
    "Routine senior development and lower ceilings remain on the standard path");
Expect(TalentPolicy.SkillAfterReward(18.6f, .94f, 0f, 20f, breakthrough.Skill) <= 18.80001f,
    "Breakout development respects the individual native ceiling");
Console.WriteLine("39 career people policy checks passed.");
