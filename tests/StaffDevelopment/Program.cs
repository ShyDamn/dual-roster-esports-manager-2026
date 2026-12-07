using DualRoster.StaffDevelopment;

var september = new DateOnly(2027, 9, 1);
var august = new DateOnly(2027, 8, 1);
var month = new WorkMonth(september);
Require(month.DaysWorked(august, september, 0) == 31, "one complete month of work is counted");
var leave = month.Absence(august.AddDays(3), 7) | month.Absence(august.AddDays(8), 5);
Require(month.DaysWorked(august, september, leave) == 21, "overlapping absences count only once");
Require(month.DaysWorked(august.AddDays(20), september, leave) == 11, "days before joining are excluded");
Require(month.DaysWorked(august, august.AddDays(10), leave) == 3, "days after a contract ends are excluded");
Require(month.DaysWorked(september, september, leave) == 0, "employment starting this month earns nothing last month");
Require(month.DaysWorked(august, september, month.Absence(august.AddDays(-3), 5)) == 29,
    "an absence crossing the month boundary is clipped");
Require(month.DaysWorked(august, september, month.Absence(august.AddDays(28), int.MaxValue)) == 28,
    "very long absences are clipped without overflow");
var cap = StaffExperiencePolicy.Potential("own-test", 33, 10f, 20f);
Require(cap >= 16f && cap <= 18f, "potential stays in the expected native skill band");
Require(cap == StaffExperiencePolicy.Potential("own-test", 33, 10f, 20f), "potential is reproducible");
Require(cap != StaffExperiencePolicy.Potential("other-test", 33, 10f, 20f), "two people can have distinct potential");
Require(cap != StaffExperiencePolicy.Potential("own-test", 34, 10f, 20f), "skill potentials can differ");
var skill = 10f;
var manager = StaffExperiencePolicy.Target(skill, cap, 31, 31, true);
var staff = StaffExperiencePolicy.Target(skill, cap, 31, 31, false);
Require(manager > staff && staff > skill && manager - skill <= .301f, "both gain slowly with extra work for the active manager");
Require(StaffExperiencePolicy.Target(skill, cap, 15, 31, false) < staff, "partial months give less experience");
Require(StaffExperiencePolicy.Target(skill, cap, 13, 31, true) == skill, "very short appointments earn nothing");
Require(StaffExperiencePolicy.Target(cap - .02f, cap, 31, 31, true) == cap, "experience cannot overshoot potential");
Require(StaffExperiencePolicy.Target(cap + .02f, cap, 31, 31, true) == cap + .02f, "an authored skill above potential is kept");
Require(StaffExperiencePolicy.Target(10f, float.NaN, 31, 31, false) == 10f, "invalid potential never changes a skill");
Console.WriteLine("STAFF DEVELOPMENT POLICY CHECKS PASSED (17)");

static void Require(bool condition, string reason)
{
    if (!condition) throw new InvalidOperationException(reason);
}
