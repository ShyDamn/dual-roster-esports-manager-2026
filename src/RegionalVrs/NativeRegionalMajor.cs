using HarmonyLib;
using DualRoster.CareerInvitations;

namespace DualRoster.RegionalVrs;

internal readonly record struct RecordedRegionalInvitation(long Day, VrsRegion? Region, int? WorldRank, int? RegionalSeats);

internal static class NativeRegionalMajor
{
    private static DateTime Today => new(GlobalValues.CurrentDate.Ticks);
#if DUALROSTER_TESTING
    internal static Func<RegionalRoster, RegionalRoster>? TestInviteStanding { get; set; }
#endif

    internal static bool Begin(TournamentEngine engine, DataTournament tournament)
    {
        if (tournament is not { Tier: TournamentType.Major, State: TournamentState.Registration, ParticipantCountTarget: 32 } ||
            tournament.Participants == null || tournament.Participants.Count != 0) return false;
        if (RegionalMajorStore.Active() is not { } store) return false;

        var early = Current(tournament);
        var registered = early;
        if (registered == null && !Snapshot(engine, tournament, store, false, out registered)) return false;
        if (registered.Plan() is not { } plan) return false;

        var applied = new List<string>(32);
        try
        {
            store.Registrations[tournament.Id] = registered;
            store.Save();
            foreach (var seat in plan.Initial)
            {
                if (Rules.IsPlayerTeam(DataTeams.Get(seat.Team.Id))) continue;
                tournament.AddParticipant(seat.Team.Id);
                applied.Add(seat.Team.Id);
            }
        }
        catch
        {
            foreach (var id in applied) tournament.RemoveParticipant(id);
            if (early == null) store.Registrations.Remove(tournament.Id);
            store.Save();
            throw;
        }
        Plugin.Logger.LogInfo($"Regional Major invitations: {tournament.Id}, {FormatField(plan.Initial)}.");
        return true;
    }

    internal static bool Snapshot(TournamentEngine engine, DataTournament tournament, RegionalMajorStore store, bool advance,
        out MajorRegistration registration)
    {
        var today = Today.Date;
        var start = new DateTime(tournament.DateStart.Ticks);
        var previous = start.Year > 2026 ? store.Outcomes.Where(value => value.Finished < today.Ticks)
            .MaxBy(value => value.Finished) : null;
        var availableIds = advance ? null : AsManaged(engine.GetAvailableTeams()).Select(team => team.Id).ToHashSet(StringComparer.Ordinal);
        var candidates = CurrentRosterTable().Where(team => (availableIds == null || availableIds.Contains(team.Id) ||
                Rules.IsPlayerTeam(DataTeams.Get(team.Id))) && !store.WasInAnotherRegion(team, today)).ToArray();
#if DUALROSTER_TESTING
        if (Plugin.TestMode && TestInviteStanding is { } transform) candidates = candidates.Select(transform).ToArray();
#endif
        registration = new MajorRegistration(today.Ticks, start.Ticks, candidates,
            previous?.StageTwoAdvancers ?? Array.Empty<VrsRegion>(), previous?.PlayoffTeams ?? Array.Empty<VrsRegion>(), null);

        var calendar = new AiTournamentCalendar(tournament);
        var available = candidates.Where(candidate => DataTeams.Get(candidate.Id) is { } team &&
            !calendar.ShouldDecline(team, candidate.Standing)).ToArray();
        var proposed = registration with { Candidates = available };
        if (HasReserves(proposed))
        {
            registration = proposed;
            if (available.Length != candidates.Length)
                Plugin.Logger.LogInfo($"Regional Major schedule refusals: {tournament.Name}, teams={candidates.Length - available.Length}.");
            return true;
        }
        return HasReserves(registration);
    }

    private static bool HasReserves(MajorRegistration registration) =>
        registration.Plan()?.Resolve(team => !Rules.IsPlayerTeam(DataTeams.Get(team.Id))) != null;

    internal static IReadOnlyList<string>? InvitedCore(DataTournament tournament, DataTeam team)
    {
        return EntrySeat(tournament, team)?.Team.Players;
    }

    internal static RegionalMajorSeat? EntrySeat(DataTournament tournament, DataTeam team) =>
        tournament.Tier == TournamentType.Major && Current(tournament) is { } registration
            ? (registration.Field ?? registration.Plan()?.Initial)?.FirstOrDefault(seat => seat.Team.Id == team.Id)
            : null;

