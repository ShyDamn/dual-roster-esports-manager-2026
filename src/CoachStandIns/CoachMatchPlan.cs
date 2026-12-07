namespace DualRoster.CoachStandIns;

internal sealed record CoachMatchPlan(string MatchId, DataTeam Team, CoachStandInEntry Entry)
{
    internal static CoachMatchPlan? For(DataMatch? match)
    {
        if (match is not { IsMatchOver: false } || GlobalValues.DataTeam is not { } club ||
            string.IsNullOrEmpty(match.TournamentId) || CoachStandInStore.Open() is not { } store ||
            DataTournaments.Get(match.TournamentId) is not { State: not TournamentState.Finished } tournament)
            return null;
        return ForTeam(match, tournament, store, match.Team1, club) ??
            ForTeam(match, tournament, store, match.Team2, club);
    }

    private static CoachMatchPlan? ForTeam(DataMatch match, DataTournament tournament, CoachStandInStore store,
        DataTeam? team, DataTeam club)
    {
        if (team == null || !ChildOfClub(team, club) || !Rules.Registered(tournament, team) ||
            store.Find(tournament.Id, team.Id) is not { InjuredId: not null, Returned: false } entry ||
            CoachStandInService.Coach(team, entry) == null ||
            CoachStandInService.InjuredStarter(team, entry.Core)?.Id != entry.InjuredId ||
            store.HasOtherActiveCoach(entry.Identity.StaffId, tournament.Id, team.Id))
            return null;
        return new(match.Id, team, entry);
    }

    private static bool ChildOfClub(DataTeam squad, DataTeam club) =>
        squad.Id == club.Id || squad.IsAcademy && squad.OriginTeamId == club.Id;

    internal void RegisterAppearance(DataMatch match)
    {
        if (Entry.FirstMatchId != null || !match.MapStats.ToArray().Any(map => map.GetPlayerTeam(Entry.Identity.Id) == Team.Id) ||
            CoachStandInStore.Open() is not { } store) return;
        var latest = store.Find(Entry.TournamentId, Entry.TeamId);
        if (latest is { FirstMatchId: null, Returned: false })
            store.Put(latest with { FirstMatchId = match.Id });
    }

    internal static void PlayerRecovered(PhysicalStatus status)
    {
        if (status._user?.TryCast<DataPlayer>() is not { TeamId.Length: > 0 } player ||
            status.CurrentStatus != PhysicalStatusType.Active || !Rules.IsPlayerTeam(DataTeams.Get(player.TeamId)) ||
            CoachStandInStore.Open() is not { } store) return;
        foreach (var entry in store.ActiveFor(player.Id))
            if (entry.TeamId == player.TeamId)
                store.Put(entry.FirstMatchId == null ? entry with { InjuredId = null } : entry with { Returned = true });
    }
}
