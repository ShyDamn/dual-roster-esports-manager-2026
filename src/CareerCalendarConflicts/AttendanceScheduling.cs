using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster.CareerCalendarConflicts;

internal static class AttendanceScheduling
{
    internal const string RussianPostponed = "PR-мероприятие перенесено";
    internal const string EnglishPostponed = "PR activity postponed";

    internal static bool BookOrDefer(AttendType activity)
    {
        if (GlobalValues.DataTeam is not { } team || string.IsNullOrEmpty(SlotController.CurrentSlot)) return true;
        var today = Today;
        var duration = UserEventEngine.GetAttendDays(activity);
        var conflict = NativeAttendanceCalendar.Conflict(team, today, duration);
        if (conflict == null) return true;

        if (PendingLetters(team).Any(item => item.Request.Activity == (int)activity &&
                new DateTime(item.Email.Date.Ticks).Date == today)) return false;
        var request = new DeferredAttendance((int)activity, NativeAttendanceCalendar.FirstClearStart(team, today.AddDays(1), duration));
        var letter = CreateLetter(team, UiText.T(RussianPostponed, EnglishPostponed),
            UiText.T($"В расписании состава есть {CommitmentLabel(conflict)}. Мероприятие начнётся в первый свободный период. Сейчас деньги не списаны.",
                $"The roster already has {CommitmentLabel(conflict)}. The activity will start in the first clear window. No payment has been made."));
        letter.BodyAfterContent = AttendanceLetterText.Pending(request, IsRussian(letter));
        DataEmails.Add(letter);
        return false;
    }

    internal static void StartDeferred()
    {
        if (GlobalValues.DataTeam is not { } team || UserEventEngine.Instance is not { } events ||
            string.IsNullOrEmpty(SlotController.CurrentSlot)) return;
        var today = Today;
        var item = PendingLetters(team).Where(entry => new DateTime(entry.Email.Date.Ticks).Date <= today &&
                !(entry.Request.StartsOn > today)).OrderBy(entry => entry.Email.Date.Ticks).FirstOrDefault();
        if (item.Email == null || !HasPrManager(team)) return;
        var activity = (AttendType)item.Request.Activity;
        var duration = UserEventEngine.GetAttendDays(activity);
        var russian = IsRussian(item.Email);
        var attending = AttendingPlayers(team).ToArray();
        if (attending.Length > 0 || NativeAttendanceCalendar.Conflict(team, today, duration) != null)
        {
            var nextDay = attending.Select(player => player.PhysicalStatus.Current)
                .Select(history => new DateTime(history.Date.Ticks).Date.AddDays(history.Duration))
                .Append(today.AddDays(1)).Max();
            var startsOn = NativeAttendanceCalendar.FirstClearStart(team, nextDay, duration);
            if (startsOn != item.Request.StartsOn)
            {
                item.Email.BodyAfterContent = AttendanceLetterText.Pending(item.Request with { StartsOn = startsOn }, russian);
                item.Email.IsRead = false;
            }
            return;
        }

        // Keep the consumed marker in the same native save as the original call's PR and finances.
        // An exception may leave some original effects applied, so a failed call must never be replayed.
        item.Email.BodyAfterContent = AttendanceLetterText.Started((int)activity, today, russian);
        try { events.SetAttendTeam(activity); }
        catch
        {
            item.Email.BodyAfterContent = AttendanceLetterText.Failed((int)activity, russian);
            throw;
        }
    }

    internal static void ProtectFixtures()
    {
        if (GlobalValues.DataTeam is not { } main || string.IsNullOrEmpty(SlotController.CurrentSlot)) return;
        var today = Today;
        foreach (var team in new[] { main, main.GetAcademyTeam() })
        {
            if (team == null || team.IsDisbanded) continue;
            var attending = AttendingPlayers(team).ToArray();
            if (attending.Length == 0 || NativeAttendanceCalendar.Conflict(team, today, 1) is not { } conflict) continue;
            EndAttendance(team, attending, conflict);
        }
    }

    internal static void ProtectCurrentMatch(DataMatch? match)
    {
        if (match is not { IsMatchOver: false } || new DateTime(match.Date.Ticks).Date != Today ||
            GlobalValues.DataTeam is not { } main) return;
        foreach (var team in new[] { main, main.GetAcademyTeam() })
        {
            if (team == null || team.IsDisbanded || NativeAttendanceCalendar.ForMatch(team, match) is not { } conflict) continue;
            var attending = AttendingPlayers(team).ToArray();
            if (attending.Length > 0) EndAttendance(team, attending, conflict);
        }
    }