    internal static RecordedRegionalInvitation? ForDiscovery(DataTournament tournament, DataTeam team)
    {
        if (tournament.Tier != TournamentType.Major || Current(tournament) is not { } registration) return null;
        var roster = registration.Candidates.FirstOrDefault(candidate => candidate.Id == team.Id);
        if (roster == null) return new RecordedRegionalInvitation(registration.InviteDay, null, null, null);
        var field = registration.Field ?? registration.Plan()?.Initial;
        var quota = field?.Count(seat => seat.Team.Region == roster.Region);
        return new RecordedRegionalInvitation(registration.InviteDay, roster.Region, roster.Standing, quota);
    }

    internal static bool? Invited(DataTournament? tournament, DataTeam? team)
    {
        if (tournament is not { Tier: TournamentType.Major, State: TournamentState.Registration } || Current(tournament) is not { } state)
            return null;
        team ??= GlobalValues.DataTeam;
        if (team == null) return false;
        var seat = state.Plan()?.Initial.FirstOrDefault(entry => entry.Team.Id == team.Id);
        return seat != null && IsIntact(seat.Team, team);
    }

    internal static void CloseRegistration(DataTournament tournament)
    {
        if (tournament is not { Tier: TournamentType.Major, State: TournamentState.Qualification } ||
            Current(tournament) is not { } state || state.Field != null ||
            RegionalMajorStore.Active() is not { } store || state.Plan() is not { } plan) return;

        var participants = tournament.Participants;
        var existing = new Dictionary<string, TeamTournamentState>(StringComparer.Ordinal);
        foreach (var entry in participants) existing.Add(entry.Key, entry.Value);
        var calendar = new AiTournamentCalendar(tournament);
        var valid = state.Candidates.Where(team => CanTakeClosedSeat(team, existing.ContainsKey(team.Id), calendar)).ToArray();
        var eligibleIds = valid.Select(team => team.Id).ToHashSet(StringComparer.Ordinal);
        var visaCleared = valid.Where(team => LanVisas.NativeVisaPlans.CanClearAiMajorRoster(tournament, team))
            .Select(team => team.Id).ToHashSet(StringComparer.Ordinal);
        var standard = plan.Resolve(team => eligibleIds.Contains(team.Id));
        var chosen = visaCleared.SetEquals(eligibleIds) ? standard :
            plan.Resolve(team => visaCleared.Contains(team.Id)) ?? standard;
        if (chosen == null)
        {
            Plugin.Logger.LogWarning($"Regional Major {tournament.Id} has no complete same-region reserve field.");
            return;
        }
        var field = chosen.ToArray();
        var chosenIds = field.Select(seat => seat.Team.Id).ToHashSet(StringComparer.Ordinal);
        try
        {
            foreach (var id in existing.Keys.Where(id => !chosenIds.Contains(id))) tournament.RemoveParticipant(id);
            foreach (var id in chosenIds.Where(id => !existing.ContainsKey(id))) tournament.AddParticipant(id);
            store.Registrations[tournament.Id] = state with { Field = field };
            store.Save();
        }
        catch
        {
            participants.Clear();
            foreach (var (id, original) in existing) participants.Add(id, original);
            store.Registrations[tournament.Id] = state;
            throw;
        }
        if (standard != null && !ReferenceEquals(chosen, standard))
            LanVisas.NativeVisaPlans.ReportMajorReplacements(tournament, standard, chosen, visaCleared);
        Plugin.Logger.LogInfo($"Regional Major field locked: {tournament.Id}, {FormatField(field)}.");
    }

    internal static IReadOnlyDictionary<string, int>? SeedStages(DataTournament tournament) => Current(tournament)?.Field?
        .ToDictionary(seat => seat.Team.Id, seat => seat.Stage, StringComparer.Ordinal);

    internal static void RecordOutcome(DataTournament tournament)
    {
        if (tournament is not { Tier: TournamentType.Major } || tournament.Stages is not { Count: >= 4 } stages ||
            RegionalMajorStore.Active() is not { } store) return;
        var end = tournament.DateEnd.Ticks;
        if (store.Outcomes.Any(value => value.Finished == end)) return;

        var preEvent = Current(tournament)?.Field?.ToDictionary(seat => seat.Team.Id, seat => seat.Team.Region, StringComparer.Ordinal);
        var stageTwo = ObservedRegions(AsManaged(stages[1].GetAdvancedTeams()).Select(team => team.TeamId), preEvent);
        var playoffs = ObservedRegions(AsManaged(stages[3].Participants).Select(team => team.TeamId), preEvent);
        if (MajorRegionalQuotas.FromPrevious(stageTwo, playoffs) == null) return;
        store.Outcomes.Add(new MajorOutcome(end, stageTwo, playoffs));
        store.Save();
    }

