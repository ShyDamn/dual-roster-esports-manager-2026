using DualRoster.RegionalVrs;
using DualRoster.RosterRules;
using DualRoster.Shared;

namespace DualRoster.CoachStandIns;

internal sealed record CoachStandInOffer(DataStaff? Coach, DataPlayer? Injured, bool CanDeclare,
    bool CanActivate, bool IsDeclared, bool IsActive, string? Reason);

internal static class CoachStandInService
{
    internal static CoachStandInOffer Inspect(DataTournament tournament, DataTeam team)
    {
        if (!Rules.IsPlayerTeam(team) || team.IsDisbanded || CoachStandInStore.Open() is not { } store ||
            !Rules.Registered(tournament, team) || tournament.State == TournamentState.Finished)
            return new(null, null, false, false, false, false, null);

        var entry = store.Find(tournament.Id, team.Id);
        var roster = entry?.Core ?? Core(tournament, team);
        var injured = InjuredStarter(team, roster);
        var coach = Coach(team, entry);
        var declared = entry != null;
        var active = entry is { InjuredId: not null, Returned: false } && injured?.Id == entry.InjuredId && coach != null;
        if (entry is { Returned: true })
            return new(coach, injured, false, false, false, false,
                UiText.T("Исходная пятёрка восстановлена. Замена на этом турнире использована.", "The starting five has returned. The substitution has been used."));
        if (coach == null || roster.Length != 5)
            return new(coach, injured, false, false, declared, false,
                UiText.T("Нужны штатный тренер и заявленная пятёрка.", "An employed coach and an entered starting five are required."));

        var declarationReason = declared ? null : DeclarationRestriction(tournament, team, coach, roster);
        var canDeclare = !declared && declarationReason == null;
        var canActivate = declared && !active && injured != null &&
            (entry!.InjuredId == null || injured.Id == entry.InjuredId) &&
            !store.HasOtherActiveCoach(coach.Id, tournament.Id, team.Id) &&
            !GlobalValues.WatchingMatch;
        return new(coach, injured, canDeclare, canActivate, declared, active, declarationReason);
    }

    internal static bool TryDeclare(DataTournament tournament, DataTeam team, out string reason)
    {
        var offer = Inspect(tournament, team);
        reason = offer.Reason ?? UiText.T("Заявить тренера сейчас нельзя.", "The coach cannot be declared right now.");
        if (!offer.CanDeclare || offer.Coach == null || CoachStandInStore.Open() is not { } store) return false;
        var identity = CoachStandInIdentity.Capture(offer.Coach);
        if (DataPlayers.Get(identity.Id) != null || !store.Put(new(tournament.Id, team.Id, identity, Core(tournament, team)))) return false;
        reason = "";
        return true;
    }

    internal static bool TryActivate(DataTournament tournament, DataTeam team, string injuredPlayerId, out string reason)
    {
        var offer = Inspect(tournament, team);
        reason = offer.Reason ?? UiText.T("Нет доступной аварийной замены.", "There is no eligible emergency substitution.");
        if (!offer.CanActivate || offer.Injured?.Id != injuredPlayerId || CoachStandInStore.Open() is not { } store ||
            store.Find(tournament.Id, team.Id) is not { } entry ||
            !store.Put(entry with { InjuredId = injuredPlayerId })) return false;
        reason = "";
        return true;
    }

    internal static DataStaff? ArchivedCoach(string? id) =>
        ArchivedIdentity(id) is { } identity ? DataStaffs.Get(identity.StaffId) : null;

    internal static CoachStandInIdentity? ArchivedIdentity(string? id) =>
        id != null && id.StartsWith("dr-coach-", StringComparison.Ordinal) ? CoachStandInStore.Open()?.Identity(id) : null;

    internal static IDisposable? WithArchivedPlayers(IEnumerable<string> ids) => CoachPlayersScope.ForArchive(ids);

    internal static string[] Core(DataTournament tournament, DataTeam team) =>
        TournamentRosterRuleService.GetSubmission(tournament, team) is { Locked: true } record
            ? record.RegisteredCorePlayerIds : TournamentRosterRuleService.MainSquadIds(team);

    internal static DataStaff? Coach(DataTeam team, CoachStandInEntry? entry)
    {
        if (team.FullStaff == null) return null;
        return team.FullStaff.ToArray().Select(DataStaffs.Get).FirstOrDefault(user =>
            user is { Role: StaffRole.Coach } && user.TeamId == team.Id &&
            user.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active &&
            (entry is null || user.Id == entry.Identity.StaffId));
    }

    internal static DataPlayer? InjuredStarter(DataTeam team, string[] roster)
    {
        if (roster.Length != 5 || team.FullSquad == null) return null;
        var players = roster.Select(DataPlayers.Get).ToArray();
        if (players.Any(player => player is not { Retired: false } || player.TeamId != team.Id ||
            !team.FullSquad.Contains(player.Id))) return null;
        var unavailable = players.Where(player => player.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active).ToArray();
        return unavailable.Length == 1 && unavailable[0].PhysicalStatus?.CurrentStatus == PhysicalStatusType.Injured
            ? unavailable[0] : null;
    }

    private static string? DeclarationRestriction(DataTournament tournament, DataTeam team, DataStaff coach, string[] core)
    {
        if (tournament.Tier != TournamentType.Major &&
            (tournament.State is TournamentState.Upcoming or TournamentState.Registration or TournamentState.Qualification ||
             tournament.State == TournamentState.InProgress &&
             GlobalValues.TodayMatches?.ToArray().Any(match => !match.IsMatchOver && match.TournamentId == tournament.Id &&
                 (match.Team1Id == team.Id || match.Team2Id == team.Id)) == true))
            return null;

        if (tournament.State == TournamentState.Registration && GlobalValues.CurrentDate.Ticks < tournament.DateQualification.Ticks)
        {
            var submission = TournamentRosterRuleService.GetSubmission(tournament, team);
            if (submission is not { Locked: true, Mode: TournamentRosterMode.MajorInvitedCore })
                return UiText.T("Сначала подтверди исходную пятёрку Мажора.", "Confirm the invited Major starting five first.");
            if (!string.IsNullOrEmpty(submission.EmergencySubstitutePlayerId))
                return UiText.T("На Мажор уже заявлен запасной.", "The Major already has a registered substitute.");
            return CanSubstituteAnyMajorStarter(core, coach.Country) ? null :
                UiText.T("Тренер не подходит под региональные правила Мажора.", "The coach does not meet the Major regional rule.");
        }
        return UiText.T("Срок заявки запасного истёк.", "The substitute registration deadline has passed.");
    }

    private static bool CanSubstituteAnyMajorStarter(string[] core, string nationality)
    {
        var countries = core.Select(id => DataPlayers.Get(id)?.Country).ToArray();
        var region = VrsRegions.ForLineup(countries);
        return region != null && !string.IsNullOrWhiteSpace(nationality) &&
            Enumerable.Range(0, core.Length)
                .All(index => VrsRegions.ForLineup(countries.Select((country, i) => i == index ? nationality : country)) == region);
    }
}
