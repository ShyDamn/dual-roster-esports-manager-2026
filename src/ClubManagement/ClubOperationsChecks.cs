#if DUALROSTER_TESTING
namespace DualRoster.ClubManagement;

internal static class ClubOperationsChecks
{
    private const string TestSlot = "club-operations-expected";

    internal static void Run()
    {
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        FeatureChecks.Check(academy != null, "club operations fixture has an academy");
        FeatureChecks.FreeRosters(main, academy);
        var today = AcademyOperations.Today;
        var (baseline, wallets) = ClubBudgetForecast.Build(ReportScope.Club, today);
        FeatureChecks.Check(wallets.Length == 2 && baseline.Opening == (long)DataFinances.Club.TotalBudget + DataFinances.Academy.TotalBudget,
            "forecast cash reconciles with both native wallets");
        FeatureChecks.Check(baseline.At(30).Payroll > 0 && baseline.At(90).Payroll >= baseline.At(30).Payroll, "forecast includes native active contracts");
        var academyBalance = DataFinances.Academy;
        academyBalance.OperationalBudget = Math.Max(academyBalance.OperationalBudget, 500_000);
        academyBalance.MarketingBudget = Math.Max(academyBalance.MarketingBudget, 500_000);
        var beforeRent = academyBalance.OperationalBudget;
        FeatureChecks.Check(AcademyOperations.RentFacility(academy) == null, "rent an academy training centre");
        FeatureChecks.Check(academyBalance.OperationalBudget == beforeRent - AcademyOperations.LeasePrice
            && AcademyOperations.FacilityEnd(academyBalance) == today.AddDays(30), "one native operating debit and exact lease end");
        FeatureChecks.Check(AcademyOperations.RentFacility(academy) != null && academyBalance.OperationalBudget == beforeRent - AcademyOperations.LeasePrice,
            "repeat action cannot charge a second lease");
        var coach = Assign(main, academy, StaffRole.Coach);
        _ = Assign(main, academy, StaffRole.PrManager);
        var players = academy.GetMainSquadPlayers();
        FeatureChecks.Check(players.Count >= 5, "academy has five starters");
        foreach (var player in players)
        {
            player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
            player.PrRating = 0;
        }
        var beforePr = academyBalance.MarketingBudget;
        var beforeMainPr = main.PRRating;
        var prResult = AcademyOperations.RunPrEvent(academy);
        FeatureChecks.Check(prResult == null, "run academy media day: " + prResult);
        FeatureChecks.Check(academyBalance.MarketingBudget == beforePr - AcademyOperations.PrPrice
            && players[0].PrRating > 0 && main.PRRating == beforeMainPr, "PR and debit apply to the academy only");
        FeatureChecks.Check(AcademyOperations.RunPrEvent(academy) != null, "PR cooldown blocks duplicate activity");
        FeatureChecks.Check(PlayerAvailability.Physical(players[0]).Length > 0 && PlayerAvailability.Morale(players[0]).Length > 0, "status panel reads native attributes");
        File.WriteAllText(Path.Combine(MessagePackStorage.PATH, TestSlot), coach.Id);
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Plugin.Logger.LogInfo("CLUB OPERATIONS WRITE PASSED");
    }

    private static DataStaff Assign(DataTeam main, DataTeam academy, StaffRole role)
    {
        var own = DataStaffs.GetByRoleAndTeam(role, academy.Id);
        if (own != null) return own;
        var staff = DataStaffs.GetByRoleAndTeam(role, main.Id);
        if (staff == null)
        {
            FeatureChecks.Check(DataStaffs.TryGetFreeByRole(role, out staff) && staff != null, $"fixture finds {role}");
            main.AddUser(staff);
            staff.Contract.IsContract = true;
        }
        staff.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
        var result = AcademyOperations.AssignStaff(main, academy, role);
        FeatureChecks.Check(result == null && staff.TeamId == academy.Id, $"native ownership transfers {role}: {result}");
        return staff;
    }

