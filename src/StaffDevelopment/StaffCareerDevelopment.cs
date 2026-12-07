using HarmonyLib;

namespace DualRoster.StaffDevelopment;

internal sealed class StaffCareerDevelopment
{
    private static readonly object MonthLock = new();
    private static readonly AttributeType[] ManagerSkills =
    {
        AttributeType.Communication, AttributeType.FinancialLiteracy, AttributeType.Leadership,
        AttributeType.Vision, AttributeType.Delegation, AttributeType.PublicImage
    };
    private readonly DateOnly _boundary;
    private readonly DateOnly _careerStart;
    private readonly WorkMonth _month;
    private readonly string? _managerId;

    private StaffCareerDevelopment(DateOnly boundary, DateOnly careerStart)
    {
        _boundary = boundary;
        _careerStart = careerStart;
        _month = new WorkMonth(boundary);
        _managerId = DataStaffs.GetMyStaffByRole(StaffRole.CEO)?.Id;
    }

    internal static void Tick()
    {
        var today = Day(GlobalValues.CurrentDate.Ticks);
        var started = Day(GlobalValues.StartGameDate.Ticks);
        var slot = SlotController.CurrentSlot;
        if (today.Day != 1 || today <= started || today.Year < 2 || GlobalValues.IsTutorial ||
            GlobalValues.DataTeam == null || string.IsNullOrEmpty(slot) || slot.Any(c => c is < '0' or > '9')) return;

        var path = Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"staff-development-{GlobalValues.WorldSeed}.json");
        lock (MonthLock)
        {
            var development = new StaffCareerDevelopment(today, started);
            var plan = new StaffMonthJournal(path).ReadOrCreate(today.DayNumber, development.Prepare);
            var changed = 0;
            foreach (var reward in plan.Rewards)
                if (development.Apply(reward)) changed++;
            if (changed != 0) Plugin.Logger.LogInfo($"Career experience advanced {changed} members of staff on {today:yyyy-MM-dd}.");
        }
    }

    internal static float Potential(DataStaff staff, AttributeType skill) => StaffExperiencePolicy.Potential(staff.Id,
        (int)skill, staff.Attributes.GetValue(AttributeType.Productivity), Attributes.MaxValue);

    internal static IEnumerable<AttributeType> TechnicalSkills(StaffRole role) => role == StaffRole.CEO
        ? ManagerSkills : UserAttributeGroups.StaffTechnical(role);

    private StaffMonthPlan Prepare()
    {
        var plans = new List<StaffCareerReward>();
        var staff = DataStaffs.List;
        if (staff == null) throw new InvalidOperationException("Staff list is not loaded.");
        var count = staff.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataStaff>>().Count;
        for (var i = 0; i < count; i++)
            if (Prepare(staff[i]) is { } reward) plans.Add(reward);
        return new StaffMonthPlan(_boundary.DayNumber, plans.ToArray());
    }

    private StaffCareerReward? Prepare(DataStaff? staff)
    {
        if (staff?.Attributes?.AttributesDictionary == null || EmploymentOf(staff) is not { } job) return null;
        var days = _month.DaysWorked(job.Joined, job.Ends, Absences(staff));
        if (days < 14) return null;
        var targets = new List<StaffSkillTarget>();
        foreach (var skill in TechnicalSkills(staff.Role))
        {
            if (!staff.Attributes.AttributesDictionary.ContainsKey(skill)) continue;
            var current = staff.Attributes.GetValue(skill);
            var target = StaffExperiencePolicy.Target(current, Potential(staff, skill), days, _month.Length, job.Manager);
            if (target > current) targets.Add(new StaffSkillTarget((int)skill, target));
        }
        return targets.Count == 0 ? null : new StaffCareerReward(staff.Id, job.Team, job.Joined.DayNumber, targets.ToArray());
    }

    private bool Apply(StaffCareerReward reward)
    {
        var staff = DataStaffs.Get(reward.StaffId);
        if (staff?.Attributes?.AttributesDictionary == null || EmploymentOf(staff) is not { } job ||
            job.Team != reward.TeamId || job.Joined.DayNumber != reward.Joined) return false;

        var changed = false;
        foreach (var target in reward.Skills)
        {
            var skill = (AttributeType)target.Skill;
            if (!TechnicalSkills(staff.Role).Contains(skill) || !staff.Attributes.AttributesDictionary.ContainsKey(skill)) continue;
            var before = staff.Attributes.GetValue(skill);
            var limit = Math.Min(target.Value, Potential(staff, skill));
            if (limit <= before || !float.IsFinite(limit)) continue;
            staff.Attributes.SetValue(skill, limit, false, false);
            changed = true;
        }
        return changed;
    }

    private Employment? EmploymentOf(DataStaff staff)
    {
        if (string.IsNullOrEmpty(staff.Id) || string.IsNullOrEmpty(staff.TeamId)) return null;
        var team = DataTeams.Get(staff.TeamId);
        if (team == null || team.IsDisbanded || team.FullStaff?.Contains(staff.Id) != true) return null;
        if (staff.Id == _managerId && team.Id == GlobalValues.TeamId)
            return new Employment(team.Id, _careerStart, _boundary, true);

        var contract = staff.Contract;
        if (contract?.IsContract != true) return null;
        var joined = Day(Math.Max(contract.StartDate.Ticks, GlobalValues.StartGameDate.Ticks));
        var ends = contract.EndDate.Ticks == 0 ? _boundary : Day(contract.EndDate.Ticks);
        return new Employment(team.Id, joined, ends, false);
    }

    private uint Absences(DataStaff staff)
    {
        var history = staff.PhysicalStatus?.History;
        if (history == null) return 0;
        uint days = 0;
        for (var i = 0; i < history.Count; i++)
        {
            var absence = history[i];
            if (absence == null || absence.Status is not (PhysicalStatusType.Injured or PhysicalStatusType.Sick or PhysicalStatusType.Vacation)) continue;
            days |= _month.Absence(Day(absence.Date.Ticks), absence.Duration);
        }
        return days;
    }

    private static DateOnly Day(long ticks) => DateOnly.FromDateTime(new DateTime(ticks));

    private sealed record Employment(string Team, DateOnly Joined, DateOnly Ends, bool Manager);
}

[HarmonyPatch(typeof(StatisticEngine), nameof(StatisticEngine.OnNextDayHandler))]
internal static class StaffCareerDayPatch
{
    private static void Postfix()
    {
        try { StaffCareerDevelopment.Tick(); }
        catch (Exception exception) { Plugin.Logger.LogWarning($"Monthly staff development was skipped: {exception.Message}"); }
    }
}
