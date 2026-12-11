using DualRoster.RegionalVrs;

namespace DualRoster.CareerQualifiers;

internal static class AtlantaQualifierRuntime
{
    internal static bool Manages(DataTournament? tournament) => AtlantaQualifierFormat.GetRole(tournament) switch
    {
        AtlantaQualifierRole.Open or AtlantaQualifierRole.Closed => true,
        AtlantaQualifierRole.Lan => AtlantaQualifierFormat.Find(AtlantaQualifierRole.Closed) != null,
        _ => false
    };

    internal static bool? Eligibility(DataTournament? tournament, DataTeam? team, bool invitation)
    {
        if (tournament is not { State: TournamentState.Registration } || !Manages(tournament)) return null;
        team ??= GlobalValues.DataTeam;
        if (team == null || team.IsDisbanded || team.MainSquad is not { Count: 5 }) return false;
        if (Rules.Registered(tournament, team)) return !invitation;
        return AtlantaQualifierFormat.GetRole(tournament) switch
        {
            AtlantaQualifierRole.Open => !invitation && !DirectClosedOrLan(WorldOrder()).Contains(SeatOf(team)),
            AtlantaQualifierRole.Closed => EligibleIds(AtlantaQualifierRole.Closed).Contains(team.Id),
            AtlantaQualifierRole.Lan => EligibleIds(AtlantaQualifierRole.Lan).Contains(team.Id),
            _ => null
        };
    }

    internal static void CaptureSnapshot()
    {
        var date = GlobalValues.CurrentDate.Date;
        if (date.Ticks < AtlantaQualifierFormat.InviteDay.Ticks || date.Ticks > AtlantaQualifierFormat.InviteDay.AddDays(7).Ticks ||
            RegionalMajorStore.Active() is not { Atlanta2026Order: null } store ||
            AtlantaQualifierFormat.Find(AtlantaQualifierRole.Closed) == null) return;
        var order = NativeRegionalMajor.CurrentRosterTable();
        if (order.Length < AtlantaQualifierFormat.FieldSize) return;
        store.Atlanta2026Order = order;
        try { store.Save(); }
        catch
        {
            store.Atlanta2026Order = null;
            throw;
        }
    }

    internal static string[] Earned(DataTournament? source)
    {
        var role = AtlantaQualifierFormat.GetRole(source);
        var plan = AtlantaQualifierFormat.Plan(role);
        if (source is not { State: TournamentState.InProgress or TournamentState.Finished } || plan == null ||
            source.Stages is not { Count: 1 } stages || AtlantaNativeBracket.Plan(stages[0]) != plan) return Array.Empty<string>();
        var winners = AtlantaNativeBracket.Earned(stages[0]);
        var desired = role == AtlantaQualifierRole.Open ? AtlantaQualifierFormat.OpenPlaces : AtlantaQualifierFormat.GlobalLanPlaces;
        if (winners.Length == desired) return winners;
        if (source.State != TournamentState.Finished) return Array.Empty<string>();
        return source.FinalList.ToArray().Where(entry => entry.Place > 0 && entry.Place <= desired)
            .OrderBy(entry => entry.Place).Select(entry => entry.TeamId).Distinct(StringComparer.Ordinal).ToArray();
    }

    internal static void SendAvailableNotices(TournamentEngine engine, DataTournament? target)
    {
        if (target is not { State: TournamentState.Registration } || !Manages(target) ||
            AtlantaQualifierFormat.GetRole(target) == AtlantaQualifierRole.Open ||
            GlobalValues.DataTeam is not { } club || DataEmails.Emails == null) return;
        foreach (var team in new[] { club, club.GetAcademyTeam() })
        {
            if (team == null || Eligibility(target, team, true) != true) continue;
            if (DataEmails.Emails.ToArray().Any(email => email.IsIncoming && Invitations.Content(email) is { } content &&
                    content.TournamentData?.Id == target.Id && content.ForAcademy == team.IsAcademy)) continue;
            engine.SendInviteEmail(target, team, team.IsAcademy);
        }
    }

    internal static void NotifyNext(DataTournament source)
    {
        var target = AtlantaQualifierFormat.GetRole(source) switch
        {
            AtlantaQualifierRole.Open => AtlantaQualifierRole.Closed,
            AtlantaQualifierRole.Closed => AtlantaQualifierRole.Lan,
            _ => AtlantaQualifierRole.None
        };
        if (target != AtlantaQualifierRole.None) SendAvailableNotices(TournamentEngine.Instance, AtlantaQualifierFormat.Find(target));
    }

    internal static void CloseRegistration(DataTournament tournament)
    {
        if (tournament is not { State: TournamentState.Qualification, Participants: not null } || !Manages(tournament)) return;
        var role = AtlantaQualifierFormat.GetRole(tournament);
        var original = new Dictionary<string, TeamTournamentState>(StringComparer.Ordinal);
        foreach (var entry in tournament.Participants) original.Add(entry.Key, entry.Value);
        var order = WorldOrder();
        var field = SelectField(tournament, role, order, original.Keys.ToHashSet(StringComparer.Ordinal));
        if (field.Length != AtlantaQualifierFormat.FieldSize)
            Plugin.Logger.LogWarning($"Atlanta {role} field has {field.Length}/{AtlantaQualifierFormat.FieldSize} eligible rosters.");
        ApplyField(tournament, original, field);
    }

