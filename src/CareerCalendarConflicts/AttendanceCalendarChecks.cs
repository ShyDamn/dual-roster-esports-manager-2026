#if DUALROSTER_TESTING
using DualRoster.CareerPeople;
using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster.CareerCalendarConflicts;

internal static class AttendanceCalendarChecks
{
    private static readonly DateTime ActivityDay = new(2027, 8, 2);
    private static readonly DateTime IemStart = new(2027, 8, 7);

    internal static void Run()
    {
        RequireCopy();
        var team = GlobalValues.DataTeam;
        var augustMatches = MatchStorage.GetByDateRange(MatchParticipation.NativeDate(IemStart),
            MatchParticipation.NativeDate(IemStart.AddDays(2)), null);
        var owned = augustMatches.ToArray().Where(match => (match.Team1Id == team.Id || match.Team2Id == team.Id) &&
            (DataTournaments.Get(match.TournamentId)?.Name.Contains("IEM", StringComparison.OrdinalIgnoreCase) ?? false)).ToArray();
        var days = owned.Select(match => new DateTime(match.Date.Ticks).Date).ToHashSet();
        FeatureChecks.Check(owned.Length >= 2 && days.Contains(IemStart) && days.Contains(IemStart.AddDays(1)),
            "the marked Phantom save contains its own IEM matches on August 7 and August 8");

        var established = owned.Select(MatchEvidence).ToArray();
        var main = team.GetMainSquadPlayers().ToArray();
        FeatureChecks.Check(main.Length == 5 && main.All(player => player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Active),
            "the current saved five have completed their original PR activity");
        var history = main.Select(player => player.PhysicalStatus.History.Count).ToArray();
        var reputation = main.Select(player => player.PrRating).ToArray();
        var payments = DataFinances.Club.Transactions.Count;
        CheckFutureOnlineBooking(team);

        SetDate(ActivityDay);
        UiText.LanguageProvider = () => "ru";
        UserEventEngine.Instance.SetAttendTeam(AttendType.week);
        UserEventEngine.Instance.SetAttendTeam(AttendType.week);
        var queued = AttendanceScheduling.PendingLetters(team).Single(item =>
            new DateTime(item.Email.Date.Ticks).Date == ActivityDay && item.Request.Activity == (int)AttendType.week);
        FeatureChecks.Check(queued.Request.StartsOn is { } planned && planned > IemStart.AddDays(1) &&
            queued.Email.BodyAfterContent.Contains(AttendanceLetterText.FormatDate(planned), StringComparison.Ordinal),
            "the native PR choice is deferred once and the inbox names its clear start date");
        FeatureChecks.Check(DataFinances.Club.Transactions.Count == payments &&
            history.SequenceEqual(main.Select(player => player.PhysicalStatus.History.Count)) &&
            reputation.SequenceEqual(main.Select(player => player.PrRating)),
            "deferral leaves native PR, finances and existing status history unchanged");
        Plugin.Logger.LogInfo("DEFERRED PR DATE " + AttendanceLetterText.FormatDate(queued.Request.StartsOn!.Value));
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();

        VerifyOngoingActivity(team, main, IemStart);
        VerifyOngoingActivity(team, main, IemStart.AddDays(1));
        VerifyFastMatchGuard(team, main, owned[0]);
        FeatureChecks.Check(DataFinances.Club.Transactions.Count == payments &&
            established.SequenceEqual(owned.Select(MatchEvidence)),
            "releasing players for both official days changes neither the original finance history nor match results");
        Plugin.Logger.LogInfo("ATTENDANCE CALENDAR CHECKS PASSED");
    }

    internal static void VerifyReloaded()
    {
        RequireCopy();
        var team = GlobalValues.DataTeam;
        var queued = AttendanceScheduling.PendingLetters(team).Single(item =>
            new DateTime(item.Email.Date.Ticks).Date == ActivityDay && item.Request.Activity == (int)AttendType.week);
        FeatureChecks.Check(queued.Request.StartsOn is { } planned &&
            NativeAttendanceCalendar.Conflict(team, planned, 7) == null,
            "the native inbox preserves the deferred activity and a clear week after reload");
        SetDate(queued.Request.StartsOn!.Value);
        var originalPayments = DataFinances.Club.Transactions.Count;
        AttendanceScheduling.StartDeferred();
        var paid = DataFinances.Club.Transactions.Count;
        var starters = team.GetMainSquadPlayers().ToArray();
        FeatureChecks.Check(starters.All(player => player.PhysicalStatus.CurrentStatus == PhysicalStatusType.OnEvent) &&
            !AttendanceScheduling.PendingLetters(team).Any(item => item.Email.Pointer == queued.Email.Pointer),
            "the original native PR starts on the reserved date and its inbox entry is consumed");
        AttendanceScheduling.StartDeferred();
        FeatureChecks.Check(paid >= originalPayments && paid <= originalPayments + 1 &&
            DataFinances.Club.Transactions.Count == paid,
            "replaying the date after the booked activity starts never posts a duplicate native transaction");
        Plugin.Logger.LogInfo("ATTENDANCE CALENDAR RELOAD CHECKS PASSED");
    }

