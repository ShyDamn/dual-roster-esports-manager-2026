using System.Text.Json;
using DualRoster.Shared;
using HarmonyLib;
using PlayerIds = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.ClubManagement;

internal static class AcademyEntries
{
    private sealed record Lineup(string TeamId, string[] PlayerIds);
    private const int MaxFileBytes = 1024 * 1024;
    private static string? _path;
    private static Dictionary<string, Lineup> _entries = new(StringComparer.Ordinal);

    internal static bool IsSupported(DataTournament tournament) =>
        !tournament.IsLan && tournament.Tier is TournamentType.T2 or TournamentType.T3;

    internal static IEnumerable<DataTournament> OpenEvents(DataTeam team)
    {
        foreach (var tournament in DataTournaments.GetByDateRange(GlobalValues.CurrentDate.AddDays(-30), GlobalValues.CurrentDate.AddDays(150), null))
            if (tournament.State == TournamentState.Registration && IsSupported(tournament) &&
                (Rules.Registered(tournament, team) || TournamentEngine.CanParticipateInTournament(tournament, team)))
                yield return tournament;
    }

    internal static string[]? Players(DataTournament tournament, DataTeam academy)
    {
        if (!Load()) return null;
        return _entries.TryGetValue(tournament.Id, out var entry) && entry.TeamId == academy.Id ? entry.PlayerIds : null;
    }

    internal static void Forget(DataTournament tournament, DataTeam academy)
    {
        if (Players(tournament, academy) == null) return;
        var next = new Dictionary<string, Lineup>(_entries, StringComparer.Ordinal);
        next.Remove(tournament.Id);
        Save(next);
    }

    internal static string? Register(DataTournament tournament, DataTeam academy, IReadOnlyCollection<string> players)
    {
        if (!Rules.IsPlayerTeam(academy) || !academy.IsAcademy || !IsSupported(tournament) ||
            tournament.State != TournamentState.Registration || !TournamentEngine.CanParticipateInTournament(tournament, academy))
            return UiText.T("Турнир недоступен для отдельной пятёрки.", "This event is unavailable for a separate lineup.");
        if (Rules.Registered(tournament, GlobalValues.DataTeam))
            return UiText.T("На этот турнир уже заявлена основа.", "The main roster is already registered for this event.");
        if (players.Count != 5 || players.Distinct(StringComparer.Ordinal).Count() != 5 ||
            players.Any(id => DataPlayers.Get(id)?.TeamId != academy.Id))
            return UiText.T("Выбери пять разных игроков академии.", "Select five distinct academy players.");
        if (!Load())
            return UiText.T("Не удалось открыть файл заявок этой карьеры.", "The lineup file for this career is unavailable.");
        var events = DataTournaments.GetByDateRange(GlobalValues.CurrentDate.AddDays(-60), tournament.DateEnd.AddDays(30), null);
        foreach (var other in events)
        {
            if (other.Id == tournament.Id || other.State == TournamentState.Finished || !Rules.Registered(other, academy)) continue;
            if (other.DateEnd.Ticks < FirstMatchDay(tournament) || FirstMatchDay(other) > tournament.DateEnd.Ticks) continue;
            var roster = Players(other, academy);
            if (roster == null || !IsSupported(other))
                return UiText.T($"Сначала сохрани отдельную пятёрку на «{other.Name}».", $"Save a separate lineup for {other.Name} first.");
            if (players.Intersect(roster, StringComparer.Ordinal).Any())
                return UiText.T($"Некоторые игроки уже заявлены на «{other.Name}».", $"Some selected players are already registered for {other.Name}.");
        }
        var next = new Dictionary<string, Lineup>(_entries, StringComparer.Ordinal)
        {
            [tournament.Id] = new(academy.Id, players.ToArray())
        };
        if (!Save(next)) return UiText.T("Не удалось сохранить турнирную пятёрку.", "The tournament lineup could not be saved.");
        if (!Rules.Registered(tournament, academy))
        {
            tournament.AddParticipant(academy.Id);
            DataEmails.DeactivateAllByAuthor(tournament.Id, EmailAuthorType.Tournament);
        }
        return null;
    }

