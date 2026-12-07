using DualRoster.CareerInvitations;
using DualRoster.CareerQualifiers;
using DualRoster.NationalWorldCup;
using DualRoster.RegionalVrs;
using DualRoster.RealTournamentCalendar;
using DualRoster.Shared;

namespace DualRoster.TournamentDiscovery;

internal enum DiscoveryAccess { EuropeOpen, EuropeQualifier, NationalOpen, RegionalInvites, WorldInvites, WorldQualifier, WorldRanked, WorldOpen }

internal readonly record struct DiscoveryRosterStatus(bool CanApply, string Brief, string Detail);

internal static class TournamentDiscoveryInfo
{
    internal static bool HasEntryOrIsParticipating(DataTournament tournament, DataTeam? team)
    {
        if (team is not { IsDisbanded: false }) return false;
        if (Rules.Registered(tournament, team)) return true;
        return tournament.State is TournamentState.Qualification or TournamentState.InProgress &&
            tournament.IsActiveParticipant(team.Id);
    }

    internal static DiscoveryAccess AccessOf(DataTournament tournament) => NationalWorldCupPolicy.IsNewFormatEvent(tournament)
        ? DiscoveryAccess.NationalOpen
        : LinkedQualifierRuntime.Role(tournament) switch
    {
        QualifierEventRole.OpenCup => DiscoveryAccess.EuropeOpen,
        QualifierEventRole.RegionalFinal => DiscoveryAccess.EuropeQualifier,
        QualifierEventRole.ProLeague => DiscoveryAccess.WorldQualifier,
        _ => tournament.Tier switch
        {
            TournamentType.Major => DiscoveryAccess.RegionalInvites,
            TournamentType.T1 => DiscoveryAccess.WorldInvites,
            TournamentType.T4 => DiscoveryAccess.WorldOpen,
            _ => DiscoveryAccess.WorldRanked
        }
    };

    internal static string AccessLabel(DiscoveryAccess access, bool compact) => access switch
    {
        DiscoveryAccess.EuropeOpen => compact ? UiText.T("Европа · Открытый", "Europe · Open")
            : UiText.T("Европа · Открытая регистрация", "Europe · Open registration"),
        DiscoveryAccess.EuropeQualifier => UiText.T("Европа · По итогам кубков", "Europe · Cup qualification"),
        DiscoveryAccess.NationalOpen => compact ? UiText.T("Национальный · Заявка", "National · Entry")
            : UiText.T("Национальные клубы · Добровольная заявка", "National clubs · Voluntary entry"),
        DiscoveryAccess.RegionalInvites => UiText.T("Приглашения по VRS регионов", "Regional VRS invites"),
        DiscoveryAccess.WorldInvites => UiText.T("Мировой · Приглашения по VRS", "Global · VRS invites"),
        DiscoveryAccess.WorldQualifier => UiText.T("Мировой · VRS и отбор", "Global · VRS and qualification"),
        DiscoveryAccess.WorldRanked => UiText.T("Мировой · По VRS", "Global · VRS entry"),
        _ => compact ? UiText.T("Мировой · Открытый", "Global · Open")
            : UiText.T("Мировой · Открытая регистрация", "Global · Open registration")
    };

    internal static DiscoveryRosterStatus RosterStatus(DataTournament tournament, DataTeam? team, bool includeDetails = true) => tournament.State switch
    {
        TournamentState.Registration => Registration(tournament, team),
        TournamentState.Upcoming => Upcoming(tournament, team, includeDetails),
        TournamentState.Qualification => Closed(tournament, team, UiText.T("Идёт отбор", "Qualifying")),
        TournamentState.InProgress => Closed(tournament, team, UiText.T("Турнир идёт", "In progress")),
        _ => Status(UiText.T("Завершён", "Finished"), UiText.T("Турнир завершён", "The event is finished"))
    };

    internal static string? InvitationEvidence(DataTournament tournament, DataTeam? team)
    {
        if (team == null) return null;
        var recorded = EarlyInvites.ForDiscovery(tournament, team);
        var regional = NativeRegionalMajor.ForDiscovery(tournament, team);
        var day = recorded?.Day ?? regional?.Day;
        if (day is not > 0) return null;

        var stamp = DateText(new DateTime(day.Value));
        var facts = new List<string> { UiText.T($"Срез {stamp}", $"Snapshot {stamp}") };
        if ((recorded?.WorldRank ?? regional?.WorldRank) is { } worldRank)
        {
            facts.Add(UiText.T($"Мировой VRS №{worldRank}", $"Global VRS #{worldRank}"));
            var todayRank = CurrentWorldRank(team);
            if (todayRank.HasValue && todayRank.Value != worldRank)
                facts.Add(UiText.T($"Сейчас №{todayRank}", $"Currently #{todayRank}"));
        }
        if (tournament.Tier == TournamentType.T1 && recorded != null)
        {
            const int cutoff = ParticipationPolicy.TierOneWorldInviteCutoff;
            facts.Add(UiText.T($"Игровой порог топ-{cutoff}", $"In-game top {cutoff} cutoff"));
        }
        if (regional?.Region is { } region)
            AddRegionalFacts(facts, region, regional.Value.RegionalSeats);
        if (tournament.State is TournamentState.Registration or TournamentState.Qualification &&
            NativeRegionalMajor.EntrySeat(tournament, team) is { } seat)
        {
            var first = MajorAttendance.FirstMatchDay(tournament, team);
            facts.Add(UiText.T($"Этап {seat.Stage}, первый матч {DateText(first)}", $"Stage {seat.Stage}, first match {DateText(first)}"));
            if (tournament.IsLan)
            {
                var arrival = DateText(MajorAttendance.ArrivalDay(tournament, team));
                facts.Add(UiText.T($"Приезд к {arrival}", $"Arrival by {arrival}"));
            }
        }
        if (tournament.HasSchedule && regional == null)
            facts.Add(UiText.T($"Сетка на {tournament.ParticipantCountTarget} команд", $"{tournament.ParticipantCountTarget} bracket places"));
        if (recorded is { } invitation && tournament.State != TournamentState.Upcoming)
            facts.Add(RecordedReply(invitation));
        return string.Join(" · ", facts);
    }

