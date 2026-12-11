using DualRoster.RegionalVrs;
using DualRoster.RealTournamentCalendar;
using DualRoster.NationalWorldCup;
using DualRoster.Shared;

namespace DualRoster.CareerInvitations;

internal sealed record EarlyRosterInvitation(string TeamId, string[] Core, int? Stage, VrsRegion? Region);

internal readonly record struct RecordedInvitation(long Day, int? WorldRank, bool Addressed, bool? Accepted);

internal sealed record EarlyEventInvitation(long Snapshot, long Deadline, long Starts, EarlyRosterInvitation[] Teams,
    Dictionary<string, bool> Replies, Dictionary<string, int>? AiOrder = null)
{
    internal EarlyRosterInvitation? InvitationOf(DataTeam? team) =>
        team == null ? null : Teams.FirstOrDefault(item => item.TeamId == team.Id);
    internal bool Accepted(DataTeam? team) => team != null && Replies.GetValueOrDefault(team.Id);
}

internal static class EarlyInvites
{
    private static DateTime Today => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static IReadOnlyList<string>? TryGetInvitedCore(DataTournament tournament, DataTeam team)
    {
        if (NationalWorldCupPolicy.IsNewFormatEvent(tournament)) return null;
        if (Find(tournament) is { } offer)
            return (Today.Ticks <= offer.Deadline && !offer.Replies.ContainsKey(team.Id) || offer.Accepted(team))
                ? offer.InvitationOf(team)?.Core : null;
        return NativeRegionalMajor.InvitedCore(tournament, team);
    }

    internal static Dictionary<string, int>? FrozenAiOrder(DataTournament tournament) =>
        NationalWorldCupPolicy.IsNewFormatEvent(tournament) ? null : Find(tournament)?.AiOrder;

    internal static RecordedInvitation? ForDiscovery(DataTournament tournament, DataTeam team)
    {
        if (NationalWorldCupPolicy.IsNewFormatEvent(tournament)) return null;
        if (Find(tournament) is not { } invitation) return null;
        int? worldRank = invitation.AiOrder?.TryGetValue(team.Id, out var index) == true ? index + 1 : null;
        return new RecordedInvitation(invitation.Snapshot, worldRank, invitation.InvitationOf(team) != null,
            invitation.Replies.TryGetValue(team.Id, out var accepted) ? accepted : null);
    }

    internal static (string Brief, string Detail)? DiscoveryReply(DataTournament tournament, DataTeam team)
    {
        if (tournament.State != TournamentState.Upcoming || Find(tournament) is not { } offer) return null;
        if (offer.InvitationOf(team) is not { } roster)
        {
            var absent = UiText.T("Приглашение не получено", "No invitation received");
            return (absent, absent);
        }
        if (offer.Accepted(team) && !MatchesCore(tournament, roster, team))
        {
            var changed = UiText.T("Изменился состав", "Roster changed");
            return (changed, changed);
        }
        var status = ReplyStatus(tournament, offer, roster, team);
        var detail = Today.Ticks <= offer.Deadline && !offer.Replies.ContainsKey(team.Id) && MatchesCore(tournament, roster, team)
            ? UiText.T($"Ответить в почте до {DisplayDate(offer.Deadline)}", $"Reply in Inbox by {DisplayDate(offer.Deadline)}")
            : status;
        return (status, detail);
    }

    internal static void ProcessUpcoming(TournamentEngine engine)
    {
        var club = GlobalValues.DataTeam;
        var store = RegionalMajorStore.Active();
        if (club == null || store == null || DataEmails.Emails == null) return;

        var current = GlobalValues.CurrentDate;
        var dates = DataTournaments.GetByDateRange(current, current.AddDays(100), null).ToArray();
        foreach (var tournament in dates)
            if (tournament != null) RealTournamentSchedule.RepairUnstarted(tournament, current);
        foreach (var tournament in dates.Where(candidate => SupportsEarly(candidate) && candidate.State == TournamentState.Upcoming))
        {
            var window = Window(tournament);
            if (Today < window.Opens || Today > window.Deadline) continue;
            if (Find(tournament) is not { } offer)
            {
                offer = Capture(engine, tournament, window, club, store);
                if (offer == null) continue;
            }
            PrepareLetters(tournament, offer, club);
        }
        if (store.EarlyInvitations.Values.Any(offer => offer.Teams.Length > 0 && offer.Deadline == Today.AddDays(-1).Ticks))
            Invitations.SyncAll();
    }

    internal static bool TrySync(DataEmail? email)
    {
        var content = Invitations.Content(email);
        if (email == null || !email.IsIncoming || content?.TournamentData is not { } tournament || Find(tournament) is not { } offer)
            return false;
        if (tournament.State == TournamentState.Registration && HasManualRegistration(tournament, offer)) return false;
        email.IsActive = tournament.State == TournamentState.Upcoming && Today.Ticks <= offer.Deadline &&
            offer.Teams.Any(team => !offer.Replies.ContainsKey(team.TeamId));
        return true;
    }