    internal static void RecordMonth()
    {
        if (RegionalMajorStore.Active() is not { } store) return;
        var now = Today;
        var month = new DateTime(now.Year, now.Month, 1);
        if (store.Months.Any(entry => entry.Month == month.Ticks)) return;
        var table = CurrentRosterTable();
        if (table.Length == 0) return;
        store.Months.Add(new RegionalRosterMonth(month.Ticks,
            table.ToDictionary(roster => roster.Id, roster => roster.Region, StringComparer.Ordinal)));
        store.Months.RemoveAll(entry => entry.Month < month.AddMonths(-4).Ticks);
        foreach (var id in store.Registrations.Where(entry => entry.Value.Starts < month.AddMonths(-4).Ticks)
                     .Select(entry => entry.Key).ToArray())
            store.Registrations.Remove(id);
        foreach (var id in store.EarlyInvitations.Where(entry => entry.Value.Starts < month.AddMonths(-4).Ticks)
                     .Select(entry => entry.Key).ToArray())
            store.EarlyInvitations.Remove(id);
        store.Save();
    }

    internal static RegionalRoster[] CurrentRosterTable()
    {
        var native = DataTeams.ERSTable();
        if (native == null) return Array.Empty<RegionalRoster>();
        var result = new List<RegionalRoster>(native.Count);
        for (var i = 0; i < native.Count; i++)
        {
            var team = native[i];
            if (team?.IsDisbanded != false || team.MainSquad is not { Count: 5 } line) continue;
            var players = AsManaged(line).ToArray();
            if (players.Distinct(StringComparer.Ordinal).Count() != 5 || RegionOf(players) is not { } region) continue;
            result.Add(new RegionalRoster(team.Id, Rules.SeatKey(team), region, i + 1, players));
        }
        return result.ToArray();
    }

    private static bool IsIntact(RegionalRoster roster, DataTeam team) =>
        !team.IsDisbanded && team.MainSquad is { Count: 5 } line && RegionalInvitePlan.HasSameFive(roster, AsManaged(line));

    private static bool CanTakeClosedSeat(RegionalRoster roster, bool hasEntry, AiTournamentCalendar calendar)
    {
        var team = DataTeams.Get(roster.Id);
        if (team == null || !IsIntact(roster, team)) return false;
        if (Rules.IsPlayerTeam(team)) return hasEntry;
        return !calendar.ShouldDecline(team, roster.Standing);
    }

    private static VrsRegion[] ObservedRegions(IEnumerable<string> ids, IReadOnlyDictionary<string, VrsRegion>? preEvent) => ids
        .Distinct(StringComparer.Ordinal).Select(id => preEvent != null && preEvent.TryGetValue(id, out var region)
            ? region : RegionOf(AsManaged(DataTeams.Get(id)?.MainSquad))).OfType<VrsRegion>().ToArray();

    private static VrsRegion? RegionOf(IEnumerable<string> players) =>
        VrsRegions.ForLineup(players.Select(id => DataPlayers.Get(id)?.Country));

    private static IEnumerable<T> AsManaged<T>(Il2CppSystem.Collections.Generic.List<T>? values)
    {
        if (values == null) yield break;
        for (var i = 0; i < values.Count; i++) yield return values[i];
    }

    private static MajorRegistration? Current(DataTournament tournament)
    {
        var store = RegionalMajorStore.Active();
        return store != null && store.Registrations.TryGetValue(tournament.Id, out var state) &&
            state.Starts == tournament.DateStart.Ticks && state.InviteDay <= Today.Ticks ? state : null;
    }

    private static string FormatField(IReadOnlyCollection<RegionalMajorSeat> field) => string.Join(" | ", VrsRegions.All.Select(region =>
        $"{region}: {string.Join("/", Enumerable.Range(1, 3).Select(stage => field.Count(seat => seat.Team.Region == region && seat.Stage == stage)))}"));
}
