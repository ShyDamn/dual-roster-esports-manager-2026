using UnityEngine;
using TeamList = Il2CppSystem.Collections.Generic.List<DataTeam>;
using TeamSet = Il2CppSystem.Collections.Generic.HashSet<string>;

namespace DualRoster;

// Only executed by the isolated test launcher; never changes a real tournament.
internal static class RuntimeChecks
{
    internal static void Run()
    {
#if DUALROSTER_TESTING
        var advanced = Environment.GetEnvironmentVariable("DUALROSTER_ADVANCED_CAREER_CHECKS");
        if (advanced == "native-phantom-epl-playoff-travel") { TournamentFormats.EplPlayoffTravelNativeChecks.Run(); return; }
        if (advanced == "native-phantom-tournament-match-day") { TournamentFormats.TournamentMatchDayNativeChecks.Run(); return; }
        if (advanced == "native-phantom-tournament-editions") { TournamentFormats.EditionNativeChecks.Run(); return; }
        if (advanced == "native-phantom-atlanta-qualifiers") { CareerQualifiers.AtlantaNativeChecks.Run(); return; }
        if (advanced == "native-phantom-tournament-overhaul")
        {
            var failures = new List<Exception>();
            foreach (var check in new Action[] { CareerQualifiers.AtlantaNativeChecks.Run,
                         TournamentFormats.TournamentMatchDayNativeChecks.Run, TournamentFormats.EditionNativeChecks.Run })
            {
                try { check(); }
                catch (Exception error)
                {
                    Plugin.Logger.LogWarning($"{check.Method.Name}: {error}");
                    failures.Add(error);
                }
            }
            if (failures.Count > 0) throw new AggregateException(failures);
            Plugin.Logger.LogInfo("TOURNAMENT OVERHAUL NATIVE CHECKS PASSED");
            return;
        }
        if (advanced == "native-phantom-branding") { ClubBranding.ClubBrandingChecks.Run(); return; }
        if (advanced == "native-phantom-branding-reload") { ClubBranding.ClubBrandingChecks.Reload(); return; }
        if (advanced == "native-phantom-real-calendar-upgrade" || advanced == "native-phantom-real-calendar-upgrade-reload")
        {
            RealTournamentCalendar.RealTournamentCalendarChecks.CheckMigratedCareer(advanced.EndsWith("-reload", StringComparison.Ordinal));
            return;
        }
        if (advanced == "native-phantom-real-calendar") { RealTournamentCalendar.RealTournamentCalendarChecks.RunFutureSeasons(); return; }
        if (advanced == "native-phantom-vrs-team") { RegionalVrs.NativeRegionalVrsChecks.RunTeamMenu(); return; }
        if (advanced == "native-phantom-vrs-impact") { RegionalVrs.VrsImpactNativeChecks.Run(); return; }
        if (advanced == "native-phantom-major-entry") { RegionalVrs.NativeMajorEntryChecks.Run(); return; }
        if (advanced == "native-phantom-national-youth") { NationalYouth.NationalYouthNativeChecks.Run(); return; }
        if (advanced == "native-phantom-loan-recall") { LoanRecall.LoanRecallNativeChecks.Run(); return; }
        if (advanced == "native-phantom-event-loan") { EventLoans.EventLoanNativeChecks.Run(); return; }
        if (advanced == "native-phantom-lan-visas") { LanVisas.NativeVisaChecks.Run(); return; }
        if (advanced == "native-phantom-staff-intake") { StaffIntake.StaffIntakeNativeChecks.Run(); return; }
        if (advanced == "native-phantom-staff-intake-reload") { StaffIntake.StaffIntakeNativeChecks.Reload(); return; }
        if (advanced == "native-phantom-compatibility") { CheckUpdatedCareer(); return; }
        if (advanced == "native-phantom-updated-regressions")
        {
            CheckUpdatedCareer();
            NationalYouth.NationalYouthNativeChecks.Run();
            RegionalVrs.NativeMajorEntryChecks.Run();
            Plugin.Logger.LogInfo("UPDATED GAMEPLAY REGRESSION CHECKS PASSED");
            return;
        }
        if (advanced == "native-phantom-academy-ers-dump")
        {
            AcademyVrs.AcademyErsDiagnostics.Run();
            Plugin.Logger.LogInfo("ACADEMY ERS DIAGNOSTICS COMPLETE");
            return;
        }
        if (advanced == "native-phantom-sponsors") { SponsorMarket.SponsorMarketChecks.Run(); return; }
        if (advanced == "native-phantom-travel") { FinanceChecks.CheckEconomyBookings(); return; }
        if (advanced == "native-phantom-scout") { ScoutAssignments.ScoutAssignmentChecks.Run(); return; }
        if (advanced == "native-phantom-mobility") { CareerMobility.MobilityNativeChecks.Run(); return; }
        if (advanced == "native-phantom-epl-inbox") { InboxReplyNativeChecks.CheckEplInbox(); return; }
        if (advanced == "native-phantom-lawsuit-inbox") { InboxReplyNativeChecks.CheckLawsuitInbox(); return; }
        if (advanced == "native-phantom-quick-match") { QuickMatchOvertime.QuickMatchOvertimeNativeChecks.Run(); return; }
        if (advanced == "native-phantom-staff") { StaffMarket.StaffMarketChecks.Run(); return; }
        if (advanced == "native-phantom-staff-development") { StaffDevelopment.StaffDevelopmentNativeChecks.Run(); return; }
        if (advanced == "native-phantom-staff-development-reload") { StaffDevelopment.StaffDevelopmentNativeChecks.VerifyReloaded(); return; }
        if (advanced == "native-phantom-coach") { CoachStandIns.CoachStandInNativeChecks.Run(); return; }
        if (advanced == "native-phantom-coach-reload") { CoachStandIns.CoachStandInNativeChecks.RunReload(); return; }
        if (advanced == "native-phantom-career-calendar-conflicts") { CareerCalendarConflicts.AttendanceCalendarChecks.Run(); return; }
        if (advanced == "native-phantom-career-calendar-conflicts-reload") { CareerCalendarConflicts.AttendanceCalendarChecks.VerifyReloaded(); return; }
        if (advanced == "native-phantom-discovery") { TournamentDiscovery.NativeTournamentDiscoveryChecks.Run(); return; }
        if (advanced == "native-phantom-tournament-layout") { TournamentDiscovery.NativeTournamentDiscoveryChecks.RunLayout(); return; }
        if (advanced == "native-phantom-march") { TournamentDiscovery.NativeTournamentDiscoveryChecks.RunMarch(); return; }
        if (advanced == "native-phantom-vacation") { CareerPeople.VacationReturnChecks.Run(); return; }
        if (advanced == "native-phantom-vacation-reload") { CareerPeople.VacationReturnChecks.VerifyReloaded(); return; }
        if (advanced == "native-phantom-home")
        {
            MainWindows.Instance.SwitchWindows("home");
            var verifyNavigation = RealTournamentCalendar.LoadedTournamentRepairChecks.Run();
            UiPreviewChecks.Begin(() => Plugin.Logger.LogInfo("PHANTOM HOME NATIVE CHECKS PASSED"), verifyNavigation);
            return;
        }
        if (advanced?.StartsWith("native-", StringComparison.Ordinal) == true) { NativeCareerUiChecks.Run(advanced); return; }
        if (advanced is "continuous" or "continuous-reload" or "continuous-resume") { ContinuousCareerChecks.Begin(advanced); return; }
        if (advanced == "calendar-profile") { ContinuousCareerChecks.ProfileSavedDay(); return; }
        if (advanced is "journey" or "tournament")
        {
            UiPreviewChecks.BeginJourney(advanced == "tournament");
            return;
        }
        if (advanced == "aging") { AgingProgressionChecks.Run(); return; }
        if (advanced == "academy-db") { WorldAcademyChecks.Run(); return; }
        if (advanced == "academy-starting-five") { WorldAcademyChecks.VerifyStartingFive(); return; }
        if (advanced == "workshop-academies") { WorldWorkshopAcademyChecks.Run(); return; }
        if (advanced == "real-tournament-calendar") { RealTournamentCalendar.RealTournamentCalendarChecks.Run(); return; }
        if (advanced == "regional-vrs") { RegionalVrs.NativeRegionalVrsChecks.Run(); return; }
        if (advanced == "early-invites") { CareerInvitations.EarlyInvitationNativeChecks.Run(); return; }
        if (advanced == "automatic-roster") { RosterRules.AutomaticRosterNativeChecks.Run(); return; }
        if (advanced == "linked-qualifiers") { CareerQualifiers.LinkedQualifierNativeChecks.Run(); return; }
        if (advanced == "career-people") { CareerPeople.CareerPeopleChecks.Run(); return; }
        if (advanced == "new-portrait") { IdentityMedia.IdentityMediaChecks.CaptureNewPortrait(); return; }
        if (advanced is "local-kit" or "local-kit-preview") { IdentityMedia.LocalKitChecks.Run(advanced == "local-kit-preview"); return; }
#endif
        if (Environment.GetEnvironmentVariable("DUALROSTER_IDENTITY_MESSAGING_CHECKS") == "1")
        {
            IdentityMessaging.IdentityMessagingChecks.Run();
            return;
        }
        if (Environment.GetEnvironmentVariable("DUALROSTER_IDENTITY_ACADEMY_CHECKS") == "1")
        {
            IdentityAcademies.IdentityAcademyChecks.Run();
            return;
        }
        if (Environment.GetEnvironmentVariable("DUALROSTER_MEDIA_CHECKS") == "1")
        {
            IdentityMedia.IdentityMediaChecks.Run();
            return;
        }
        if (Environment.GetEnvironmentVariable("DUALROSTER_CLUB_MENU_CHECKS") == "1")
        {
            ClubManagement.ClubMenuChecks.Run();
            return;
        }
        if (Environment.GetEnvironmentVariable("DUALROSTER_BOUNTY_CHECKS") == "1")
        {
            Bounty.BountyRuntimeChecks.Run();
            return;
        }
        if (Environment.GetEnvironmentVariable("DUALROSTER_OPEN_CUPS_CHECKS") == "1")
        {
            OpenCups.OpenCupsNativeChecks.Run();
            return;
        }
        if (Environment.GetEnvironmentVariable("DUALROSTER_SPONSOR_CHECKS") is { Length: > 0 } sponsor)
        {
            if (sponsor == "reload") SponsorObligations.SponsorObligationsChecks.Reload();
            else SponsorObligations.SponsorObligationsChecks.Run();
            return;
        }
        if (Environment.GetEnvironmentVariable("DUALROSTER_MAP_ROTATION_CHECKS") is { Length: > 0 } mapRotation)
        {
            if (mapRotation == "reload") MapRotation.MapRotationRuntimeChecks.Reload();
            else MapRotation.MapRotationRuntimeChecks.Run();
            return;
        }
        var preview = Environment.GetEnvironmentVariable("DUALROSTER_UI_PREVIEW");
        if (!string.IsNullOrEmpty(preview)) { FeatureChecks.Preview(preview); return; }
        var pathway = Environment.GetEnvironmentVariable("DUALROSTER_PATHWAY_CHECKS");
        if (pathway == "write") { AcademyPathway.AcademyPathwayChecks.Run(); return; }
        if (pathway == "reload") { AcademyPathway.AcademyPathwayChecks.Reload(); return; }
        if (Environment.GetEnvironmentVariable("DUALROSTER_LAN_CHECKS") == "1") { LanBudgetRuntimeChecks.Run(); return; }
        if (Environment.GetEnvironmentVariable("DUALROSTER_CIRCUIT_CHECKS") == "1") { Circuit.CircuitRuntimeChecks.Run(); return; }
        if (Environment.GetEnvironmentVariable("DUALROSTER_ROSTER_RULES_CHECKS") == "1") { RosterRules.TournamentRosterRuleRuntimeChecks.Run(); return; }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DUALROSTER_IDENTITY_SOURCE"))) { Identity.IdentityDataChecks.Export(); return; }
        if (Environment.GetEnvironmentVariable("DUALROSTER_IDENTITY_CHECKS") == "1") { Identity.IdentityDataChecks.Verify(); return; }
        var clubOperations = Environment.GetEnvironmentVariable("DUALROSTER_CLUB_OPERATIONS");
        if (clubOperations == "write") { ClubManagement.ClubOperationsChecks.Run(); return; }
        if (clubOperations == "reload") { ClubManagement.ClubOperationsChecks.Reload(); return; }
        if (clubOperations == "lineups") { ClubManagement.ClubOperationsChecks.Lineups(); return; }
        if (clubOperations == "lineups-reload") { ClubManagement.ClubOperationsChecks.LineupsReload(); return; }
        if (clubOperations == "generation") { ClubManagement.ClubOperationsChecks.Generation(); return; }
        var longRun = Environment.GetEnvironmentVariable("DUALROSTER_LONGRUN");
        if (longRun == "run") { LongRunChecks.Begin(); return; }
        if (longRun == "resume") { LongRunChecks.Resume(); return; }
        if (Environment.GetEnvironmentVariable("DUALROSTER_FEATURE_CHECKS") == "1") { FeatureChecks.Run(); return; }
        if (Environment.GetEnvironmentVariable("DUALROSTER_FINANCE_DIAG") == "1")
        { FinanceChecks.Diagnose(); FinanceChecks.Run(); FinanceChecks.CheckStickerPayments(); return; }
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        if (academy == null) throw new InvalidOperationException("The test career needs an academy.");
        Check(MessagePackStorage.PATH.Contains("save-snapshot", StringComparison.OrdinalIgnoreCase), "save isolation");
        var teams = new TeamList();
        teams.Add(main); teams.Add(academy); teams.Add(main);
        var selected = TournamentEngine.PickTeamsWithoutOrgDuplicates(teams, 0, 3);
        Check(selected.Count == 2 && selected[0].Id == main.Id && selected[1].Id == academy.Id,
            "both rosters kept; duplicate roster rejected");
        Check(TournamentEngine.PickTeamsWithoutOrgDuplicates(teams, 0, 1).Count == 1, "participant cap preserved");
        Check(TournamentEngine.PickTeamsWithoutOrgDuplicates(teams, 1, 1)[0].Id == academy.Id, "rank skip preserved");
        var seats = new TeamSet();
        Check(TournamentEngine.TryClaimOrgSeat(main, seats) && TournamentEngine.TryClaimOrgSeat(academy, seats)
            && !TournamentEngine.TryClaimOrgSeat(main, seats), "independent organization seats");
        var t = new DataTournament { Id = "dualroster-test", State = TournamentState.Registration, Tier = TournamentType.Major };
        t.AddParticipant(main.Id); t.AddParticipant(academy.Id);
        Check(t.IsParticipant && t.IsAcademyParticipant, "both registration flags");
        TournamentEngine.Instance.UnregisterPlayer(t, academy);
        Check(t.IsParticipant && !t.IsAcademyParticipant, "cancel academy keeps main");
        t.AddParticipant(academy.Id);
        TournamentEngine.Instance.UnregisterPlayer(t, main);
        Check(!t.IsParticipant && t.IsAcademyParticipant, "cancel main keeps academy");
        t.AddParticipant(main.Id);
        MessagePackStorage.Save("DualRosterTest", t);
        Check(MessagePackStorage.TryLoad<DataTournament>("DualRosterTest", out var roundTrip)
            && roundTrip.IsParticipant && roundTrip.IsAcademyParticipant, "MessagePack save/load retains both rosters");
        Plugin.Logger.LogInfo("RUNTIME CHECKS PASSED");
        if (Environment.GetEnvironmentVariable("DUALROSTER_TEST_FIXTURE") == "1") PrepareFixture(main, academy);
    }

