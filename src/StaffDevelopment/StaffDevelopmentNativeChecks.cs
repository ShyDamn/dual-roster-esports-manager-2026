#if DUALROSTER_TESTING
using System.Text.Json;
using DualRoster.Shared;

namespace DualRoster.StaffDevelopment;

internal static class StaffDevelopmentNativeChecks
{
    private static string EvidencePath => Path.Combine(MessagePackStorage.PATH, "staff-development-expected.json");

    internal static void Run()
    {
        RequireIsolatedCareer();
        var club = GlobalValues.DataTeam;
        var manager = DataStaffs.GetMyStaffByRole(StaffRole.CEO);
        var coach = DataStaffs.GetMyStaffByRole(StaffRole.Coach);
        var meta = SlotController.GetCurrentMeta();
        FeatureChecks.Check(manager != null && coach != null && club.FullStaff.Contains(manager.Id) &&
            manager.Nick == meta.ManagerNick && manager.Contract?.IsContract != true,
            "the native profile identifies the user's manager even without a staff contract");
        var date = GlobalValues.CurrentDate;
        var boundary = new Il2CppSystem.DateTime(date.Year, date.Month, 1).AddMonths(1);
        var aiTeam = DataTeams.Get("Spirit");
        var ai = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, aiTeam.Id);
        FeatureChecks.Check(ai != null && ai.Contract.IsContract, "the muted career supplies an AI club's employed coach");
        FeatureChecks.Check(DataStaffs.TryGetFreeByRole(StaffRole.Coach, out var free) && free != null,
            "the muted career supplies a free staff agent");

        var managerSkill = Skill(manager, AttributeType.Leadership);
        var coachSkill = OpenSkill(coach);
        var aiSkill = OpenSkill(ai);
        var freeSkill = OpenSkill(free);
        var coachSalary = coach.Salary;
        var managerSalary = manager.Salary;
        var managerProductivity = manager.Attributes.GetValue(AttributeType.Productivity);
        var visibleBefore = manager.GetAttributeLevel(managerSkill.Skill);

        GlobalValues.CurrentDate = boundary;
        StatisticEngine.Instance.OnNextDayHandler();
        CheckGrew(managerSkill, "the native monthly tick improves the player manager's Leadership");
        CheckGrew(coachSkill, "the native monthly tick improves an employed home-club coach");
        CheckGrew(aiSkill, "the same monthly tick improves an employed AI coach");
        FeatureChecks.Check(freeSkill.Read() == freeSkill.Before, "free staff do not gain work experience");
        FeatureChecks.Check(coach.Salary == coachSalary && manager.Salary == managerSalary &&
            manager.Attributes.GetValue(AttributeType.Productivity) == managerProductivity,
            "current salaries and unrelated attributes are preserved");
        var initial = ReadAfter(managerSkill, coachSkill, aiSkill);
        StaffCareerDevelopment.Tick();
        FeatureChecks.Check(initial.SequenceEqual(ReadAfter(managerSkill, coachSkill, aiSkill)),
            "the same in-game month cannot grant work experience twice");

        if (manager.GetAttributeLevel(managerSkill.Skill) == visibleBefore)
        {
            for (var i = 1; i <= 4; i++)
            {
                GlobalValues.CurrentDate = boundary.AddMonths(i);
                StatisticEngine.Instance.OnNextDayHandler();
            }
        }
        FeatureChecks.Check(manager.GetAttributeLevel(managerSkill.Skill) > visibleBefore,
            "growth reaches the whole-number level visible in the existing manager profile");
        CheckTooltip(manager, managerSkill.Skill);
        var final = ReadAfter(managerSkill, coachSkill, aiSkill);
        File.WriteAllText(EvidencePath, JsonSerializer.Serialize(final));
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Plugin.Logger.LogInfo($"STAFF DEVELOPMENT NATIVE CHECKS PASSED. Manager Leadership {managerSkill.Before:0.00} → {managerSkill.Read():0.00}; coach {coachSkill.Skill} {coachSkill.Before:0.00} → {coachSkill.Read():0.00}; AI {aiSkill.Skill} {aiSkill.Before:0.00} → {aiSkill.Read():0.00}.");
    }

    internal static void VerifyReloaded()
    {
        RequireIsolatedCareer();
        var expected = JsonSerializer.Deserialize<SavedSkill[]>(File.ReadAllText(EvidencePath))!;
        foreach (var skill in expected)
        {
            var staff = DataStaffs.Get(skill.Id);
            FeatureChecks.Check(staff.Attributes.GetValue(skill.Skill) == skill.Value &&
                StaffCareerDevelopment.Potential(staff, skill.Skill) == skill.Potential,
                "native career reload preserves an improved skill and its individual potential");
        }
        StaffCareerDevelopment.Tick();
        FeatureChecks.Check(expected.All(skill => DataStaffs.Get(skill.Id).Attributes.GetValue(skill.Skill) == skill.Value),
            "reloading then replaying the recorded month makes no further gains");
        Plugin.Logger.LogInfo("STAFF DEVELOPMENT RELOAD CHECKS PASSED");
    }

    private static void CheckTooltip(DataStaff manager, AttributeType skill)
    {
        var tooltip = AttributeBreakdownTooltip.Build(manager, skill, CloudUi.Texts);
        FeatureChecks.Check(tooltip.Contains(UiText.T("Потенциал навыка", "Skill potential"), StringComparison.Ordinal) &&
            tooltip.Contains(UiText.T("Рост за месяц", "Monthly development"), StringComparison.Ordinal),
            "the native staff attribute tooltip shows potential and the actual month's growth");
    }

    private static StaffSkill Skill(DataStaff staff, AttributeType skill) => new(staff, skill, staff.Attributes.GetValue(skill));

    private static StaffSkill OpenSkill(DataStaff staff) => UserAttributeGroups.StaffTechnical(staff.Role)
        .Where(skill => staff.Attributes.AttributesDictionary.ContainsKey(skill))
        .Select(skill => Skill(staff, skill))
        .MaxBy(value => StaffCareerDevelopment.Potential(staff, value.Skill) - value.Before);

    private static void CheckGrew(StaffSkill skill, string description) => FeatureChecks.Check(skill.Read() > skill.Before &&
        skill.Read() <= StaffCareerDevelopment.Potential(skill.Staff, skill.Skill), description);

    private static SavedSkill[] ReadAfter(params StaffSkill[] skills) => skills.Select(skill => new SavedSkill(skill.Staff.Id,
        skill.Skill, skill.Read(), StaffCareerDevelopment.Potential(skill.Staff, skill.Skill))).ToArray();

    private static void RequireIsolatedCareer() => FeatureChecks.Check(Plugin.TestMode &&
        File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")), "staff development uses an isolated native career");

    private readonly record struct StaffSkill(DataStaff Staff, AttributeType Skill, float Before)
    {
        internal float Read() => Staff.Attributes.GetValue(Skill);
    }

    private sealed record SavedSkill(string Id, AttributeType Skill, float Value, float Potential);
}
#endif
