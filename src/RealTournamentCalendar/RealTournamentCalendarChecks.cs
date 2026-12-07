#if DUALROSTER_TESTING
using DualRoster.CareerQualifiers;
using NativeSchedule = Il2CppSystem.Collections.Generic.List<DataTournament>;
using NativeScheduleView = Il2CppSystem.Collections.Generic.IReadOnlyList<DataTournament>;

namespace DualRoster.RealTournamentCalendar;

internal static class RealTournamentCalendarChecks
{
    internal static void Run()
    {
        Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "isolated save required");
        CheckCatalog();
        CheckAdapter();
        CheckNativeCareer();
        CheckGeneratedSchedule(2027);
        RunFutureSeasons();
        Plugin.Logger.LogInfo("REAL TOURNAMENT CALENDAR CHECKS PASSED");
    }

    internal static void RunFutureSeasons()
    {
        Check(Plugin.TestMode, "isolated save required");
        CheckCatalog();
        foreach (var year in new[] { 2028, 2029 }) CheckGeneratedSchedule(year);
        Plugin.Logger.LogInfo("REAL FUTURE CALENDAR CHECKS PASSED");
    }

    private static void CheckCatalog()
    {
        foreach (var year in new[] { 2026, 2027 })
        {
            var editions = RealTournamentCatalog.ForYear(year);
            Check(editions.Count >= 14 && editions.Count(edition => edition.Tier == TournamentType.Major) == 2,
                $"coverage for {year}");
            Check(editions.All(edition => edition.FinalDay?.Year == year &&
                Uri.TryCreate(edition.Source, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps),
                $"dates and direct sources for {year}");
            Check(editions.Select(edition => edition.Key).Distinct(StringComparer.Ordinal).Count() == editions.Count &&
                editions.Select(edition => edition.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == editions.Count,
                $"unique editions for {year}");
        }
        var season2028 = RealTournamentCatalog.ForYear(2028);
        Check(season2028.Count == 26 && season2028.Count(edition => edition.Tier == TournamentType.Major) == 2,
            "2028 covers 24 organizer events and both Major windows");
        Check(season2028.Single(edition => edition.Key.EndsWith("iem-beijing", StringComparison.Ordinal)).FinalDay ==
            new DateTime(2028, 10, 29), "updated IEM Beijing final date");
        Check(season2028.Count(edition => edition.Key.StartsWith("dr-calendar-2028-pgl-", StringComparison.Ordinal)) == 6,
            "2028 PGL uses the revised six-event schedule");
        Check(RealTournamentCatalog.ForYear(2029).Count == 7, "seven announced 2029 ESL events");
        Check(RealTournamentCatalog.ForYear(2039).Count == 0, "unknown years retain native simulation");
    }

    private static void CheckAdapter()
    {
        var major = new DataTournament { Id = "major-fixture", CupId = "M_0", Name = "World Strike Major", Tier = TournamentType.Major,
            Rating = 4.75f, PrizeFund = 1_234_567, IsLan = true };
        var fixture = new NativeSchedule();
        fixture.Add(major);
        var adapter = new RealTournamentSchedule(fixture);
        var editions = RealTournamentCatalog.ForYear(2026);
        var first = adapter.Apply(editions);
        var second = adapter.Apply(editions);
        Check(first == (editions.Count - 2, 1, 1) && second == (0, editions.Count - 1, 1), "idempotent season coverage with a missing Major");
        Check(major.Id == "major-fixture" && major.CupId == "M_0" && major.Tier == TournamentType.Major &&
            major.PrizeFund == 1_234_567 && major.Rating == 4.75f, "Major ID, tier, rating and prize preserved");

        var imported = new DataTournament
        {
            Id = "original-thunderpick", Name = "Thunderpick World Championship", Tier = TournamentType.T2,
            IsLan = true, Country = "Brazil", City = "Rio de Janeiro", Rating = 2.3f,
        };
        var importedSchedule = new NativeSchedule();
        importedSchedule.Add(imported);
        var thunderpick = editions.Single(edition => edition.Key == "dr-calendar-2026-thunderpick-malta");
        var matched = new RealTournamentSchedule(importedSchedule).Apply(new[] { thunderpick });
        Check(matched == (0, 1, 0) && imported.Id == "original-thunderpick" && imported.Tier == TournamentType.T1 &&
            imported.Country == "Malta" && imported.City == "Attard" && imported.PrizeFund == 1_000_000,
            "the imported Thunderpick is corrected in place without a second edition");
    }

    private static void CheckNativeCareer()
    {
        var year = GlobalValues.CurrentDate.Year;
        var start = new Il2CppSystem.DateTime(year, 1, 1);
        var scheduled = DataTournaments.GetByDateRange(start, start.AddYears(1), null).ToArray();
        CheckScheduledYear(year, scheduled);
    }

    private static void CheckGeneratedSchedule(int year)
    {
        var snapshotDate = GlobalValues.CurrentDate.Ticks;
        var fixture = DataTournamnetTemplates.GetNewTournaments();
        TournamentYearScheduler.ScheduleYear(fixture.Cast<NativeScheduleView>(), year);
        var scheduled = fixture.ToArray().Where(tournament => tournament.HasSchedule).ToArray();
        var engine = TournamentEngine.Instance;
        foreach (var tournament in scheduled)
        {
            var config = engine.GetConfig(tournament.Tier);
            tournament.Setup(config.CalculateMoney(tournament.Rating), config.CalculateeERS(tournament.Rating));
        }
        CheckScheduledYear(year, scheduled);
        Check(GlobalValues.CurrentDate.Ticks == snapshotDate, "next-year fixture did not advance the saved career");
    }

    internal static void CheckMigratedCareer(bool reopen)
    {
        var today = GlobalValues.CurrentDate;
        Check(Plugin.TestMode && today.Year == 2028 && today.Month == 3, "loaded 2028 Phantom fixture");
        var start = new Il2CppSystem.DateTime(2028, 1, 1);
        var scheduled = DataTournaments.GetByDateRange(start, start.AddYears(1), null).ToArray();
        var beijing = scheduled.SingleOrDefault(item => item.Name == "IEM Beijing 2028");
        Check(beijing != null && beijing.DateEnd == new Il2CppSystem.DateTime(2028, 10, 29) &&
            beijing.DateRegistration > today && beijing.State == TournamentState.Upcoming && beijing.Stages.Count > 0,
            "existing career gains IEM Beijing with a native bracket and upcoming registration");
        Check(!scheduled.Any(item => item.CupId == "dr-calendar-2028-blast-1"), "January remains free of backfilled events");
        var majors = scheduled.Where(item => item.Tier == TournamentType.Major).OrderBy(item => item.DateEnd.Ticks).ToArray();
        Check(majors.Length == 2 && majors[0].DateEnd == new Il2CppSystem.DateTime(2028, 6, 18) &&
            majors[1].DateEnd == new Il2CppSystem.DateTime(2028, 12, 10), "upgrade retains both native Majors with the 2028 dates");
        Check(scheduled.Any(item => item.State == TournamentState.Finished && item.MatchIdList.Count > 0),
            "past match history remains available");
        if (!reopen)
        {
            SlotController.AutoSave();
            SaveWriter.Drain();
        }
        Plugin.Logger.LogInfo(reopen ? "REAL CALENDAR UPGRADE RELOAD CHECKS PASSED" : "REAL CALENDAR UPGRADE CHECKS PASSED");
    }

    private static void CheckScheduledYear(int year, DataTournament[] scheduled)
    {
        foreach (var edition in RealTournamentCatalog.ForYear(year))
        {
            var matches = scheduled.Where(tournament => tournament.Name == edition.Name).ToArray();
            Check(matches.Length == 1, $"one native entry for {edition.Name}");
            var tournament = matches[0];
            Check(tournament.Tier == edition.Tier, $"calendar tier for {edition.Name}");
            var finalDay = edition.FinalDay!.Value.Ticks;
            var dateMatches = edition.Key == EclSeason52.EuropeFinals.Key
                ? tournament.DateEnd.Ticks >= finalDay &&
                    tournament.DateQualification.Ticks > EclSeason52.EuropeCups[^1].FinalDay.Ticks
                : tournament.DateEnd.Ticks == finalDay;
            Check(tournament.HasSchedule && tournament.Stages.Count > 0 && dateMatches && tournament.IsLan == edition.IsLan,
                $"native bracket and calendar date for {edition.Name}");
            Check(tournament.DateStart.Ticks < tournament.DateEnd.Ticks &&
                tournament.DateRegistration.Ticks < tournament.DateQualification.Ticks &&
                tournament.DateQualification.Ticks < tournament.DateStart.Ticks,
                $"native registration, qualification and bracket dates are ordered for {edition.Name}");
        }
        Check(scheduled.Count(tournament => tournament.Tier == TournamentType.Major) == 2, "native Major count preserved");
        var counts = scheduled.GroupBy(tournament => tournament.Tier).OrderBy(group => group.Key)
            .Select(group => $"{group.Key}={group.Count()}");
        Plugin.Logger.LogInfo($"NATIVE CALENDAR {year}: {string.Join(", ", counts)}");
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Real tournament calendar: " + label);
        Plugin.Logger.LogInfo("PASS: real tournament calendar " + label);
    }
}
#endif
