using DualRoster.Shared;

namespace DualRoster.CareerPeople;

internal static class RestRequests
{
    internal const string RussianSubject = "Просьба о короткой паузе";
    internal const string EnglishSubject = "Request for a short break";
    private const string RussianPlanned = "Отдых согласован с ";
    private const string EnglishPlanned = "Rest agreed from ";

    internal static bool IsRequest(DataEmail? email) => email is { IsIncoming: true, Content: null } &&
        email.Author?.Type == EmailAuthorType.Player && email.Subject is RussianSubject or EnglishSubject;

    internal static bool CanReply(DataEmail email) => IsRequest(email) && email.IsActive && email.BodyAfterContent is null or "";

    internal static void Tick(DateTime today)
    {
        var main = GlobalValues.DataTeam;
        if (main == null || DataEmails.Emails == null) return;
        var requests = Requests().ToArray();
        foreach (var request in requests) ProcessExisting(request, today);
        if (today.DayOfYear % 3 != 0) return;
        var squads = new[] { main, main.GetAcademyTeam() };
        var squadIds = squads.Where(team => team != null && !team.IsDisbanded).Select(team => team.Id).ToHashSet();
        var played = MatchParticipation.OfficialSeries(today.AddDays(1 - RestPolicy.ObservationDays), today)
            .Where(match => squadIds.Contains(match.Team1Id) || squadIds.Contains(match.Team2Id)).ToArray();
        foreach (var squad in squads)
            if (squad != null && !squad.IsDisbanded) RequestForSquad(squad, played, requests, today);
    }

    internal static void Answer(DataEmail email, bool approve, DateTime today)
    {
        if (!CanReply(email)) return;
        var player = ResolvePlayer(email);
        if (player == null || today > DateOf(email).AddDays(RestPolicy.ReplyDays))
        {
            Finish(email, Message(email, "Срок ответа истёк.", "The reply deadline has passed."));
            return;
        }
        if (!approve)
        {
            Finish(email, Message(email, "Пауза отложена.", "The break was deferred."));
            return;
        }

        var gap = FindGap(player.TeamId, today.AddDays(1));
        if (!gap.HasValue)
        {
            Finish(email, Message(email, "В ближайшие две недели нет трёх свободных дней подряд.",
                "There are no three consecutive free days in the next two weeks."));
            return;
        }
        Schedule(email, gap.Value);
    }

    internal static DataEmail Create(DataPlayer player, RestReason reason, DateTime today)
    {
        var email = new DataEmail(EmailAuthorFactory.Create(player), true);
        email.Initialize();
        email.Date = MatchParticipation.NativeDate(today);
        email.Subject = UiText.T(RussianSubject, EnglishSubject);
        email.Greetings = UiText.T("Привет, тренер!", "Hi coach,");
        email.BodyBeforeContent = reason == RestReason.LowMorale
            ? UiText.T("Последние матчи дались тяжело. Можно взять три дня передышки, когда будет свободное место в календаре?",
                "The last few matches have been tough. Could I take three days off when there's a gap in the calendar?")
            : UiText.T("Матчи пошли один за другим. Можно взять три дня отдыха в ближайшей паузе между турнирами?",
                "Matches have been coming thick and fast. Could I take three days off during the next gap between events?");
        email.BodyAfterContent = "";
        email.Closing = "";
        email.IsActive = true;
        DataEmails.Add(email);
        return email;
    }

    private static void RequestForSquad(DataTeam squad, IReadOnlyCollection<DataMatch> matches, DataEmail[] requests, DateTime today)
    {
        var players = new List<DataPlayer>();
        foreach (var player in squad.GetMainSquadThenBench())
            if (player != null) players.Add(player);
        var playerIds = players.Select(player => player.Id).ToHashSet();
        var fromSquad = requests.Where(request => playerIds.Contains(request.Author.AuthorId)).ToArray();
        if (fromSquad.Any(request => CanReply(request) || PlannedDate(request) != null ||
                DateOf(request).AddDays(RestPolicy.RosterCooldownDays) > today)) return;
        foreach (var player in players)
        {
            if (player.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active || player.Retired ||
                LastLeaveTooRecent(player, today) || fromSquad.Any(request => request.Author.AuthorId == player.Id &&
                    DateOf(request).AddDays(RestPolicy.PlayerCooldownDays) > today)) continue;
            var own = matches.Where(match => (match.Team1Id == squad.Id || match.Team2Id == squad.Id) &&
                MatchParticipation.Played(match, player.Id)).ToArray();
            var recent = own.Count(match => DateOf(match) >= today.AddDays(-3));
            var trips = own.Select(match => match.TournamentId).Distinct().Select(DataTournaments.Get)
                .Where(tournament => tournament?.IsLan == true)
                .Select(tournament => string.IsNullOrWhiteSpace(tournament.Country) && string.IsNullOrWhiteSpace(tournament.City)
                    ? tournament.Id : string.Join("/", tournament.Country, tournament.City)).Distinct().Count();
            var low = player.MentalStatus?.CurrentStatus is MentalStatusType.Crushed or MentalStatusType.Burnout or MentalStatusType.Depressed;
            var reason = RestPolicy.Assess(own.Length, recent, trips, low);
            if (reason == RestReason.None) continue;
            Create(player, reason, today);
            return;
        }
    }

