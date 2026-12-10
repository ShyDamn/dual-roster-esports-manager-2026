using System.Security.Cryptography;
using System.Text;
using DualRoster.RosterRules;
using DualRoster.Shared;
using NativeTeamDictionary = Il2CppSystem.Collections.Generic.Dictionary<string, DataTeam>;
using NativeTeams = Il2CppSystem.Collections.Generic.List<DataTeam>;
using NativeIds = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.NationalWorldCup;

internal static class NationalTeamsRuntime
{
    private static (string Slot, int Seed, IntPtr Database)? _restored;
    private static NationalDuty[] _duties = Array.Empty<NationalDuty>();

    internal static void ResetAppearances()
    {
        _restored = null;
        _duties = Array.Empty<NationalDuty>();
    }

    internal static void OnDay()
    {
        try
        {
            RestoreAppearances();
            var now = GlobalValues.CurrentDate;
            foreach (var tournament in DataTournaments.GetByDateRange(now, now.AddDays(35), null))
            {
                if (!NationalWorldCupPolicy.IsNewFormatEvent(tournament) ||
                    tournament.State is not (TournamentState.Upcoming or TournamentState.Registration) ||
                    tournament.DateQualification.Ticks <= now.Ticks || tournament.DateQualification.Ticks > now.AddDays(14).Ticks)
                    continue;
                NationalCallUpMail.Offer(tournament);
            }
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"ENC call-ups could not be updated: {error.Message}"); }
    }

    internal static void RestoreAppearances()
    {
        try
        {
            var slot = SlotController.CurrentSlot;
            if (string.IsNullOrEmpty(slot) || Teams() is not { } teams)
            {
                ResetAppearances();
                return;
            }
            var key = (slot, GlobalValues.WorldSeed, teams.Pointer);
            if (_restored == key) return;
            ResetAppearances();
            if (NationalCupStore.Open() is not { } store) return;
            var duties = new List<NationalDuty>();
            foreach (var edition in store.Editions)
            {
                if (DataTournaments.Get(edition.TournamentId) is not { } tournament ||
                    !NationalWorldCupPolicy.IsNewFormatEvent(tournament) || tournament.Participants == null) continue;
                var registered = edition.Rosters.Where(roster => tournament.Participants.ContainsKey(roster.TeamId)).ToArray();
                foreach (var entry in registered)
                    ObtainTeam(teams, edition.TournamentId, entry);
                if (tournament.State != TournamentState.Finished && registered.Length > 0)
                    duties.Add(new(tournament, registered));
            }
            _duties = duties.ToArray();
            _restored = key;
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"ENC archive could not be restored: {error.Message}"); }
    }

    internal static bool CloseRegistration(DataTournament tournament)
    {
        if (tournament.State != TournamentState.Qualification || tournament.MatchIdList is { Count: > 0 }) return true;
        try
        {
            if (tournament.Participants == null || NationalCupStore.Open() is not { } store || Teams() is not { } teams)
                throw new InvalidOperationException("National tournament storage is unavailable.");
            var edition = store.Get(tournament.Id) ?? new(tournament.Id, Array.Empty<string>(), null, Array.Empty<NationalCupRoster>());
            if (tournament.ParticipantCountTarget != NationalTeamSelection.MainStagePlaces)
                throw new InvalidOperationException($"Unsupported ENC main-stage size: {tournament.ParticipantCountTarget}.");
            var count = NationalTeamSelection.Finalists;
            var rosters = edition.Rosters;
            if (rosters.Length != count || rosters.Any(roster => !tournament.Participants.ContainsKey(roster.TeamId)))
            {
                var releases = edition.Released == true ? edition.Nominees.ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
                rosters = Select(tournament, false, releases).Select(team => new NationalCupRoster(
                    TeamId(tournament.Id, team.Country), team.Country, team.PlayerIds.ToArray())).ToArray();
                if (rosters.Length != count) throw new InvalidOperationException($"Only {rosters.Length} of {count} nations can field five eligible players.");
                store.Write(edition with { Rosters = rosters });
            }
            RegisterNationalField(tournament, teams, rosters);
            RunNationalPlayIn(tournament, teams, rosters);
            ResetAppearances();
            RestoreAppearances();
            return true;
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"ENC qualification stopped before seeding {tournament.Name}: {error.Message}");
            return false;
        }
    }

    internal static DataTournament? ConflictingDuty(DataTournament? candidate, DataTeam? club)
    {
        if (candidate == null || club == null || !Rules.IsPlayerTeam(club) || Rules.Registered(candidate, club)) return null;
        RestoreAppearances();
        return _duties.FirstOrDefault(duty => duty.Tournament.Id != candidate.Id &&
            duty.Tournament.State != TournamentState.Finished &&
            candidate.DateStart.Ticks <= duty.Tournament.DateEnd.Ticks && candidate.DateEnd.Ticks >= duty.Tournament.DateStart.Ticks &&
            duty.Rosters.Any(roster => duty.Tournament.Participants.TryGetValue(roster.TeamId, out var participant) &&
                participant.IsActive && roster.Players.Any(id => DataPlayers.Get(id)?.TeamId == club.Id)))?.Tournament;
    }

    internal static IReadOnlyList<NationalTeamSelection> Select(DataTournament tournament, bool offerPending, IReadOnlySet<string>? releases = null)
    {
        var ranked = DataTeams.ERSTable().ToArray().Where(team => !NationalWorldCupPolicy.IsNation(team.Id))
            .Select(team => team.Id).ToHashSet(StringComparer.Ordinal);
        var countries = CanonicalCountries();
        var booked = BookedClubs(tournament);
        var candidates = new List<NationalCandidate>();
        var players = DataPlayers.List;
        if (players == null) return Array.Empty<NationalTeamSelection>();
        var playerCount = players.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        for (var index = 0; index < playerCount; index++)
        {
            var player = players[index];
            if (player == null || player.Retired || player.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active ||
                string.IsNullOrWhiteSpace(player.Country) || !countries.TryGetValue(CountrySpellings.Canonical(player.Country), out var country)) continue;
            var team = string.IsNullOrEmpty(player.TeamId) ? null : DataTeams.Get(player.TeamId);
            if (team != null && booked.Contains(team.Id)) continue;
            var club = team is { IsAcademy: true } ? team.OriginTeamId : team?.Id;
            var clubIsUser = Rules.IsPlayerTeam(team);
            var released = !clubIsUser || offerPending || releases?.Contains(player.Id) == true;
            var strength = (int)((player.Attributes?.GetValue(AttributeType.Skill) ?? 0) * 100);
            candidates.Add(new(player.Id, country, club != null && ranked.Contains(club) ? club : null, strength, released));
        }
        return NationalTeamSelection.Build(candidates, NationalTeamSelection.Finalists);
    }

    private static Dictionary<string, string> CanonicalCountries()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (CountriesDatabase.Instance?.Countries is not { } countries) return result;
        foreach (var country in countries)
        {
            if (country?.Name is not { Length: > 0 } name) continue;
            result.TryAdd(CountrySpellings.Canonical(name), name);
        }
        return result;
    }

    private static HashSet<string> BookedClubs(DataTournament tournament)
    {
        var booked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var other in DataTournaments.GetByDateRange(tournament.DateStart.AddDays(-35), tournament.DateEnd.AddDays(35), null))
        {
            if (other.Id == tournament.Id || other.State == TournamentState.Finished || other.Participants == null ||
                other.DateStart.Ticks > tournament.DateEnd.Ticks || other.DateEnd.Ticks < tournament.DateStart.Ticks) continue;
            foreach (var participant in other.Participants) booked.Add(participant.Key);
        }
        return booked;
    }

    private static NativeTeamDictionary? Teams() => DataTeams.Dict?.TryCast<NativeTeamDictionary>();

    private static string TeamId(string tournamentId, string country)
    {
        var material = JsonKey(tournamentId) + JsonKey(CountrySpellings.Canonical(country).ToUpperInvariant());
        return "dr-enc-nation-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)).AsSpan(0, 16)).ToLowerInvariant();
    }

    private static string JsonKey(string value) => $"{value.Length}:{value}";

    private static DataTeam ObtainTeam(NativeTeamDictionary teams, string edition, NationalCupRoster roster)
    {
        if (roster.TeamId != TeamId(edition, roster.Country) || roster.Players.Length != 5 ||
            roster.Players.Distinct(StringComparer.Ordinal).Count() != 5)
            throw new InvalidDataException("Invalid national roster identity or lineup.");
        if (teams.TryGetValue(roster.TeamId, out var current))
        {
            if (current.Country != roster.Country || current.MainSquad == null ||
                !current.MainSquad.ToArray().SequenceEqual(roster.Players))
                throw new InvalidDataException("A national roster already has a different identity or lineup.");
            return current;
        }
        var team = new DataTeam
        {
            Id = roster.TeamId, Name = roster.Country, Country = roster.Country,
            Description = UiText.T("Сборная Esports Nations Cup", "Esports Nations Cup national team"),
            FullSquad = NativeLineup(roster.Players)
        };
        NativeMainSquad.SetWithoutNotification(team, NativeLineup(roster.Players));
        teams.Add(roster.TeamId, team);
        return team;
    }

    private static NativeIds NativeLineup(IEnumerable<string> players)
    {
        var lineup = new NativeIds();
        foreach (var player in players) lineup.Add(player);
        return lineup;
    }

    private static void RegisterNationalField(DataTournament tournament, NativeTeamDictionary teams, NationalCupRoster[] rosters)
    {
        var existing = new Dictionary<string, TeamTournamentState>(StringComparer.Ordinal);
        foreach (var entry in tournament.Participants) existing.Add(entry.Key, entry.Value);
        var inserted = new List<string>();
        try
        {
            foreach (var roster in rosters)
            {
                var known = teams.ContainsKey(roster.TeamId);
                ObtainTeam(teams, tournament.Id, roster);
                if (!known) inserted.Add(roster.TeamId);
            }
            var intended = rosters.Select(roster => roster.TeamId).ToHashSet(StringComparer.Ordinal);
            foreach (var remaining in existing.Keys.Where(id => !intended.Contains(id))) tournament.RemoveParticipant(remaining);
            for (var index = 0; index < rosters.Length; index++)
            {
                var roster = rosters[index];
                if (!tournament.Participants.ContainsKey(roster.TeamId)) tournament.AddParticipant(roster.TeamId);
                var participant = tournament.Participants[roster.TeamId];
                participant.EntryState = index < NationalTeamSelection.DirectPlaces
                    ? TournamentEntryState.AutoQualified : TournamentEntryState.InQualifier;
                participant.IsActive = true;
            }
        }
        catch
        {
            tournament.Participants.Clear();
            foreach (var (id, state) in existing) tournament.Participants.Add(id, state);
            foreach (var id in inserted) teams.Remove(id);
            throw;
        }
    }

    private static void RunNationalPlayIn(DataTournament tournament, NativeTeamDictionary teams, NationalCupRoster[] rosters)
    {
        var entrants = rosters.Skip(NationalTeamSelection.DirectPlaces).ToArray();
        var pool = new NativeTeams();
        foreach (var roster in entrants) pool.Add(teams[roster.TeamId]);
        var target = NationalTeamSelection.MainStagePlaces - NationalTeamSelection.DirectPlaces;
        var winners = TournamentEngine.Instance.RunQualification(tournament, pool, target).ToArray()
            .Select(team => team.Id).ToHashSet(StringComparer.Ordinal);
        if (winners.Count != target || winners.Any(id => !entrants.Any(roster => roster.TeamId == id)))
            throw new InvalidOperationException("The native ENC play-in did not qualify eight of its sixteen entrants.");
        foreach (var entrant in entrants)
        {
            var entry = tournament.Participants[entrant.TeamId];
            var qualified = winners.Contains(entrant.TeamId);
            entry.IsActive = qualified;
            entry.EntryState = qualified ? TournamentEntryState.Qualified : TournamentEntryState.InQualifier;
        }
    }

    private sealed record NationalDuty(DataTournament Tournament, NationalCupRoster[] Rosters);
}