    internal static EmailActionState? State(TournamentRegistrationContent? content, bool academy)
    {
        if (content?.TournamentData is not { State: TournamentState.Upcoming } tournament || Find(tournament) is not { } offer) return null;
        var team = Team(academy);
        var roster = offer.InvitationOf(team);
        return new EmailActionState
        {
            Visible = roster != null && Today.Ticks <= offer.Deadline,
            Interactable = roster != null && team != null && Today.Ticks <= offer.Deadline && !offer.Replies.ContainsKey(team.Id) &&
                MatchesCore(tournament, roster, team),
            Text = offer.Accepted(team) ? UiText.T("Подтверждено", "Accepted") : academy
                ? UiText.T("Принять · академия", "Accept · academy") : UiText.T("Принять · основа", "Accept · first team")
        };
    }

    internal static bool TryAccept(TournamentRegistrationContent? content, bool academy)
    {
        if (content?.TournamentData is not { State: TournamentState.Upcoming } tournament || Find(tournament) is not { } offer) return false;
        var team = Team(academy);
        if (team != null && State(content, academy) is { Interactable: true }) ApplyReplies(offer, new[] { team.Id }, true);
        RefreshInbox();
        return true;
    }

    internal static bool TryDecline(DataEmail email)
    {
        if (Invitations.Content(email)?.TournamentData is not { State: TournamentState.Upcoming } tournament ||
            Find(tournament) is not { } offer) return false;
        if (Today.Ticks <= offer.Deadline)
            ApplyReplies(offer, offer.Teams.Select(team => team.TeamId).Where(id => !offer.Replies.ContainsKey(id)).ToArray(), false);
        RefreshInbox();
        return true;
    }

    internal static UserMessage? Message(TournamentRegistrationContent content)
    {
        if (content.TournamentData is not { State: TournamentState.Upcoming } tournament || Find(tournament) is not { } offer)
            return null;
        var details = string.Join("\n", offer.Teams.Select(team => Status(tournament, offer, team)));
        var waiting = offer.Teams.Any(team => !offer.Replies.ContainsKey(team.TeamId)) && Today.Ticks <= offer.Deadline;
        return new UserMessage
        {
            Tone = MessageTone.Neutral,
            Title = UiText.T("Приглашение по VRS", "VRS invitation"),
            Message = waiting ? UiText.T($"Ответ до {DisplayDate(offer.Deadline)}. Заявка откроется {DisplayDate(tournament.DateRegistration.Ticks)}.",
                $"Reply by {DisplayDate(offer.Deadline)}. Registration opens {DisplayDate(tournament.DateRegistration.Ticks)}.") + "\n" + details : details
        };
    }

    internal static string? LetterReply(TournamentRegistrationContent content)
    {
        if (content.TournamentData is not { } tournament || Team(content.ForAcademy) is not { } team ||
            Find(tournament) is not { } offer || !offer.Replies.TryGetValue(team.Id, out var accepted)) return null;
        var roster = content.ForAcademy ? UiText.Academy : UiText.Main;
        if (!accepted) return UiText.T($"{roster} · Приглашение отклонено.", $"{roster} · Invitation declined.");
        if (Rules.Registered(tournament, team))
            return UiText.T($"{roster} · Участие подтверждено. Заявка подана.", $"{roster} · Participation confirmed. Entry submitted.");
        if (offer.InvitationOf(team) is not { } invitation || !MatchesCore(tournament, invitation, team))
            return UiText.T($"{roster} · Приглашение принято. Состав изменился.", $"{roster} · Invitation accepted. Lineup changed.");
        var opens = DisplayDate(tournament.DateRegistration.Ticks);
        return tournament.State == TournamentState.Upcoming
            ? UiText.T($"{roster} · Приглашение принято. Регистрация откроется {opens}.",
                $"{roster} · Invitation accepted. Registration opens {opens}.")
            : UiText.T($"{roster} · Приглашение принято. Статус заявки указан в обзоре турнира.",
                $"{roster} · Invitation accepted. See the tournament overview for entry status.");
    }

