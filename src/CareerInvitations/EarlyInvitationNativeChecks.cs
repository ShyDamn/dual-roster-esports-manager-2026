#if DUALROSTER_TESTING
using System.Diagnostics.CodeAnalysis;
using DualRoster.RegionalVrs;

namespace DualRoster.CareerInvitations;

internal static class EarlyInvitationNativeChecks
{
    internal static void Run()
    {
        Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-fresh-career")),
            "test uses a new isolated career");
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        Check(academy != null, "career has both rosters");
        var today = GlobalValues.CurrentDate;
        var all = DataTournaments.GetByDateRange(today, today.AddDays(370), null).ToArray();
        var major = all.Where(tournament => tournament.Tier == TournamentType.Major && tournament.State == TournamentState.Upcoming)
            .MinBy(tournament => tournament.DateStart.Ticks);
        Check(major != null, "calendar has a future native Major");
        var window = InvitationSchedule.ForMajor(new(major.DateStart.Ticks), new(major.DateRegistration.Ticks));
        var conflicted = NativeRegionalMajor.CurrentRosterTable().First(roster => !Rules.IsPlayerTeam(DataTeams.Get(roster.Id)));
        var competing = all.Where(tournament => tournament.Tier == TournamentType.T1).MinBy(tournament =>
            Math.Abs(tournament.DateEnd.Ticks - major.DateStart.Ticks));
        Check(competing != null, "calendar has a normal event for the conflict fixture");
        competing.DateEnd = major.DateStart.AddDays(1);
        competing.AddParticipant(conflicted.Id);

        var engine = TournamentEngine.Instance;
        NativeRegionalMajor.TestInviteStanding = row => row.Id == main.Id ? row with { Standing = -3 } :
            row.Id == academy.Id ? row with { Standing = -2 } : row.Id == conflicted.Id ? row with { Standing = -1 } : row;
        try
        {
            GlobalValues.CurrentDate = new Il2CppSystem.DateTime(window.Opens.Ticks);
            DataTournaments.RefreshActiveTournamentsCache(true);
            engine.CheckEvents();
        }
        finally { NativeRegionalMajor.TestInviteStanding = null; }

        Check(major.State == TournamentState.Upcoming && !Rules.Registered(major, main), "advanced invitations preserve the native start state");
        var saved = RegionalMajorStore.Active()!.EarlyInvitations[major.Id];
        var regional = RegionalMajorStore.Active()!.Registrations[major.Id];
        Check(saved.Snapshot == window.Opens.Ticks && saved.Deadline == window.Deadline.Ticks, "the native date captures VRS at the published cutoff");
        Check(regional.Plan()?.Initial.Count == 32 && !regional.Candidates.Any(roster => roster.Id == conflicted.Id),
            "an AI calendar collision has a full replacement field within regional quotas");
        CheckDirectReplacement(major, DataTeams.Get(conflicted.Id));

        var letters = Letters(major);
        Check(letters.Length == 2 && letters.All(letter => letter.IsActive), "native inbox receives two early active invitations");
        var primary = letters.Select(Invitations.Content).First(content => content?.ForAcademy == false);
        Check(primary != null && Invitations.State(primary, false).Interactable && Invitations.State(primary, true).Interactable,
            "both replies are available in the native letter before registration");
        MainWindows.Instance.SwitchWindows("tournament", major, false);
        var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
        var deadline = new DateTime(saved.Deadline).ToString("dd.MM.yyyy");
        Check(overview != null && overview._description.text.Contains(deadline, StringComparison.Ordinal),
            "native tournament overview shows the same reply deadline as the inbox");
        Check(EarlyInvites.TryGetInvitedCore(major, main)?.Count == 5, "player transfers can see the exact frozen five");

        Invitations.Register(primary, false);
        Invitations.Decline(letters[0]);
        Check(saved.Accepted(main) && saved.Replies.TryGetValue(academy.Id, out var academyAccepts) && !academyAccepts,
            "declining unanswered invitations keeps a previously accepted roster");
        Check(!Rules.Registered(major, main), "an early reply does not create a live registration prematurely");
        RegionalMajorStore.ReloadForTest();
        Check(RegionalMajorStore.Active()?.EarlyInvitations[major.Id].Accepted(main) == true, "reply survives state reload");

        GlobalValues.CurrentDate = major.DateRegistration;
        DataTournaments.RefreshActiveTournamentsCache(true);
        engine.CheckEvents();
        Check(major.State == TournamentState.Registration && Rules.Registered(major, main) && !Rules.Registered(major, academy),
            "native registration opens with only the explicitly accepted roster");
        Check(Letters(major).Length == 2, "the native registration does not send duplicate invitation letters");
        Plugin.Logger.LogInfo("EARLY INVITATION AND AI NATIVE CHECKS PASSED");
    }

    private static void CheckDirectReplacement(DataTournament target, DataTeam booked)
    {
        var previous = AiTournamentSelectionScope.Event;
        var nativeTier = target.Tier;
        var nativeState = target.State;
        try
        {
            target.Tier = TournamentType.T2;
            target.State = TournamentState.Registration;
            Check(AiTournamentCalendar.SupportsGenericField(target), "ordinary event uses the native direct picker");
            var calendar = new AiTournamentCalendar(target);
            Check(calendar.ShouldDecline(booked, DataTeams.GetFullSquadERSPlace(booked)),
                "an ordinary native event evaluates the AI team's actual overlapping booking");
            var bookedClub = Rules.SeatKey(booked);
            var reserves = NativeRegionalMajor.CurrentRosterTable().Select(roster => DataTeams.Get(roster.Id))
                .Where(team => team != null && !Rules.IsPlayerTeam(team) && Rules.SeatKey(team) != bookedClub &&
                    !calendar.ShouldDecline(team, DataTeams.GetFullSquadERSPlace(team)))
                .DistinctBy(Rules.SeatKey).Take(2).ToArray();
            Check(reserves.Length == 2, "native direct field can be filled from distinct available organizations");
            var input = new Il2CppSystem.Collections.Generic.List<DataTeam>();
            input.Add(reserves[0]);
            input.Add(booked);
            input.Add(reserves[1]);
            AiTournamentSelectionScope.Event = target;
            var replacement = TournamentEngine.PickTeamsWithoutOrgDuplicates(input, 1, 1);
            Check(replacement.Count == 1 && replacement[0].Id == reserves[1].Id,
                "ordinary native decline takes the next available roster from the same ranking band");
        }
        finally
        {
            AiTournamentSelectionScope.Event = previous;
            target.State = nativeState;
            target.Tier = nativeTier;
        }
    }

    private static DataEmail[] Letters(DataTournament tournament) => DataEmails.Emails.ToArray().Where(email =>
        email.IsIncoming && Invitations.Content(email)?.TournamentData?.Id == tournament.Id).ToArray();

    private static void Check([DoesNotReturnIf(false)] bool passed, string behavior)
    {
        if (!passed) throw new InvalidOperationException("Early invitations: " + behavior);
        Plugin.Logger.LogInfo("PASS: early invitations " + behavior);
    }
}
#endif