    private static long FirstMatchDay(DataTournament tournament)
    {
        var qualification = tournament.DateQualification.Ticks;
        return qualification >= GlobalValues.CurrentDate.Date.Ticks && qualification < tournament.DateStart.Ticks
            ? qualification : tournament.DateStart.Ticks;
    }

    private static bool Load()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Length > 64 || slot.Any(c => !char.IsLetterOrDigit(c) && c != '-' && c != '_')) return false;
        var path = Path.Combine(MessagePackStorage.PATH, "DualRoster", $"academy-lineups-{slot}.json");
        if (_path == path) return true;
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length > MaxFileBytes) return false;
            var entries = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, Lineup>>(File.ReadAllText(path)) : new();
            if (entries == null || entries.Values.Any(x => x?.PlayerIds == null || x.PlayerIds.Length != 5 ||
                x.PlayerIds.Distinct(StringComparer.Ordinal).Count() != 5)) return false;
            _path = path;
            _entries = entries;
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Academy lineups unavailable: {e.Message}");
            return false;
        }
    }

    private static bool Save(Dictionary<string, Lineup> next)
    {
        if (_path == null) return false;
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".pending";
        try
        {
            var data = JsonSerializer.SerializeToUtf8Bytes(next);
            if (data.Length > MaxFileBytes) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(temp, data);
            File.Move(temp, _path, true);
            _entries = next;
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Academy lineup could not be saved: {e.Message}");
            return false;
        }
        finally
        {
            try { File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static (DataTeam Team, string[] Players)? ForMatch(DataMatch match)
    {
        var academy = GlobalValues.DataTeam?.GetAcademyTeam();
        if (academy == null || (match.Team1Id != academy.Id && match.Team2Id != academy.Id) ||
            string.IsNullOrEmpty(match.TournamentId) || MatchesEngine.IsOurMatch(match)) return null;
        var tournament = DataTournaments.Get(match.TournamentId);
        if (tournament == null || !IsSupported(tournament) || !Rules.Registered(tournament, academy)) return null;
        var players = Players(tournament, academy);
        return players == null ? null : (academy, players);
    }

    internal sealed class MatchLineup : IDisposable
    {
        private readonly DataTeam _team;
        private readonly PlayerIds _main, _full;

        internal MatchLineup(DataTeam team, string[] playerIds)
        {
            _team = team;
            _main = team.MainSquad;
            _full = team.FullSquad;
            var playing = new PlayerIds();
            foreach (var id in playerIds)
                if (DataPlayers.Get(id) is { } player && player.TeamId == team.Id &&
                    player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active) playing.Add(id);
            team.MainSquad = playing;
            team.FullSquad = playing;
        }

        public void Dispose()
        {
            _team.FullSquad = _full;
            _team.MainSquad = _main;
        }
    }
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ProcessAIMatches))]
internal static class AcademyBatchMatchPatch
{
    private static void Prefix(MatchesEngine __instance, Il2CppSystem.Collections.Generic.List<DataMatch> __0)
    {
        if (__0 == null) return;
        // The native batch inlines single-match simulation. Run custom Academy
        // matches through the native single-match path before that loop sees them.
        var count = __0.Count;
        for (var i = 0; i < count; i++)
        {
            var match = __0[i];
            if (match != null && !match.IsMatchOver && AcademyEntries.ForMatch(match) != null)
                __instance.ProccesAIMatch(match, true);
        }
    }
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ProccesAIMatch))]
internal static class AcademySingleMatchPatch
{
    private static void Prefix(DataMatch __0, out AcademyEntries.MatchLineup? __state)
    {
        __state = null;
        if (__0 != null && !__0.IsMatchOver && AcademyEntries.ForMatch(__0) is { } overrideLineup)
            __state = new AcademyEntries.MatchLineup(overrideLineup.Team, overrideLineup.Players);
    }

    private static void Finalizer(AcademyEntries.MatchLineup? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.UnregisterPlayer))]
internal static class AcademyLineupWithdrawalPatch
{
    private static void Postfix(DataTournament __0, DataTeam __1)
    {
        if (__0 != null && __1?.IsAcademy == true && Rules.IsPlayerTeam(__1) && !Rules.Registered(__0, __1))
            AcademyEntries.Forget(__0, __1);
    }
}