    private static string[] SelectField(DataTournament tournament, AtlantaQualifierRole role, RegionalRoster[] order, HashSet<string> entered)
    {
        var closed = role == AtlantaQualifierRole.Open ? AtlantaQualifierFormat.Find(AtlantaQualifierRole.Closed) : null;
        var through = closed?.DateEnd ?? tournament.DateEnd;
        var conflicting = DataTournaments.GetByDateRange(tournament.DateStart.AddDays(-14), through.AddDays(14), null)
            .ToArray().Where(other => other.Id != tournament.Id && other.Id != closed?.Id &&
                other.State is TournamentState.Registration or TournamentState.Qualification or TournamentState.InProgress &&
                other.DateStart.Ticks <= through.Ticks && tournament.DateStart.Ticks <= other.DateEnd.Ticks).ToArray();
        var upstream = AtlantaQualifierFormat.Find(role switch
        {
            AtlantaQualifierRole.Closed => AtlantaQualifierRole.Open,
            AtlantaQualifierRole.Lan => AtlantaQualifierRole.Closed,
            _ => AtlantaQualifierRole.None
        });
        var earned = Earned(upstream);
        // The Open path can finish on the same native tick as the Closed seeding deadline.
        // Its winners carry their entry without a second mandatory acceptance window.
        if (role == AtlantaQualifierRole.Closed) entered.UnionWith(earned);
        var candidates = order.Where(roster => IsAvailable(roster, entered, conflicting)).ToDictionary(roster => roster.Id,
            roster => new QualifierCandidate(roster.Id, roster.SeatKey), StringComparer.Ordinal);
        if (role == AtlantaQualifierRole.Open)
        {
            var excluded = DirectClosedOrLan(order);
            var openOrder = order.Where(roster => !excluded.Contains(roster.SeatKey)).Select(roster => roster.Id);
            return QualifierSeatPolicy.FinalField(AtlantaQualifierFormat.FieldSize, openOrder.Where(entered.Contains), openOrder, candidates);
        }

        var places = role == AtlantaQualifierRole.Closed ? AtlantaQualifierFormat.OpenPlaces : AtlantaQualifierFormat.GlobalLanPlaces;
        // The next highest finishers replace any winner who declines or no longer has an eligible roster.
        var replacements = earned.Length != 0 && upstream?.FinalList is { } final
            ? final.ToArray().Where(entry => entry.Place > places).OrderBy(entry => entry.Place).Select(entry => entry.TeamId)
            : Enumerable.Empty<string>();
        var qualifiers = QualifierSeatPolicy.FinalField(places, earned, replacements, candidates);
        var direct = role == AtlantaQualifierRole.Closed ? ClosedOrder(order) : order.Select(roster => roster.Id);
        return QualifierSeatPolicy.FinalField(AtlantaQualifierFormat.FieldSize, qualifiers, direct, candidates);
    }

    private static bool IsAvailable(RegionalRoster roster, HashSet<string> entered, IReadOnlyList<DataTournament> conflicts)
    {
        if (DataTeams.Get(roster.Id) is not { IsDisbanded: false, MainSquad.Count: 5 } team) return false;
        if (Rules.IsPlayerTeam(team) && !entered.Contains(roster.Id)) return false;
        return !conflicts.Any(other => other.IsActiveParticipant(roster.Id));
    }

    private static HashSet<string> EligibleIds(AtlantaQualifierRole role)
    {
        var order = WorldOrder();
        var upstream = AtlantaQualifierFormat.Find(role == AtlantaQualifierRole.Closed ? AtlantaQualifierRole.Open : AtlantaQualifierRole.Closed);
        var direct = role == AtlantaQualifierRole.Closed
            ? ClosedOrder(order).Take(AtlantaQualifierFormat.FieldSize - AtlantaQualifierFormat.OpenPlaces)
            : order.DistinctBy(roster => roster.SeatKey).Take(AtlantaQualifierFormat.FieldSize - AtlantaQualifierFormat.GlobalLanPlaces)
                .Select(roster => roster.Id);
        return direct.Concat(Earned(upstream)).ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string> DirectClosedOrLan(RegionalRoster[] order) => order.DistinctBy(roster => roster.SeatKey)
        .Take(AtlantaQualifierFormat.FirstClosedInvite - 1 + AtlantaQualifierFormat.FieldSize - AtlantaQualifierFormat.OpenPlaces)
        .Select(roster => roster.SeatKey).ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> ClosedOrder(RegionalRoster[] order) => order.DistinctBy(roster => roster.SeatKey)
        .Skip(AtlantaQualifierFormat.FirstClosedInvite - 1).Select(roster => roster.Id);

    private static RegionalRoster[] WorldOrder() => RegionalMajorStore.Active()?.Atlanta2026Order ?? NativeRegionalMajor.CurrentRosterTable();

    private static string SeatOf(DataTeam team) => Rules.SeatKey(team);

    private static void ApplyField(DataTournament tournament, Dictionary<string, TeamTournamentState> original, string[] field)
    {
        var chosen = field.ToHashSet(StringComparer.Ordinal);
        try
        {
            foreach (var id in original.Keys.Where(id => !chosen.Contains(id))) tournament.RemoveParticipant(id);
            foreach (var id in field.Where(id => !original.ContainsKey(id))) tournament.AddParticipant(id);
        }
        catch
        {
            tournament.Participants.Clear();
            foreach (var (id, state) in original) tournament.Participants.Add(id, state);
            throw;
        }
    }
}
