using DualRoster.RegionalVrs;
using DualRoster.CareerInvitations;

namespace DualRoster.CareerQualifiers;

internal enum QualifierEventRole { None, OpenCup, RegionalFinal, ProLeague }

internal static class LinkedQualifierRuntime
{
    private static readonly DateTime EarliestFinalsDeadline = EclSeason52.EuropeCups[^1].FinalDay.AddDays(2);

    internal static bool IsManaged(DataTournament? tournament) =>
        Role(tournament) != QualifierEventRole.None || AtlantaQualifierRuntime.Manages(tournament);

    internal static QualifierEventRole Role(DataTournament? tournament)
    {
        if (tournament == null) return QualifierEventRole.None;
        if (EclSeason52.IsCup(tournament.CupId)) return QualifierEventRole.OpenCup;
        if (tournament.CupId == EclSeason52.EuropeFinals.Key) return QualifierEventRole.RegionalFinal;
        return tournament.Tier == TournamentType.T1 && tournament.DateEnd.Year == 2027 &&
            (tournament.CupId == EclSeason52.ProLeagueKey ||
                StringComparer.OrdinalIgnoreCase.Equals(tournament.Name, EclSeason52.ProLeagueName))
            ? QualifierEventRole.ProLeague : QualifierEventRole.None;
    }

    internal static void KeepFinalsWindowOpen(DataTournament tournament)
    {
        if (Role(tournament) != QualifierEventRole.RegionalFinal || tournament.State != TournamentState.Upcoming) return;
        var shortfall = (EarliestFinalsDeadline - new DateTime(tournament.DateQualification.Ticks)).Days;
        if (shortfall > 0) tournament.DateEnd = tournament.DateEnd.AddDays(shortfall);
    }

    internal static bool? Eligibility(DataTournament? tournament, DataTeam? team, bool invitation)
    {
        if (tournament is not { State: TournamentState.Registration }) return null;
        var role = Role(tournament);
        if (role == QualifierEventRole.None) return null;
        team ??= GlobalValues.DataTeam;
        if (team == null || !Rules.IsPlayerTeam(team)) return null;
        if (Rules.Registered(tournament, team)) return !invitation;
        if (role == QualifierEventRole.OpenCup)
            return !invitation && EuropeanRosters(false).Any(roster => roster.Id == team.Id);
        if (role == QualifierEventRole.RegionalFinal)
            return RegionalSlots(EuropeanRosters(true)).Contains(team.Id, StringComparer.Ordinal);
        return ProLeagueChampion() == team.Id ? true : null;
    }

    internal static void CloseRegistration(TournamentEngine engine, DataTournament tournament)
    {
        if (tournament.State != TournamentState.Qualification || tournament.Participants == null) return;
        switch (Role(tournament))
        {
            case QualifierEventRole.OpenCup:
                SeedRegionalField(engine, tournament, false);
                break;
            case QualifierEventRole.RegionalFinal:
                SeedRegionalField(engine, tournament, true);
                break;
            case QualifierEventRole.ProLeague:
                SeatProLeagueChampion(engine, tournament);
                break;
        }
    }

    internal static void AfterCupFinished(DataTournament source)
    {
        if (Role(source) != QualifierEventRole.OpenCup || source.State != TournamentState.Finished) return;
        var finals = SeasonEvents().FirstOrDefault(candidate => Role(candidate) == QualifierEventRole.RegionalFinal);
        if (finals is not { State: TournamentState.Registration } || DataEmails.Emails == null ||
            GlobalValues.DataTeam is not { } club) return;
        var eligible = RegionalSlots(EuropeanRosters(true));
        Invite(club);
        Invite(club.GetAcademyTeam());

        void Invite(DataTeam? team)
        {
            if (team == null || Rules.Registered(finals, team) || !eligible.Contains(team.Id, StringComparer.Ordinal)) return;
            var hasInvitation = DataEmails.Emails.ToArray().Any(email => email.IsIncoming &&
                Invitations.Content(email) is { } content && content.TournamentData?.Id == finals.Id &&
                content.ForAcademy == team.IsAcademy);
            if (!hasInvitation)
                TournamentEngine.Instance.SendInviteEmail(finals, team, team.IsAcademy);
        }
    }

    private static void SeedRegionalField(TournamentEngine engine, DataTournament tournament, bool finals)
    {
        var existing = Entries(tournament);
        var available = engine.GetAvailableTeams().ToArray().Select(team => team.Id).ToHashSet(StringComparer.Ordinal);
        var rosters = EuropeanRosters(finals);
        if (!finals)
            rosters = rosters.Where(team => Rules.IsPlayerTeam(DataTeams.Get(team.Id)) ||
                ParticipationPolicy.ShouldEnterChallengerCup(team.Standing)).ToArray();
        var candidates = rosters.Where(team => existing.ContainsKey(team.Id) || available.Contains(team.Id)).ToArray();
        var earned = finals ? RegionalSlots(rosters) : candidates.Where(team =>
            existing.ContainsKey(team.Id) && Rules.IsPlayerTeam(DataTeams.Get(team.Id))).Select(team => team.Id).ToArray();
        var ranked = candidates.Where(team => !finals || !Rules.IsPlayerTeam(DataTeams.Get(team.Id)) || earned.Contains(team.Id))
            .Select(team => team.Id);
        var field = QualifierSeatPolicy.FinalField(tournament.ParticipantCountTarget, earned, ranked, Candidates(candidates));
        if (field.Length != tournament.ParticipantCountTarget)
        {
            Plugin.Logger.LogWarning($"ESL qualifier {tournament.CupId}: only {field.Length} available European rosters.");
            return;
        }
        ApplyField(tournament, existing, field);
        Plugin.Logger.LogInfo($"ESL qualifier field locked: {tournament.CupId}, {field.Length} rosters.");
    }