    private static void CheckUpdatedCareer()
    {
        var team = GlobalValues.DataTeam;
        Check(Plugin.TestMode && string.Equals(SlotController.CurrentSlot, "88197", StringComparison.Ordinal),
            "the isolated Phantom career is loaded");
        Check(team is { Id: "Phantom", IsDisbanded: false } && team.GetAcademyTeam() is { IsDisbanded: false },
            "the original club and academy are available after migration");
        var original = team!.MainSquad;
        var standIn = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var id in original) standIn.Add(id);
        try
        {
            RosterRules.NativeMainSquad.SetWithoutNotification(team, standIn);
            Check(team.MainSquad.Pointer == standIn.Pointer, "the updated native field supports a temporary match lineup");
        }
        finally { RosterRules.NativeMainSquad.SetWithoutNotification(team, original); }
        Check(team.MainSquad.Pointer == original.Pointer, "the permanent lineup survives the temporary change");
        MainWindows.Instance.SwitchWindows("squad");
        Check(MainWindows.Instance._currentWindow?.TryCast<SquadWindow>() != null,
            "the updated client opens the native squad view");
        MainWindows.Instance.SwitchWindows("tournaments");
        Check(MainWindows.Instance._currentWindow?.TryCast<Tournaments>() != null,
            "the updated client opens the native tournament view");
        var day = new DateTime(GlobalValues.CurrentDate.Ticks);
        Plugin.Logger.LogInfo($"UPDATED CAREER CHECKS PASSED: date={day:yyyy-MM-dd}, club={team!.Name}.");
    }

    private static void PrepareFixture(DataTeam main, DataTeam academy)
    {
        var marker = Path.Combine(MessagePackStorage.PATH, ".fixture-created");
        if (File.Exists(marker)) return;
        Plugin.Logger.LogInfo($"Test rankings: main {DataTeams.GetFullSquadERSPlace(main)}, academy {DataTeams.GetFullSquadERSPlace(academy)}");
        DataTournament? major = null;
        var tournaments = DataTournaments.GetByDateRange(GlobalValues.CurrentDate.AddDays(-30), GlobalValues.CurrentDate.AddDays(365), null);
        for (int i = 0; i < tournaments.Count; i++)
        {
            var candidate = tournaments[i];
            if (candidate.State != TournamentState.Finished)
            {
                if (Rules.Registered(candidate, main)) candidate.RemoveParticipant(main.Id);
                if (Rules.Registered(candidate, academy)) candidate.RemoveParticipant(academy.Id);
                if (major == null && candidate.Tier == TournamentType.Major) major = candidate;
            }
        }
        if (major == null) throw new InvalidOperationException("No future Major found in the test copy.");
        major.State = TournamentState.Registration;
        major.DateEnd = GlobalValues.CurrentDate.AddDays(20);
        major.Name = "Dual Roster Test Major";
        var content = new TournamentRegistrationContent(major, false);
        Check(content.CanRegisterMainTeam() && content.CanRegisterAcademyTeam(), "both rosters eligible independently");
        var engine = TournamentEngine.Instance;
        engine.RegisterPlayer(major, main);
        Check(content.CanRegisterAcademyTeam(), "main registration does not block academy");
        engine.RegisterPlayer(major, academy);
        Check(major.IsParticipant && major.IsAcademyParticipant, "native RegisterPlayer retains both rosters");
        var sample = new Il2CppSystem.Collections.Generic.List<DataTournament>(); sample.Add(major);
        SlotController.MigrateAutoSeatedUserAcademy(sample.Cast<Il2CppSystem.Collections.Generic.IEnumerable<DataTournament>>());
        Check(major.IsParticipant && major.IsAcademyParticipant, "load migration preserves academy");
        engine.UnregisterPlayer(major, main);
        Check(content.CanRegisterMainTeam(), "academy registration does not block main");
        engine.RegisterPlayer(major, main);
        Check(major.IsParticipant && major.IsAcademyParticipant, "reverse registration order");
        engine.UnregisterPlayer(major, academy);
        engine.UnregisterPlayer(major, main);
        CheckInvitations(major, main, academy);
        SlotController.AutoSave();
        File.WriteAllText(marker, major.Id);
        Plugin.Logger.LogInfo($"TEST FIXTURE READY: {major.Id}; open Dual Roster Test Major. Only the snapshot was changed.");
    }

    private static void CheckInvitations(DataTournament t, DataTeam main, DataTeam academy)
    {
        var contents = new[] { new TournamentRegistrationContent(t, false), new TournamentRegistrationContent(t, true) };
        var emails = new List<DataEmail>();
        foreach (var content in contents)
        {
            var email = new DataEmail(new EmailAuthor { Type = EmailAuthorType.Tournament, AuthorId = t.Id, Name = t.Name }, true, content);
            email.Initialize();
            email.Subject = content.ForAcademy ? "Dual Roster · приглашение академии" : "Dual Roster · приглашение основы";
            DataEmails.Emails.Add(email);
            emails.Add(email);
        }
        for (int letter = 0; letter < 2; letter++)
        for (int reverse = 0; reverse < 2; reverse++)
        {
            t.RemoveParticipant(main.Id); t.RemoveParticipant(academy.Id);
            Invitations.SyncAll();
            var actions = contents[letter].Actions.Cast<TournamentEmailActions>();
            Check(actions.GetConfirmState().Visible && actions.GetConfirmState().Interactable
                && actions.GetCancelState().Visible && actions.GetCancelState().Interactable,
                $"letter {letter}: two enabled roster buttons");
            if (reverse == 0) actions.Confirm(); else actions.Cancel();
            Check(Rules.Registered(t, reverse == 0 ? main : academy)
                && !Rules.Registered(t, reverse == 0 ? academy : main), "email first click registers intended roster only");
            Check(emails.All(e => e.IsActive), "both invitations remain active after first registration");
            Check((reverse == 0 ? actions.GetCancelState() : actions.GetConfirmState()).Interactable,
                "second email button stays enabled");
            Check(!contents[letter].CheckForMessage().Message.Contains("другой состав"), "no sibling-roster rejection message");
            if (reverse == 0) actions.Cancel(); else actions.Confirm();
            Check(t.IsParticipant && t.IsAcademyParticipant, $"letter {letter}, order {reverse}: native email actions register both");
            var count = t.Participants.Count;
            actions.Confirm(); actions.Cancel();
            Check(t.Participants.Count == count && !actions.GetConfirmState().Interactable
                && !actions.GetCancelState().Interactable, "repeat email clicks are inert");
            Check(emails.All(e => !e.IsActive), "invitations complete after both registrations");
        }
        MessagePackStorage.Save("DualRosterEmailTournamentTest", t);
        Check(MessagePackStorage.TryLoad<DataTournament>("DualRosterEmailTournamentTest", out var loaded)
            && loaded.IsParticipant && loaded.IsAcademyParticipant, "email registrations survive save/load");
        t.RemoveParticipant(main.Id); t.RemoveParticipant(academy.Id);
        t.State = TournamentState.Finished;
        contents[0].Actions.Confirm(); contents[1].Actions.Cancel();
        Check(!t.IsParticipant && !t.IsAcademyParticipant, "closed tournament rejects stale email actions");
        t.State = TournamentState.Registration;
        Invitations.SyncAll();
        Check(emails.All(e => e.IsActive), "cancelled rosters restore invitation activity");
        DeclineChecks.Run(t, emails, main, academy);
        Plugin.Logger.LogInfo("EMAIL CHECKS PASSED: both letters, both orders, duplicate clicks, closed tournament, save/load.");
    }

    private static void Check(bool ok, string check)
    {
        if (!ok) throw new InvalidOperationException(check);
        Plugin.Logger.LogInfo($"PASS: {check}");
    }
}