    private static void CheckFutureOnlineBooking(DataTeam team)
    {
        var now = GlobalValues.CurrentDate;
        var events = DataTournaments.GetByDateRange(now.AddDays(8), now.AddDays(90), null).ToArray();
        var online = events.FirstOrDefault(tournament => !tournament.IsLan && tournament.Participants != null &&
            tournament.State == TournamentState.Upcoming && !tournament.Participants.ContainsKey(team.Id) &&
            tournament.DateStart.Ticks > now.AddDays(7).Ticks &&
            NativeAttendanceCalendar.Conflict(team, new DateTime(tournament.DateStart.Ticks), 1) == null);
        FeatureChecks.Check(online != null, "the copied calendar has an unrelated future online event");
        var day = new DateTime(online.DateStart.Ticks).Date;
        try
        {
            online.AddParticipant(team.Id);
            FeatureChecks.Check(NativeAttendanceCalendar.Conflict(team, day, 1) != null,
                "an entered future online event blocks a PR week before its matches have been created");
        }
        finally { online.Participants.Remove(team.Id); }
    }

    private static void VerifyOngoingActivity(DataTeam team, DataPlayer[] starters, DateTime matchDay)
    {
        SetDate(matchDay.AddDays(-2));
        foreach (var player in starters.Take(4)) player.PhysicalStatus.SetAttend(7);
        var ill = starters[4];
        ill.PhysicalStatus.SetStatus(PhysicalStatusType.Injured, PhysicalStatusChangeReason.Injury, 5);
        SetDate(matchDay);
        AttendanceScheduling.ProtectFixtures();
        var emails = DataEmails.Emails.Count;
        AttendanceScheduling.ProtectFixtures();
        FeatureChecks.Check(starters.Take(4).All(player => player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Active) &&
            ill.PhysicalStatus.CurrentStatus == PhysicalStatusType.Injured && DataEmails.Emails.Count == emails &&
            NativeAttendanceCalendar.Conflict(team, matchDay, 1) != null,
            $"existing PR attendees return for their own {matchDay:yyyy-MM-dd} match while an injury and notification count are preserved");
        ill.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
    }

    private static void VerifyFastMatchGuard(DataTeam team, DataPlayer[] starters, DataMatch archived)
    {
        var fastSimulation = AccessTools.Method(typeof(MatchesEngine), nameof(MatchesEngine.FastSimulation));
        FeatureChecks.Check(fastSimulation != null && Harmony.GetPatchInfo(fastSimulation)?.Prefixes.Any(patch =>
                patch.PatchMethod.DeclaringType == typeof(AttendanceBeforeFastSimulationPatch) && patch.priority == Priority.First) == true,
            "the PR guard is installed before native fast simulation");
        var day = IemStart.AddDays(2);
        var upcoming = MatchStorage.GetByDateRange(MatchParticipation.NativeDate(day),
            MatchParticipation.NativeDate(day.AddDays(1)), null).ToArray().FirstOrDefault(match =>
                !match.IsMatchOver && new DateTime(match.Date.Ticks).Date == day &&
                NativeAttendanceCalendar.ForMatch(team, match) != null);
        var rival = archived.Team1Id == team.Id ? archived.Team2 : archived.Team1;
        var probe = upcoming ?? new DataMatch(team, rival, DataTournaments.Get(archived.TournamentId),
            archived.Type, SeriesType.Bo1, MatchParticipation.NativeDate(day));
        var held = GlobalValues.CurrentMatch;
        try
        {
            SetDate(day);
            GlobalValues.CurrentMatch = probe;
            starters[0].PhysicalStatus.SetAttend(7);
            starters[1].PhysicalStatus.SetStatus(PhysicalStatusType.Injured, PhysicalStatusChangeReason.Injury, 5);
            AttendanceBeforeFastSimulationPatch.Prefix();
            FeatureChecks.Check(starters[0].PhysicalStatus.CurrentStatus == PhysicalStatusType.Active &&
                starters[1].PhysicalStatus.CurrentStatus == PhysicalStatusType.Injured && !probe.IsMatchOver,
                "the fast match guard releases PR attendance before a current official fixture while preserving injury and match state");
        }
        finally
        {
            GlobalValues.CurrentMatch = held;
            starters[1].PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
        }
    }

    private static (int maps, bool over, bool technical) MatchEvidence(DataMatch match) =>
        (match.MapStats.Count, match.IsMatchOver, match.ByTechicalIssue);

    private static void SetDate(DateTime day) => GlobalValues.CurrentDate = MatchParticipation.NativeDate(day);

    private static void RequireCopy() => FeatureChecks.Check(Plugin.TestMode &&
        File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
        "the PR calendar test is limited to a marked save copy");
}
#endif
