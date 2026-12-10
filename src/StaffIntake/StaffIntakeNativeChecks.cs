#if DUALROSTER_TESTING
namespace DualRoster.StaffIntake;

internal static class StaffIntakeNativeChecks
{
    private static string EvidencePath => Path.Combine(MessagePackStorage.PATH, "staff-intake-expected.txt");

    internal static void Run()
    {
        RequireMarkedCopy();
        var date = GlobalValues.CurrentDate;
        var period = StaffIntakePeriod.Containing(DateOnly.FromDateTime(new DateTime(date.Ticks)));
        FeatureChecks.Check(GlobalValues.DataTeam.Id == "Phantom" && date.Year == 2028,
            "the existing Phantom career is loaded");
        var intake = FindIntake(period);
        var psychologist = intake.SingleOrDefault(staff =>
            staff.Role == StaffRole.Psychologist && CountrySpellings.SameCountry(staff.Country, "Poland"));
        FeatureChecks.Check(psychologist != null && !string.IsNullOrWhiteSpace(psychologist.Name) &&
            !string.IsNullOrWhiteSpace(psychologist.Surname) && string.IsNullOrEmpty(psychologist.TeamId) &&
            psychologist.Contract?.IsContract == false && psychologist.Attributes != null && psychologist.PhysicalStatus != null,
            "the active career gains a complete Polish psychologist as a native free agent");
        VerifyStaffScouting(psychologist!);

        var existing = intake.Select(staff => staff.Id).ToArray();
        StaffHiringEventEngine.Instance.NextDay();
        FeatureChecks.Check(existing.SequenceEqual(FindIntake(period).Select(staff => staff.Id)),
            "the real staff day handler does not repeat the same quarterly intake");
        File.WriteAllLines(EvidencePath, existing);
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();

        var nextQuarter = new Il2CppSystem.DateTime(date.Year, (period.Quarter - 1) * 3 + 1, 1).AddMonths(3);
        try
        {
            GlobalValues.CurrentDate = nextQuarter;
            StaffHiringEventEngine.Instance.NextDay();
            var nextPeriod = StaffIntakePeriod.Containing(DateOnly.FromDateTime(new DateTime(nextQuarter.Ticks)));
            FeatureChecks.Check(FindIntake(nextPeriod) is { Length: > 0 and <= 10 },
                "the next quarter produces a fresh bounded intake through the native day handler");
            FeatureChecks.Check(existing.SequenceEqual(FindIntake(period).Select(staff => staff.Id)),
                "new intakes leave the previous quarter's native profiles in place");
        }
        finally { GlobalValues.CurrentDate = date; }
        Plugin.Logger.LogInfo($"STAFF INTAKE NATIVE CHECKS PASSED. New Polish psychologist: {psychologist!.Name} {psychologist.Surname}. Quarter {period.Quarter} field: {intake.Length}.");
    }

    internal static void Reload()
    {
        RequireMarkedCopy();
        var date = DateOnly.FromDateTime(new DateTime(GlobalValues.CurrentDate.Ticks));
        var period = StaffIntakePeriod.Containing(date);
        var expected = File.ReadAllLines(EvidencePath);
        FeatureChecks.Check(expected.Length > 0 && expected.SequenceEqual(FindIntake(period).Select(staff => staff.Id)),
            "native save and reload preserve the original quarterly staff identities");
        NativeStaffIntake.Tick();
        var staff = FindIntake(period);
        FeatureChecks.Check(expected.SequenceEqual(staff.Select(candidate => candidate.Id)),
            "loading the career does not create a duplicate or replacement batch");
        VerifyStaffScouting(staff.Single(candidate =>
            candidate.Role == StaffRole.Psychologist && CountrySpellings.SameCountry(candidate.Country, "Poland")));
        Plugin.Logger.LogInfo("STAFF INTAKE RELOAD CHECKS PASSED");
    }

    private static void VerifyStaffScouting(DataStaff psychologist)
    {
        var menu = MainWindows.Instance;
        menu.SwitchWindows("scouting");
        var scouting = menu._scouting.Cast<ScoutingWindow>();
        scouting.ShowStaffs();
        var staff = scouting._staffScouting;
        var keys = staff._filters.Nation._keyOptions;
        var poland = Enumerable.Range(0, keys.Count).Single(index => CountrySpellings.SameCountry(keys[index], "Poland"));
        staff._filters.Nation._dropdown.value = poland;
        var query = psychologist.Surname;
        staff._searchInput._input.SetTextWithoutNotify(query);
        staff._searchInput.OnInputSubmit(query);
        staff.Renew();
        var rows = staff._views;
        var found = Enumerable.Range(0, rows.Count).Any(index =>
            rows[index].gameObject.activeInHierarchy && rows[index].GetContextUser()?.Id == psychologist.Id);
        FeatureChecks.Check(found, "the normal staff scouting screen can find the candidate with the Poland filter");
    }

    private static DataStaff[] FindIntake(StaffIntakePeriod period)
    {
        var local = Enumerable.Range(0, StaffIntakePolicy.DomesticLimit).Select(slot => period.StaffId(GlobalValues.WorldSeed, true, slot));
        var international = Enumerable.Range(0, StaffIntakePolicy.InternationalLimit).Select(slot => period.StaffId(GlobalValues.WorldSeed, false, slot));
        return local.Concat(international).Select(DataStaffs.Get).OfType<DataStaff>().ToArray();
    }

    private static void RequireMarkedCopy() => FeatureChecks.Check(Plugin.TestMode &&
        File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")), "staff intake runs in a marked career copy");
}
#endif