    private static void EndAttendance(DataTeam team, DataPlayer[] attending, CalendarCommitment conflict)
    {
        var interrupted = attending.Any(player => !player.PhysicalStatus.CheckChangeStatus());
        foreach (var player in attending)
            player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.AttendanceEnd, 0);
        if (!interrupted) return;
        DataEmails.Add(CreateLetter(team, UiText.T("Команда вернулась с PR-мероприятия", "Players released from PR activity"),
            UiText.T($"Оставшееся время мероприятия отменено из-за {CommitmentLabel(conflict)}. Игроки доступны составу. Повторного списания нет.",
                $"The remaining activity time was cancelled because of {CommitmentLabel(conflict)}. The players are available to play. No additional payment was made.")));
    }

    internal static IEnumerable<(DataEmail Email, DeferredAttendance Request)> PendingLetters(DataTeam team)
    {
        var inbox = DataEmails.Emails;
        if (inbox == null) yield break;
        for (var index = 0; index < inbox.Count; index++)
        {
            var letter = inbox[index];
            if (letter is not { IsIncoming: true, Content: null } ||
                letter.Author?.AuthorId != team.Id || letter.Subject is not (RussianPostponed or EnglishPostponed)) continue;
            if (AttendanceLetterText.TryReadPending(letter.BodyAfterContent, IsRussian(letter), out var request))
                yield return (letter, request);
        }
    }

    private static bool IsRussian(DataEmail letter) => letter.Subject == RussianPostponed;

    private static bool HasPrManager(DataTeam team) =>
        team.GetAllStaffs()?.ToArray().Any(member => member?.Role == StaffRole.PrManager) == true;

    private static IEnumerable<DataPlayer> AttendingPlayers(DataTeam team)
    {
        var players = team.GetMainSquadThenBench();
        if (players == null) yield break;
        for (var index = 0; index < players.Count; index++)
        {
            var player = players[index];
            if (player is { Retired: false } && player.TeamId == team.Id &&
                player.PhysicalStatus is { CurrentStatus: PhysicalStatusType.OnEvent } status &&
                status.Current?.Reason == PhysicalStatusChangeReason.AttendanceStart)
                yield return player;
        }
    }

    private static DataEmail CreateLetter(DataTeam team, string subject, string body)
    {
        var author = new EmailAuthor { Type = EmailAuthorType.Team, AuthorId = team.Id, Name = team.Name };
        var email = new DataEmail(author, true);
        email.Initialize();
        email.Date = GlobalValues.CurrentDate;
        email.Subject = subject;
        email.BodyBeforeContent = body;
        email.IsActive = false;
        return email;
    }

    private static string CommitmentLabel(CalendarCommitment conflict)
    {
        var date = conflict.FirstDay.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(conflict.EventName) ? UiText.T($"матч {date}", $"a match on {date}")
            : $"{conflict.EventName} ({date})";
    }

    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static void Warn(Exception error) => Plugin.Logger.LogWarning($"PR calendar conflict: {error.Message}");
}

[HarmonyPatch(typeof(UserEventEngine), nameof(UserEventEngine.SetAttendTeam))]
internal static class AttendanceBookingPatch
{
    private static bool Prefix(AttendType type)
    {
        try { return AttendanceScheduling.BookOrDefer(type); }
        catch (Exception error)
        {
            AttendanceScheduling.Warn(error);
            return false;
        }
    }
}

[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.NextDayDate))]
internal static class DailyAttendanceCalendarPatch
{
    private static void Postfix()
    {
        try { AttendanceScheduling.ProtectFixtures(); }
        catch (Exception error) { AttendanceScheduling.Warn(error); }
    }
}

[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.CheckForEvents))]
internal static class AttendanceMatchProtectionPatch
{
    private static void Prefix()
    {
        try
        {
            AttendanceScheduling.ProtectFixtures();
            // Native status recovery has finished by this stage of normal and fast calendar progression.
            AttendanceScheduling.StartDeferred();
        }
        catch (Exception error) { AttendanceScheduling.Warn(error); }
    }
}

[HarmonyPatch(typeof(RosterRules.DeclaredMatchRosters), nameof(RosterRules.DeclaredMatchRosters.Begin))]
internal static class AttendanceBeforeDeclaredRosterPatch
{
    private static void Prefix(DataMatch? match)
    {
        try { AttendanceScheduling.ProtectCurrentMatch(match); }
        catch (Exception error) { AttendanceScheduling.Warn(error); }
    }
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.FastSimulation))]
internal static class AttendanceBeforeFastSimulationPatch
{
    [HarmonyPriority(Priority.First)]
    internal static void Prefix()
    {
        try { AttendanceScheduling.ProtectCurrentMatch(GlobalValues.CurrentMatch); }
        catch (Exception error) { AttendanceScheduling.Warn(error); }
    }
}