    internal static string? CalendarNotice(DataTournament? tournament)
    {
        if (tournament is not { State: TournamentState.Upcoming } || !SupportsEarly(tournament)) return null;
        if (Find(tournament) is { } offer && offer.Teams.Length > 0)
        {
            if (Today.Ticks <= offer.Deadline && offer.Teams.Any(team => !offer.Replies.ContainsKey(team.TeamId)))
                return UiText.T($"Ответ на приглашение до {DisplayDate(offer.Deadline)} · Почта.",
                    $"Reply to the invitation by {DisplayDate(offer.Deadline)} · Inbox.");
            var accepted = offer.Teams.Where(team => offer.Replies.GetValueOrDefault(team.TeamId))
                .Select(team => team.TeamId == GlobalValues.DataTeam?.Id ? UiText.Main : UiText.Academy).ToArray();
            return accepted.Length == 0 ? null : UiText.T("Участие подтверждено · ", "Participation confirmed · ") + string.Join(", ", accepted);
        }
        var window = Window(tournament);
        if (Today > window.Deadline) return null;
        return UiText.T($"Дата рейтинга для приглашений · {DisplayDate(window.Opens.Ticks)}.",
            $"VRS invitation cutoff · {DisplayDate(window.Opens.Ticks)}.");
    }

    internal static void ApplyAtRegistration(TournamentEngine engine, DataTournament tournament)
    {
        if (NationalWorldCupPolicy.IsNewFormatEvent(tournament)) return;
        if (Find(tournament) is not { } offer) return;
        foreach (var roster in offer.Teams)
        {
            var team = DataTeams.Get(roster.TeamId);
            if (team == null || !Rules.IsPlayerTeam(team) || !offer.Accepted(team) ||
                Rules.Registered(tournament, team) || !MatchesCore(tournament, roster, team) ||
                Rules.CannotEnter(tournament, team) != null) continue;
            engine.RegisterPlayer(tournament, team);
        }
        Invitations.SyncAll();
    }

    internal static bool? Eligibility(DataTournament? tournament, DataTeam? team)
    {
        if (NationalWorldCupPolicy.IsNewFormatEvent(tournament)) return null;
        if (tournament is not { State: TournamentState.Registration } || Find(tournament) is not { } offer) return null;
        team ??= GlobalValues.DataTeam;
        if (team == null || !Rules.IsPlayerTeam(team)) return null;
        if (Rules.Registered(tournament, team)) return true;
        return offer.InvitationOf(team) is { } roster && offer.Accepted(team) && MatchesCore(tournament, roster, team);
    }

    internal static bool HasEarlyLetter(DataTournament? tournament, bool academy)
    {
        if (tournament == null || Find(tournament)?.InvitationOf(Team(academy)) == null || DataEmails.Emails == null) return false;
        return DataEmails.Emails.ToArray().Any(email => email.IsIncoming && Invitations.Content(email) is { } content &&
            content.ForAcademy == academy && content.TournamentData?.Id == tournament.Id);
    }

    private static bool SupportsEarly(DataTournament? tournament) => !NationalWorldCupPolicy.IsNewFormatEvent(tournament) &&
        tournament is { HasSchedule: true } &&
        (tournament is { Tier: TournamentType.Major, ParticipantCountTarget: 32 } ||
         tournament.Tier == TournamentType.T1 && !CareerQualifiers.LinkedQualifierRuntime.IsManaged(tournament));

    private static InvitationWindow Window(DataTournament tournament)
    {
        var registration = new DateTime(tournament.DateRegistration.Ticks);
        return tournament.Tier == TournamentType.Major
            ? InvitationSchedule.ForMajor(new DateTime(tournament.DateStart.Ticks), registration)
            : InvitationSchedule.ForDirectEvent(registration);
    }

    private static EarlyEventInvitation? Find(DataTournament tournament) =>
        !NationalWorldCupPolicy.IsNewFormatEvent(tournament) && RegionalMajorStore.Active() is { } store &&
        store.EarlyInvitations.TryGetValue(tournament.Id, out var offer) && offer.Starts == tournament.DateStart.Ticks &&
        offer.Snapshot <= Today.Ticks ? offer : null;

    private static EarlyEventInvitation? Capture(TournamentEngine engine, DataTournament tournament, InvitationWindow window,
        DataTeam club, RegionalMajorStore store)
    {
        var starts = new DateTime(tournament.DateStart.Ticks);
        var teams = new[] { club, club.GetAcademyTeam() }.Where(team => team != null && !team.IsDisbanded).ToArray();
        EarlyRosterInvitation[] owned;
        Dictionary<string, int>? ranked = null;
        if (tournament.Tier == TournamentType.Major)
        {
            if (!NativeRegionalMajor.Snapshot(engine, tournament, store, true, out var registration) || registration.Plan() is not { } plan)
                return null;
            owned = plan.Initial.Where(slot => teams.Any(team => team.Id == slot.Team.Id))
                .Select(slot => new EarlyRosterInvitation(slot.Team.Id, slot.Team.Players, slot.Stage, slot.Team.Region)).ToArray();
            store.Registrations[tournament.Id] = registration;
        }
        else
        {
            owned = teams.Where(team => TournamentEngine.IsTeamInviteEligible(tournament, team) && team.MainSquad?.Count == 5)
                .Select(team => new EarlyRosterInvitation(team.Id, Enumerable.Range(0, 5).Select(index => team.MainSquad[index]).ToArray(), null, null)).ToArray();
            ranked = DataTeams.ERSTable().ToArray().Where(team => team != null).Select((team, index) => (team.Id, index))
                .ToDictionary(entry => entry.Id, entry => entry.index, StringComparer.Ordinal);
        }
        var offer = new EarlyEventInvitation(Today.Ticks, window.Deadline.Ticks, starts.Ticks, owned,
            new(StringComparer.Ordinal), ranked);
        store.EarlyInvitations[tournament.Id] = offer;
        try { store.Save(); }
        catch
        {
            store.EarlyInvitations.Remove(tournament.Id);
            if (tournament.Tier == TournamentType.Major) store.Registrations.Remove(tournament.Id);
            throw;
        }
        Plugin.Logger.LogInfo($"Early tournament invitations: {tournament.Name}, VRS {Today:yyyy-MM-dd}, replies through {window.Deadline:yyyy-MM-dd}, owned={owned.Length}.");
        return offer;
    }