    internal static string? OrganizerPlaces(DataTournament tournament) => RealTournamentCatalog.PublishedPlaces(tournament) is { } published
        ? UiText.T($"Формат организатора · прямые приглашения {published.Direct} · места через отбор {published.Qualifier}",
            $"Organizer format · {published.Direct} direct invites · {published.Qualifier} qualifier places")
        : null;

    private static void AddRegionalFacts(List<string> facts, VrsRegion region, int? seats)
    {
        facts.Add(region switch
        {
            VrsRegion.Europe => UiText.T("Европа", "Europe"),
            VrsRegion.Americas => UiText.T("Америка", "Americas"),
            _ => UiText.T("Азия", "Asia")
        });
        if (seats.HasValue) facts.Add(UiText.T($"Квота региона {seats.Value}", $"{seats.Value} regional places"));
    }

    private static string RecordedReply(RecordedInvitation invitation) => (invitation.Addressed, invitation.Accepted) switch
    {
        (false, _) => UiText.T("Приглашение не получено", "No invitation received"),
        (true, true) => UiText.T("Приглашение принято", "Invitation accepted"),
        (true, false) => UiText.T("Приглашение отклонено", "Invitation declined"),
        _ => UiText.T("Ответ не отправлен", "No reply sent")
    };

    private static DiscoveryRosterStatus Registration(DataTournament tournament, DataTeam? team)
    {
        if (Rules.Registered(tournament, team)) return Status(UiText.T("Заявка подана", "Entered"));
        var reason = EntryRestriction(tournament, team) ?? Rules.CannotEnter(tournament, team);
        if (reason != null) return Status(UiText.T("Заявка недоступна", "Entry unavailable"), reason);
        var available = UiText.T("Можно подать заявку", "Entry available");
        var deadline = tournament.HasSchedule
            ? UiText.T($"Закрывается {ShortDate(tournament.DateQualification)}", $"Closes {ShortDate(tournament.DateQualification)}")
            : available;
        return new DiscoveryRosterStatus(true, available, available == deadline ? available : $"{available} · {deadline}");
    }

    private static DiscoveryRosterStatus Upcoming(DataTournament tournament, DataTeam? team, bool includeDetails)
    {
        var date = tournament.HasSchedule ? ShortDate(tournament.DateRegistration) : "";
        var brief = date.Length > 0 ? UiText.T($"Заявки с {date}", $"Entries from {date}") : UiText.T("Ожидается регистрация", "Registration pending");
        if (team is { IsDisbanded: false })
        {
            var invitation = EarlyInvites.DiscoveryReply(tournament, team);
            if (invitation != null) return Status(invitation.Value.Brief, $"{invitation.Value.Detail} · {brief}");
        }
        if (!includeDetails) return Status(brief);
        var extra = EntryRestriction(tournament, team) ?? CurrentRank(team);
        return Status(brief, extra == null ? brief : $"{brief} · {extra}");
    }

    private static DiscoveryRosterStatus Closed(DataTournament tournament, DataTeam? team, string phase) =>
        team != null && tournament.IsActiveParticipant(team.Id)
            ? Status(UiText.T("Участвует", "Participating"), phase)
            : Status(phase, UiText.T("Регистрация закрыта", "Registration closed"));

    private static DiscoveryRosterStatus Status(string brief, string? detail = null) => new(false, brief, detail ?? brief);

    private static string? EntryRestriction(DataTournament tournament, DataTeam? team)
    {
        if (NationalWorldCupPolicy.IsNewFormatEvent(tournament))
            return NationalWorldCupPolicy.RegistrationRestriction(tournament, team);
        if (team is not { IsDisbanded: false, MainSquad.Count: 5 }) return null;
        var access = AccessOf(tournament);
        if (access is not (DiscoveryAccess.EuropeOpen or DiscoveryAccess.EuropeQualifier)) return null;
        var region = VrsRegions.ForLineup(team.MainSquad.ToArray().Select(id => DataPlayers.Get(id)?.Country));
        if (region != VrsRegion.Europe)
            return UiText.T("Нужен европейский состав", "A European roster is required");
        return access == DiscoveryAccess.EuropeQualifier && LinkedQualifierRuntime.Eligibility(tournament, team, false) == false
            ? UiText.T("Места разыгрываются в открытых кубках", "Earn a seat through the open cups")
            : null;
    }

    private static string? CurrentRank(DataTeam? team)
    {
        var rank = CurrentWorldRank(team);
        return rank.HasValue ? UiText.T($"Сейчас мировой VRS №{rank}", $"Current global VRS #{rank}") : null;
    }

    private static int? CurrentWorldRank(DataTeam? team)
    {
        if (team is not { IsDisbanded: false, MainSquad.Count: 5 }) return null;
        var rank = DataTeams.GetFullSquadERSPlace(team);
        return rank is > 0 and < 10_000 ? rank : null;
    }

    private static string ShortDate(Il2CppSystem.DateTime date) => DateText(new DateTime(date.Ticks));

    private static string DateText(DateTime date) =>
        date.ToString(UiText.T("dd.MM.yyyy", "yyyy-MM-dd"), System.Globalization.CultureInfo.InvariantCulture);
}
