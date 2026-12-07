using HarmonyLib;
using DualRoster.Shared;

namespace DualRoster.NationalWorldCup;

internal static class NationalWorldCupPolicy
{
    private static readonly object CountryCacheLock = new();
    private static HashSet<string>? _knownCountries;

    internal static bool IsEwcTournament(DataTournament? tournament) => tournament != null &&
        (NationalClubRosterPolicy.IsEwcTournamentIdentity(tournament.CupId, tournament.Name) ||
         NationalClubRosterPolicy.IsEwcTournamentIdentity(tournament.Id, tournament.Name));

    internal static bool IsNewFormatEvent(DataTournament? tournament) => IsEwcTournament(tournament);

    internal static bool IsEligibleClub(DataTeam? team) =>
        team != null && Eligibility(team) == NationalClubEligibility.Eligible;

    internal static string? RegistrationRestriction(DataTournament? tournament, DataTeam? team)
    {
        if (!IsEwcTournament(tournament) || team == null || Rules.Registered(tournament!, team) ||
            tournament!.State is not (TournamentState.Upcoming or TournamentState.Registration)) return null;

        var issue = Eligibility(team);
        return issue switch
        {
            NationalClubEligibility.Eligible => null,
            NationalClubEligibility.MissingFiveStarters or NationalClubEligibility.DuplicateStarter =>
                UiText.T("Для EWC нужны пять разных игроков в основе.", "EWC requires five distinct active starters."),
            NationalClubEligibility.UnknownCountry =>
                UiText.T("Не удалось определить страну клуба или игрока для проверки EWC.", "EWC eligibility cannot be checked because a club or player country is unknown."),
            _ => UiText.T("EWC допускает состав из пяти игроков страны клуба.", "EWC requires all five starters to share the club's country.")
        };
    }

    internal static bool CanRegister(DataTournament? tournament, DataTeam? team) =>
        IsEwcTournament(tournament) && team != null &&
        (Rules.Registered(tournament!, team) || IsEligibleClub(team));

    internal static bool IsRuleActive(DataTournament? tournament) => IsEwcTournament(tournament) &&
        tournament!.State is TournamentState.Upcoming or TournamentState.Registration or TournamentState.Qualification;

    internal static bool? NativeParticipation(DataTournament? tournament, DataTeam? team, bool invitation)
    {
        if (!IsRuleActive(tournament) || team == null) return null;
        if (invitation && Rules.IsPlayerTeam(team)) return false;
        if (Rules.Registered(tournament!, team)) return true;
        if (tournament!.State is not (TournamentState.Upcoming or TournamentState.Registration or TournamentState.Qualification) ||
            !IsEligibleClub(team))
            return false;
        return !HasConflictingActiveTournament(tournament, team);
    }

    internal static void RevalidateAtRegistrationClose(DataTournament? tournament)
    {
        if (!IsEwcTournament(tournament) || tournament!.State != TournamentState.Qualification ||
            tournament.Participants == null || tournament.MatchIdList is { Count: > 0 }) return;

        var invalidIds = new List<string>();
        foreach (var entry in tournament.Participants)
        {
            if (!IsEligibleClub(DataTeams.Get(entry.Key))) invalidIds.Add(entry.Key);
        }
        foreach (var id in invalidIds) tournament.RemoveParticipant(id);
        if (invalidIds.Count > 0)
            Plugin.Logger.LogInfo($"EWC removed {invalidIds.Count} non-national or invalid entries before qualification: {tournament.Name}.");
    }

    private static NationalClubEligibility Eligibility(DataTeam team)
    {
        try
        {
            if (team.IsDisbanded) return NationalClubEligibility.MissingFiveStarters;
            var organization = team.IsAcademy && !string.IsNullOrWhiteSpace(team.OriginTeamId)
                ? DataTeams.Get(team.OriginTeamId) : team;
            if (team.MainSquad is not { Count: 5 } squad) return NationalClubEligibility.MissingFiveStarters;
            var ids = squad.ToArray();
            var starters = ids.Select(id => new NationalClubPlayer(id ?? "", DataPlayers.Get(id)?.Country)).ToArray();
            var roster = new NationalClubRoster(organization?.Country, starters);
            var known = KnownCountries();
            return NationalClubRosterPolicy.Evaluate(roster, known, CountrySpellings.Canonical);
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"EWC national roster check failed for {team.Id}: {error.Message}");
            return NationalClubEligibility.UnknownCountry;
        }
    }

    private static HashSet<string> KnownCountries()
    {
        if (_knownCountries is { Count: > 0 } cached) return cached;
        lock (CountryCacheLock)
        {
            if (_knownCountries is { Count: > 0 } initialized) return initialized;
            var countries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = CountriesDatabase.Instance?.Countries;
            if (list == null) return countries;
            foreach (var country in list)
            {
                var canonical = CountrySpellings.Canonical(country?.Name ?? "")?.Trim();
                if (!string.IsNullOrEmpty(canonical)) countries.Add(canonical);
            }
            if (countries.Count > 0) _knownCountries = countries;
            return countries;
        }
    }

    private static bool HasConflictingActiveTournament(DataTournament tournament, DataTeam team) =>
        DataTournaments.TryGetTeamActiveTournament(team.Id, out var active) && active != null && active.Id != tournament.Id;
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament))]
internal static class NationalWorldCupParticipationPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(DataTournament tournament, DataTeam team, ref bool __result)
    {
        if (NationalWorldCupPolicy.NativeParticipation(tournament, team, false) is not { } eligible) return true;
        __result = eligible;
        return false;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible))]
internal static class NationalWorldCupInvitationPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(DataTournament tournament, DataTeam team, ref bool __result)
    {
        if (NationalWorldCupPolicy.NativeParticipation(tournament, team, true) is not { } eligible) return true;
        __result = eligible;
        return false;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.InitializeQualification))]
internal static class NationalWorldCupQualificationClosePatch
{
    private static void Prefix(DataTournament tournament) => NationalWorldCupPolicy.RevalidateAtRegistrationClose(tournament);
}