    internal static void Reload()
    {
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        var coachId = File.ReadAllText(Path.Combine(MessagePackStorage.PATH, TestSlot));
        FeatureChecks.Check(DataStaffs.GetByRoleAndTeam(StaffRole.Coach, academy.Id)?.Id == coachId, "academy keeps its coach through a fresh career load");
        FeatureChecks.Check(AcademyOperations.FacilityEnd(DataFinances.Academy) > AcademyOperations.Today, "academy lease survives native save and reload");
        Plugin.Logger.LogInfo("CLUB OPERATIONS RELOAD PASSED");
    }

    internal static void Lineups()
    {
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        FeatureChecks.Check(academy != null, "lineup fixture has an academy");
        FeatureChecks.FreeRosters(main, academy);
        var all = DataPlayers.List;
        var count = all.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        var roster = new List<DataPlayer>();
        foreach (var player in academy.GetMainSquadPlayers()) roster.Add(player);
        for (var i = 0; i < count && roster.Count < 10; i++)
        {
            var player = all[i];
            if (player == null || player.Retired || roster.Any(x => x.Id == player.Id)) continue;
            if (player.TeamId != academy.Id)
            {
                if (!string.IsNullOrEmpty(player.TeamId)) continue;
                academy.AddUser(player);
            }
            roster.Add(player);
        }
        FeatureChecks.Check(roster.Count == 10, "fixture can field two disjoint academy lineups");
        foreach (var player in roster) player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
        academy.ERS = 10_000;
        var events = DataTournaments.GetByDateRange(GlobalValues.CurrentDate.AddDays(12), GlobalValues.CurrentDate.AddDays(150), null);
        FeatureChecks.Check(events.Count >= 2, "fixture has scheduled tournaments");
        var first = events[0];
        var second = events[1];
        foreach (var tournament in new[] { first, second })
        {
            tournament.Tier = TournamentType.T3;
            tournament.IsLan = false;
            tournament.State = TournamentState.Registration;
            tournament.DateEnd = GlobalValues.CurrentDate.AddDays(30);
            tournament.RemoveParticipant(main.Id);
            tournament.RemoveParticipant(academy.Id);
        }
        var one = roster.Take(5).Select(x => x.Id).ToArray();
        var two = roster.Skip(5).Take(5).Select(x => x.Id).ToArray();
        var firstError = AcademyEntries.Register(first, academy, one);
        FeatureChecks.Check(firstError == null, "first separate academy entry: " + firstError);
        FeatureChecks.Check(AcademyEntries.Register(second, academy, one) != null, "overlapping event rejects a shared player");
        var secondError = AcademyEntries.Register(second, academy, two);
        FeatureChecks.Check(secondError == null && Rules.Registered(first, academy) && Rules.Registered(second, academy),
            "two disjoint entries coexist: " + secondError);

        var teams = DataTeams.List;
        var opponent = Enumerable.Range(0, teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count)
            .Select(i => teams[i]).First(x => x != null && !Rules.IsPlayerTeam(x) && x.MainSquad?.Count >= 5);
        var before = academy.MainSquad.Pointer;
        var match = new DataMatch(academy, opponent, second, TypeMatch.TRAINING, SeriesType.Bo1, GlobalValues.CurrentDate);
        FeatureChecks.Check(AcademyEntries.ForMatch(match)?.Players.SequenceEqual(two) == true, "native match resolves its nominated lineup");
        MatchesEngine.Instance.ProccesAIMatch(match, false);
        FeatureChecks.Check(match.IsMatchOver && academy.MainSquad.Pointer == before, "native academy simulation restores the default lineup");
        FeatureChecks.Check(match.MapStats?.Count > 0 && two.All(id => match.MapStats[0].PlayerStats.ContainsKey(id)),
            "the five nominated academy players appear in the match statistics");
        var batchMatch = new DataMatch(academy, opponent, second, TypeMatch.TRAINING, SeriesType.Bo1, GlobalValues.CurrentDate.AddDays(1));
        var batch = new Il2CppSystem.Collections.Generic.List<DataMatch>();
        batch.Add(batchMatch);
        MatchesEngine.Instance.ProcessAIMatches(batch);
        FeatureChecks.Check(batchMatch.IsMatchOver && batchMatch.MapStats?.Count == 1 && two.All(id => batchMatch.MapStats[0].PlayerStats.ContainsKey(id)),
            "the native daily batch simulates the nominated five exactly once");
        File.WriteAllLines(Path.Combine(MessagePackStorage.PATH, "academy-lineup-expected"), new[] { first.Id, second.Id }.Concat(one).Concat(two));
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Plugin.Logger.LogInfo("ACADEMY LINEUP CHECKS PASSED");
    }