    private static void SeatProLeagueChampion(TournamentEngine engine, DataTournament tournament)
    {
        var champion = ProLeagueChampion();
        if (champion == null || DataTeams.Get(champion) is not { IsDisbanded: false, MainSquad.Count: 5 } team ||
            Rules.Registered(tournament, team) || Rules.IsPlayerTeam(team)) return;
        if (!engine.GetAvailableTeams().ToArray().Any(candidate => candidate.Id == champion) &&
            HasCompetingCommitment(tournament, champion)) return;
        var existing = Entries(tournament);
        var field = existing.Keys.ToList();
        var championGroup = Rules.SeatKey(team);
        var toReplace = field.LastOrDefault(id => Rules.SeatKey(DataTeams.Get(id)) == championGroup);
        if (toReplace == null && field.Count >= tournament.ParticipantCountTarget)
            toReplace = field.Where(id => !Rules.IsPlayerTeam(DataTeams.Get(id))).MaxBy(id => DataTeams.GetFullSquadERSPlace(DataTeams.Get(id)));
        if (toReplace != null) field.Remove(toReplace);
        field.Add(champion);
        ApplyField(tournament, existing, field);
        Plugin.Logger.LogInfo($"ESL Pro League wildcard confirmed: {tournament.Id}, {champion}.");
    }

    private static bool HasCompetingCommitment(DataTournament target, string teamId)
    {
        return DataTournaments.GetByDateRange(target.DateStart.AddDays(-21), target.DateEnd.AddDays(21), null)
            .ToArray().Any(other => other.Id != target.Id && other.DateStart.Ticks <= target.DateEnd.Ticks &&
                target.DateStart.Ticks <= other.DateEnd.Ticks && other.IsActiveParticipant(teamId));
    }

    private static RegionalRoster[] EuropeanRosters(bool wildcard) => NativeRegionalMajor.CurrentRosterTable()
        .Where(team => team.Region == VrsRegion.Europe && (!wildcard || team.Standing > ParticipationPolicy.TierTwoInviteCutoff)).ToArray();

    private static string[] RegionalSlots(IReadOnlyList<RegionalRoster> rosters)
    {
        var cups = SeasonEvents().Where(tournament => Role(tournament) == QualifierEventRole.OpenCup &&
            tournament.State == TournamentState.Finished).OrderBy(tournament => tournament.DateEnd.Ticks).Select(Results).ToArray();
        return QualifierSeatPolicy.EarnedSeats(cups, Candidates(rosters));
    }

    private static string? ProLeagueChampion()
    {
        var finals = SeasonEvents().FirstOrDefault(tournament => Role(tournament) == QualifierEventRole.RegionalFinal &&
            tournament.State == TournamentState.Finished);
        return finals == null ? null : Results(finals).Winner;
    }

    private static DataTournament[] SeasonEvents()
    {
        var seasonStart = new Il2CppSystem.DateTime(2026, 7, 1);
        return DataTournaments.GetByDateRange(seasonStart, seasonStart.AddMonths(7), null).ToArray();
    }

    private static CupResult Results(DataTournament tournament)
    {
        string? winner = null;
        string? runnerUp = null;
        foreach (var entry in tournament.FinalList)
        {
            if (entry.Place == 1) winner = entry.TeamId;
            if (entry.Place == 2) runnerUp = entry.TeamId;
        }
        return new CupResult(winner, runnerUp);
    }

    private static Dictionary<string, QualifierCandidate> Candidates(IEnumerable<RegionalRoster> rosters) =>
        rosters.ToDictionary(team => team.Id, team => new QualifierCandidate(team.Id, team.SeatKey), StringComparer.Ordinal);

    private static Dictionary<string, TeamTournamentState> Entries(DataTournament tournament)
    {
        var entries = new Dictionary<string, TeamTournamentState>(StringComparer.Ordinal);
        foreach (var item in tournament.Participants) entries.Add(item.Key, item.Value);
        return entries;
    }

    private static void ApplyField(DataTournament tournament, IReadOnlyDictionary<string, TeamTournamentState> existing,
        IReadOnlyCollection<string> field)
    {
        var target = field.ToHashSet(StringComparer.Ordinal);
        try
        {
            foreach (var id in existing.Keys.Where(id => !target.Contains(id))) tournament.RemoveParticipant(id);
            foreach (var id in field.Where(id => !existing.ContainsKey(id))) tournament.AddParticipant(id);
        }
        catch
        {
            tournament.Participants.Clear();
            foreach (var (id, entry) in existing) tournament.Participants.Add(id, entry);
            throw;
        }
    }
}