    private static void ProcessExisting(DataEmail email, DateTime today)
    {
        if (DateOf(email) > today) return;
        if (CanReply(email) && today > DateOf(email).AddDays(RestPolicy.ReplyDays))
        {
            Finish(email, Message(email, "Срок ответа истёк.", "The reply deadline has passed."));
            return;
        }
        if (PlannedDate(email) is not { } planned || planned > today) return;
        var player = ResolvePlayer(email);
        if (player == null || today > DateOf(email).AddDays(RestPolicy.SearchDays + RestPolicy.ReplyDays))
        {
            Finish(email, Message(email, "Запрос закрыт.", "The request was closed."));
            return;
        }
        var gap = FindGap(player.TeamId, today);
        if (gap != today || player.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active)
        {
            if (gap.HasValue) Schedule(email, gap <= today ? today.AddDays(1) : gap.Value);
            else Finish(email, Message(email, "Пауза отменена из-за изменения календаря.", "The break was cancelled after a schedule change."));
            return;
        }
        player.PhysicalStatus.SetVacation(RestPolicy.DaysOff);
        Finish(email, Message(email, "Игрок начал трёхдневный отдых.", "The player started a three-day break."));
    }

    private static IEnumerable<DataEmail> Requests()
    {
        var emails = DataEmails.Emails;
        for (var i = 0; i < emails.Count; i++)
            if (IsRequest(emails[i])) yield return emails[i];
    }

    private static bool LastLeaveTooRecent(DataPlayer player, DateTime today)
    {
        var history = player.PhysicalStatus?.History;
        if (history == null) return false;
        var start = today.AddDays(-RestPolicy.PlayerCooldownDays);
        for (var i = history.Count - 1; i >= 0; i--)
        {
            var entry = history[i];
            if (entry.Date.Ticks < start.Ticks) return false;
            if (entry.Reason == PhysicalStatusChangeReason.VacationStart) return true;
        }
        return false;
    }

    private static DateTime? FindGap(string teamId, DateTime after) => RestPolicy.FindGap(after,
        day => DataTournaments.GetTeamTournamentClashOnDate(teamId, MatchParticipation.NativeDate(day)) == DataTournaments.TournamentDateClash.Confirmed);

    private static DataPlayer? ResolvePlayer(DataEmail email)
    {
        var player = DataPlayers.Get(email.Author.AuthorId);
        return player != null && !player.Retired && !string.IsNullOrEmpty(player.TeamId) &&
            Rules.IsPlayerTeam(DataTeams.Get(player.TeamId)) ? player : null;
    }

    private static DateTime? PlannedDate(DataEmail email)
    {
        var marker = Message(email, RussianPlanned, EnglishPlanned);
        var body = email.BodyAfterContent;
        return body != null && body.StartsWith(marker, StringComparison.Ordinal) &&
            DateTime.TryParseExact(body[marker.Length..], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var date) ? date : null;
    }

    private static void Schedule(DataEmail email, DateTime date) => Finish(email,
        Message(email, RussianPlanned, EnglishPlanned) + date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

    private static void Finish(DataEmail email, string status)
    {
        email.BodyAfterContent = status;
        if (email.IsActive) DataEmails.Deactivate(email);
    }

    private static string Message(DataEmail email, string ru, string en) => email.Subject == RussianSubject ? ru : en;
    private static DateTime DateOf(DataEmail email) => new DateTime(email.Date.Ticks).Date;
    private static DateTime DateOf(DataMatch match) => new DateTime(match.Date.Ticks).Date;
}
