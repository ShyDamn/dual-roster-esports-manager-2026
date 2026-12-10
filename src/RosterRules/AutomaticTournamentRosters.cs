using DualRoster.ClubManagement;
using DualRoster.RegionalVrs;
using DualRoster.Shared;
using NativeIds = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.RosterRules;

internal static class AutomaticTournamentRosters
{
    internal static string? InvitationRestriction(DataTournament tournament, DataTeam team)
    {
        var invited = InvitedCore(tournament, team);
        if (invited == null) return null;
        var mode = Mode(tournament);
        var problem = RosterRulePolicy.ValidateSubmission(mode, invited, TournamentRosterRuleService.MainSquadIds(team), null);
        return problem switch
        {
            RosterRuleFailure.MajorCoreChanged => UiText.T("После приглашения изменилась пятёрка мажора.", "The invited Major five has changed."),
            RosterRuleFailure.DirectInviteCoreNotRetained => UiText.T("Нужно сохранить минимум трёх игроков из приглашённой пятёрки.", "At least three players from the invited five must remain."),
            RosterRuleFailure.InvalidCore => UiText.T("Для заявки нужна пятёрка игроков.", "An eligible starting five is required."),
            _ => null
        };
    }

    internal static void RecordEntry(DataTournament tournament, DataTeam team)
    {
        if (tournament.State != TournamentState.Registration || !Rules.IsPlayerTeam(team) || !Rules.Registered(tournament, team) ||
            team.IsAcademy && AcademyEntries.Players(tournament, team) != null) return;

        var picked = TournamentRosterRuleService.MainSquadIds(team);
        var invited = InvitedCore(tournament, team);
        if (invited == null && tournament.Tier != TournamentType.Major) return;
        invited ??= picked;
        var mode = Mode(tournament);
        if (RosterRulePolicy.ValidateSubmission(mode, invited, picked, null) != RosterRuleFailure.None ||
            RosterRuleStore.ForCurrentCareer() is not { } store) return;
        if (!store.TryGet(tournament.Id, team.Id, out var existing, out var error))
        {
            Plugin.Logger.LogWarning($"Could not read tournament roster for {tournament.Id}: {error}");
            return;
        }
        if (existing is { Locked: true }) return;

        var reserve = TournamentRosterRuleService.SubstituteIds(team).FirstOrDefault(id =>
            !invited.Contains(id, StringComparer.Ordinal) &&
            (mode != TournamentRosterMode.MajorInvitedCore || PreservesRegionForAnyReplacement(picked, id)));
        var selected = new RosterRuleRecord
        {
            TournamentId = tournament.Id,
            TeamId = team.Id,
            Mode = mode,
            InvitedCorePlayerIds = invited.ToArray(),
            RegisteredCorePlayerIds = picked,
            EmergencySubstitutePlayerId = reserve,
            Locked = true,
            Automatic = true
        };
        if (!store.TrySave(selected, out error)) Plugin.Logger.LogWarning($"Could not save tournament roster for {tournament.Id}: {error}");
    }

    internal static string? OutgoingImpact(DataTeam team, string playerId)
    {
        if (!Rules.IsPlayerTeam(team)) return null;
        var committed = TournamentRosterRuleService.TransferImpact(team, playerId);
        if (committed != null) return committed;

        var now = GlobalValues.CurrentDate;
        var events = DataTournaments.GetByDateRange(now, now.AddDays(150), null);
        for (var i = 0; i < events.Count; i++)
        {
            var tournament = events[i];
            if (tournament.State is not (TournamentState.Upcoming or TournamentState.Registration) ||
                InvitedCore(tournament, team) is not { } invited || !invited.Contains(playerId, StringComparer.Ordinal)) continue;
            var retained = TournamentRosterRuleService.MainSquadIds(team).Intersect(invited, StringComparer.Ordinal).Count(id => id != playerId);
            if (tournament.Tier == TournamentType.Major || retained < RosterRulePolicy.DirectInviteMinimumCore)
                return UiText.T($"Этот переход поставит под угрозу приглашение на {tournament.Name}.",
                    $"This transfer would put the invitation to {tournament.Name} at risk.");
        }
        return null;
    }