    internal static void LineupsReload()
    {
        var data = File.ReadAllLines(Path.Combine(MessagePackStorage.PATH, "academy-lineup-expected"));
        var academy = GlobalValues.DataTeam.GetAcademyTeam();
        var first = DataTournaments.Get(data[0]);
        var second = DataTournaments.Get(data[1]);
        FeatureChecks.Check(first != null && second != null && Rules.Registered(first, academy) && Rules.Registered(second, academy),
            "both simultaneous academy entries persist after a fresh process");
        FeatureChecks.Check(AcademyEntries.Players(first, academy)?.SequenceEqual(data.Skip(2).Take(5)) == true &&
            AcademyEntries.Players(second, academy)?.SequenceEqual(data.Skip(7).Take(5)) == true, "each tournament keeps the correct nominated five after reload");
        TournamentEngine.Instance.UnregisterPlayer(second, academy);
        FeatureChecks.Check(AcademyEntries.Players(second, academy) == null && Rules.Registered(first, academy), "withdrawal removes only the selected lineup");
        Plugin.Logger.LogInfo("ACADEMY LINEUP RELOAD PASSED");
    }

    internal static void Generation()
    {
        var before = DevelopmentDiagnostics.CaptureWorld();
        var ids = before.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        GlobalValues.CurrentDate = new Il2CppSystem.DateTime(2039, 7, 1);
        DevelopmentDiagnostics.SetPopulationCorrectionOverride(true);
        var applications = DevelopmentDiagnostics.PopulationCorrectionApplications;
        var originalShare = PlayerGeneration._wonderkidPercent;
        RetirementRoll.BirthsOwed = 0;
        PlayerGeneration.Instance.ChecForCreateEvent();
        FeatureChecks.Check(DevelopmentDiagnostics.PopulationCorrectionApplications == applications, "population option does not create unowed births");
        RetirementRoll.BirthsOwed = 6;
        try { PlayerGeneration.Instance.ChecForCreateEvent(); }
        finally { DevelopmentDiagnostics.SetPopulationCorrectionOverride(null); }
        FeatureChecks.Check(DevelopmentDiagnostics.PopulationCorrectionApplications == applications + 1 && PlayerGeneration._wonderkidPercent == originalShare,
            "underrepresented youth cohort uses the bounded native correction for this batch only");
        var newcomers = DevelopmentDiagnostics.CaptureWorld().Where(x => !ids.Contains(x.Id)).ToArray();
        FeatureChecks.Check(newcomers.Length == 6 && RetirementRoll.BirthsOwed == 0, "native generator replaces six queued retirements in July 2039");
        Plugin.Logger.LogInfo("2039 generated age/year: " + string.Join(", ", newcomers.Select(x => $"{x.Age}/{DataPlayers.Get(x.Id).BirthDate.Year}")));
        FeatureChecks.Check(newcomers.All(x => x.Age is > 0 and <= 29 && DataPlayers.Get(x.Id).BirthDate.Year >= 2010) &&
            newcomers.Select(x => x.Id).Distinct().Count() == 6,
            "2039 native generator creates distinct age-appropriate rookies");
        var report = ScoutingReport.Build(GlobalValues.DataTeam, GlobalValues.DataTeam.GetAcademyTeam());
        FeatureChecks.Check(report != null, "scouting report builds on a late-career date");
        Plugin.Logger.LogInfo("2039 GENERATOR CHECKS PASSED");
    }
}
#endif