    private static void PrepareLetters(DataTournament tournament, EarlyEventInvitation offer, DataTeam club)
    {
        foreach (var roster in offer.Teams)
        {
            var academy = roster.TeamId != club.Id;
            if (HasEarlyLetter(tournament, academy)) continue;
            var email = new DataEmail(EmailAuthorFactory.Create(tournament), true, new TournamentRegistrationContent(tournament, academy));
            DataEmailBuilder.WithSubject(email, UiText.T("Приглашение · ", "Invitation · ") + tournament.Name);
            DataEmailBuilder.WithBodyBeforeContent(email, UiText.T($"Место для состава по рейтингу от {DisplayDate(offer.Snapshot)}.",
                $"Your roster has a place based on the standings from {DisplayDate(offer.Snapshot)}."));
            DataEmailBuilder.WithActiveState(email, true);
            email.Initialize();
            DataEmails.Add(email);
        }
    }

    private static bool HasManualRegistration(DataTournament tournament, EarlyEventInvitation offer) => offer.Teams.Any(roster =>
        offer.Replies.GetValueOrDefault(roster.TeamId) && DataTeams.Get(roster.TeamId) is { } team && !Rules.Registered(tournament, team));

    private static bool MatchesCore(DataTournament tournament, EarlyRosterInvitation roster, DataTeam team)
    {
        if (team.IsDisbanded || team.MainSquad is not { Count: 5 } current) return false;
        var inCommon = current.ToArray().Count(id => roster.Core.Contains(id, StringComparer.Ordinal));
        return inCommon >= (tournament.Tier == TournamentType.Major ? 5 : 3);
    }

    private static void ApplyReplies(EarlyEventInvitation offer, IReadOnlyCollection<string> teams, bool accepts)
    {
        if (teams.Count == 0 || RegionalMajorStore.Active() is not { } store) return;
        foreach (var id in teams) offer.Replies.Add(id, accepts);
        try { store.Save(); }
        catch (Exception error)
        {
            foreach (var id in teams) offer.Replies.Remove(id);
            Plugin.Logger.LogWarning($"Early tournament reply could not be saved: {error.Message}");
        }
    }

    private static string Status(DataTournament tournament, EarlyEventInvitation offer, EarlyRosterInvitation roster)
    {
        var team = DataTeams.Get(roster.TeamId);
        var name = IdentityDisplay.TeamNameText(team, team?.Name ?? roster.TeamId);
        var stage = roster.Stage is { } number ? UiText.T($" · этап {number}", $" · Stage {number}") : "";
        return $"{name}{stage} · {ReplyStatus(tournament, offer, roster, team)}";
    }

    private static string ReplyStatus(DataTournament tournament, EarlyEventInvitation offer, EarlyRosterInvitation roster, DataTeam? team) =>
        offer.Replies.TryGetValue(roster.TeamId, out var accepted)
            ? accepted ? UiText.T("подтверждено", "accepted") : UiText.T("отклонено", "declined")
            : Today.Ticks > offer.Deadline ? UiText.T("ответ просрочен", "reply expired")
            : team != null && MatchesCore(tournament, roster, team) ? UiText.T("ожидается ответ", "awaiting reply")
            : UiText.T("изменился состав", "roster changed");

    private static DataTeam? Team(bool academy) => academy ? GlobalValues.DataTeam?.GetAcademyTeam() : GlobalValues.DataTeam;
    private static string DisplayDate(long ticks) => new DateTime(ticks).ToString("dd.MM.yyyy");

    private static void RefreshInbox()
    {
        Invitations.SyncAll();
        if (Invitations.CurrentView is { } view && view.gameObject.activeInHierarchy) view.Refresh();
    }
}