    internal static IReadOnlyDictionary<string, string> NamedReserves(DataTeam? team)
    {
        var output = new Dictionary<string, string>(StringComparer.Ordinal);
        if (team == null || !Rules.IsPlayerTeam(team) || RosterRuleStore.ForCurrentCareer() is not { } store || !store.TryGetAll(out var records, out _))
            return output;
        var tournaments = records.Where(record => record.Automatic && record.TeamId == team.Id && record.EmergencySubstitutePlayerId != null)
            .Select(record => (Record: record, Event: DataTournaments.Get(record.TournamentId)))
            .Where(entry => entry.Event != null && entry.Event.State != TournamentState.Finished)
            .OrderBy(entry => entry.Event.DateStart.Ticks);
        foreach (var entry in tournaments) output.TryAdd(entry.Record.EmergencySubstitutePlayerId!, entry.Event.Name);
        return output;
    }

    internal static RosterRuleRecord? LockedFor(DataMatch? match, DataTeam? team)
    {
        if (match == null || match.IsMatchOver || team?.MainSquad == null || team.FullSquad == null ||
            !Rules.IsPlayerTeam(team) || string.IsNullOrEmpty(match.TournamentId) ||
            RosterRuleStore.ForCurrentCareer() is not { } store || !store.TryGet(match.TournamentId, team.Id, out var record, out _)) return null;
        return record is { Automatic: true, Locked: true } &&
            RosterRulePolicy.ValidateSubmission(record.Mode, record.InvitedCorePlayerIds, record.RegisteredCorePlayerIds,
                record.EmergencySubstitutePlayerId) == RosterRuleFailure.None ? record : null;
    }

    internal static TemporarySquadScope<NativeIds>? UseDeclaredPlayers(DataTeam team, RosterRuleRecord record)
    {
        var before = team.MainSquad;
        var reserves = team.FullSquad;
        var membership = reserves.ToArray().ToHashSet(StringComparer.Ordinal);
        var visa = LanVisas.NativeVisaPlans.ForMatch(team, record);
        var declared = new DeclaredFive(record.RegisteredCorePlayerIds,
            visa == null ? record.EmergencySubstitutePlayerId : visa.Value.Reserve);
        var playing = declared.Field(before.ToArray(),
            id => (visa == null || visa.Value.Decision.CanPlay(id)) &&
                membership.Contains(id) && DataPlayers.Get(id) is { } player &&
                player.TeamId == team.Id && player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active);
        var list = new NativeIds();
        foreach (var id in playing) list.Add(id);
        // A simulated match borrows the roster without firing the native lineup change event.
        return new TemporarySquadScope<NativeIds>(before, reserves, list,
            current => NativeMainSquad.SetWithoutNotification(team, current), current => team.FullSquad = current);
    }

    private static TournamentRosterMode Mode(DataTournament tournament) => tournament.Tier == TournamentType.Major
        ? TournamentRosterMode.MajorInvitedCore : TournamentRosterMode.DirectVrsSimulation;

    private static IReadOnlyList<string>? InvitedCore(DataTournament tournament, DataTeam team)
    {
        if (!Rules.IsPlayerTeam(team)) return null;
        return CareerInvitations.EarlyInvites.TryGetInvitedCore(tournament, team) is { Count: RosterRulePolicy.CoreSize } invited
            ? invited : null;
    }

    private static bool PreservesRegionForAnyReplacement(string[] starters, string id)
    {
        var countries = starters.Select(playerId => DataPlayers.Get(playerId)?.Country).ToArray();
        var region = VrsRegions.ForLineup(countries);
        if (region == null || DataPlayers.Get(id)?.Country is not { Length: > 0 } replacement) return false;
        for (var i = 0; i < countries.Length; i++)
        {
            var previous = countries[i];
            countries[i] = replacement;
            if (VrsRegions.ForLineup(countries) != region) return false;
            countries[i] = previous;
        }
        return true;
    }
}
