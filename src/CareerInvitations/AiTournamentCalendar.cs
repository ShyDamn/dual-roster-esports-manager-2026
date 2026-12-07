using HarmonyLib;
using NativeTeams = Il2CppSystem.Collections.Generic.List<DataTeam>;

namespace DualRoster.CareerInvitations;

internal sealed class AiTournamentCalendar
{
    private readonly DataTournament _target;
    private readonly EventCommitment _slot;
    private readonly DataTournament[] _nearby;
    private readonly EventCommitment[] _futureHigherEvents;
    internal DataTournament Tournament => _target;

    internal AiTournamentCalendar(DataTournament tournament)
    {
        _target = tournament;
        _slot = Describe(tournament);
        _nearby = DataTournaments.GetByDateRange(tournament.DateStart.AddDays(-27), tournament.DateEnd.AddDays(11), null)
            .ToArray().Where(candidate => candidate != null && candidate.Id != tournament.Id).ToArray();
        _futureHigherEvents = _nearby.Where(candidate => candidate.State is TournamentState.Upcoming or TournamentState.Registration)
            .Select(Describe).Where(candidate => candidate.Prestige >= 3 && candidate.Prestige > _slot.Prestige).ToArray();
    }

    internal bool ShouldDecline(DataTeam team, int standing)
    {
        if (NationalWorldCup.NationalWorldCupPolicy.IsRuleActive(_target))
        {
            var registered = Rules.Registered(_target, team);
            var eligible = NationalWorldCup.NationalWorldCupPolicy.IsEligibleClub(team);
            if (!NationalWorldCup.NationalClubRosterPolicy.CanAutoSelect(true, Rules.IsPlayerTeam(team), registered, eligible))
                return true;
        }
        if (Rules.IsPlayerTeam(team)) return false;
        var booked = _nearby.Where(candidate => Rules.Registered(candidate, team)).Select(Describe).ToArray();
        return !ParticipationPolicy.CanTakeDirectInvite(_slot.Prestige, standing) ||
            ParticipationPolicy.ShouldDecline(_slot, standing, booked, _futureHigherEvents);
    }

    private static EventCommitment Describe(DataTournament tournament) => new(new DateTime(tournament.DateStart.Ticks).Date,
        new DateTime(tournament.DateEnd.Ticks).Date, tournament.Tier switch
        {
            TournamentType.Major => 4,
            TournamentType.T1 => 3,
            TournamentType.T2 => 2,
            _ => 1
        }, tournament.IsLan);

    internal static bool SupportsGenericField(DataTournament? tournament) =>
        NationalWorldCup.NationalWorldCupPolicy.IsRuleActive(tournament) ||
        tournament is { State: TournamentState.Registration, Tier: TournamentType.T1 or TournamentType.T2 or TournamentType.T3 }
        && !CareerQualifiers.LinkedQualifierRuntime.IsManaged(tournament);
}

// Keep native selection local to the registration pass.
[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList))]
internal static class AiTournamentSelectionScope
{
    [ThreadStatic] internal static DataTournament? Event;

    private static void Prefix(DataTournament tournament, out DataTournament? __state)
    {
        __state = Event;
        Event = AiTournamentCalendar.SupportsGenericField(tournament) ? tournament : null;
    }

    private static void Finalizer(DataTournament? __state) => Event = __state;
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredListWithQualifications))]
internal static class AiTournamentQualificationSelectionScope
{
    private static void Prefix(DataTournament tournament, out DataTournament? __state)
    {
        __state = AiTournamentSelectionScope.Event;
        if (NationalWorldCup.NationalWorldCupPolicy.IsRuleActive(tournament))
            AiTournamentSelectionScope.Event = tournament;
    }

    private static void Finalizer(DataTournament? __state) => AiTournamentSelectionScope.Event = __state;
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.PickTeamsWithoutOrgDuplicates))]
internal static class AiTournamentDeclinesPatch
{
    private static void Postfix(NativeTeams availableTeams, int skip, int targetCount, ref NativeTeams __result)
    {
        if (AiTournamentSelectionScope.Event is not { } tournament || __result == null || availableTeams == null) return;
        try
        {
            var calendar = new AiTournamentCalendar(tournament);
            var nationalCup = NationalWorldCup.NationalWorldCupPolicy.IsRuleActive(tournament);
            var order = availableTeams.ToArray().Select(team => team);
            var planned = EarlyInvites.FrozenAiOrder(tournament);
            if (planned != null)
                order = order.OrderBy(team => planned.GetValueOrDefault(team.Id, int.MaxValue));
            else if (tournament.Tier == TournamentType.T1 || nationalCup)
                order = order.OrderBy(WorldRank);

            var original = __result.ToArray();
            var start = nationalCup || tournament.Tier == TournamentType.T1 ? 0 : Math.Max(0, skip);
            var kept = SelectField(order.Skip(start), original, targetCount, calendar,
                planned != null || tournament.Tier == TournamentType.T1 && !nationalCup);
            if (kept.Count == original.Length && kept.Select(team => team.Id).SequenceEqual(original.Select(team => team.Id))) return;

            __result = new NativeTeams();
            foreach (var team in kept) __result.Add(team);
            var displaced = original.Where(team => kept.All(chosen => chosen.Id != team.Id)).Select(team => team.Id);
            var replacements = kept.Where(team => original.All(chosen => chosen.Id != team.Id)).Select(team => team.Id);
            Plugin.Logger.LogInfo($"Tournament AI invitation replacements for {tournament.Name}: {string.Join(",", displaced)} -> {string.Join(",", replacements)}.");
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"AI invitation selection kept the native field: {error.Message}");
        }
    }

    private static int WorldRank(DataTeam team)
    {
        var rank = DataTeams.GetFullSquadERSPlace(team);
        return rank > 0 ? rank : int.MaxValue;
    }

    private static List<DataTeam> SelectField(IEnumerable<DataTeam> order, DataTeam[] original, int targetCount,
        AiTournamentCalendar calendar, bool frozenOrder)
    {
        var wanted = NationalWorldCup.NationalWorldCupPolicy.IsRuleActive(calendar.Tournament)
            ? Math.Max(0, targetCount) : Math.Min(targetCount, original.Length);
        var chosen = new List<DataTeam>(wanted);
        var groups = new HashSet<string>(StringComparer.Ordinal);
        if (!frozenOrder)
            foreach (var team in original)
                if (!calendar.ShouldDecline(team, DataTeams.GetFullSquadERSPlace(team))) Add(team);
        foreach (var team in order)
        {
            if (chosen.Count == wanted) break;
            if (!calendar.ShouldDecline(team, DataTeams.GetFullSquadERSPlace(team))) Add(team);
        }
        return chosen;

        void Add(DataTeam team)
        {
            var key = Rules.SeatKey(team);
            if (chosen.Count < wanted && key.Length > 0 && groups.Add(key)) chosen.Add(team);
        }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible))]
internal static class TierTwoDirectInvitePatch
{
    private static void Postfix(DataTournament __0, DataTeam __1, ref bool __result)
    {
        if (!__result || __0 is not { Tier: TournamentType.T2 } || CareerQualifiers.LinkedQualifierRuntime.IsManaged(__0)) return;
        var team = __1 ?? GlobalValues.DataTeam;
        if (team == null || Rules.Registered(__0, team)) return;
        __result = ParticipationPolicy.CanTakeDirectInvite(2, DataTeams.GetFullSquadERSPlace(team));
    }
}
