using System.Text.Json;

namespace DualRoster.Bounty;

internal static class BountyCupStore
{
    private const int CurrentVersion = 1;
    private const int MaxFileBytes = 1024 * 1024;
    private static readonly object Gate = new();
    private static string? _path;
    private static Dictionary<int, BountyCupState> _seasons = new();

    private sealed record CupDocument(int Version, Dictionary<int, BountyCupState> Seasons);

    internal static bool IsAvailable()
    {
        lock (Gate) return Load();
    }

    internal static bool TryGet(int seasonYear, out BountyCupState? state)
    {
        lock (Gate)
        {
            state = null;
            return Load() && _seasons.TryGetValue(seasonYear, out state);
        }
    }

    internal static bool TryGetForMatch(string matchId, out BountyCupState? state)
    {
        lock (Gate)
        {
            state = null;
            if (!Load()) return false;
            state = _seasons.Values.FirstOrDefault(cup => cup.Matches.Any(match => match.MatchId == matchId));
            return state != null;
        }
    }

    internal static bool TryGetUnfinished(out BountyCupState? state)
    {
        lock (Gate)
        {
            state = null;
            if (!Load()) return false;
            state = _seasons.Values.Where(cup => cup.Phase != BountyCupPhase.Completed)
                .OrderByDescending(cup => cup.SeasonYear).FirstOrDefault();
            return state != null;
        }
    }

    internal static IReadOnlyList<BountyCupState> All()
    {
        lock (Gate) return Load() ? _seasons.Values.OrderBy(cup => cup.SeasonYear).ToArray() : Array.Empty<BountyCupState>();
    }

    internal static bool TrySave(BountyCupState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        lock (Gate)
        {
            if (!Load()) return false;
            if (_seasons.TryGetValue(state.SeasonYear, out var existing) && existing.CupId != state.CupId) return false;
            var next = new Dictionary<int, BountyCupState>(_seasons) { [state.SeasonYear] = state };
            return Save(next);
        }
    }

    private static bool Load()
    {
        if (!TryResolvePath(out var path)) return false;
        if (path == _path) return true;

        try
        {
            Dictionary<int, BountyCupState> seasons;
            if (File.Exists(path))
            {
                var info = new FileInfo(path);
                if (info.Length > MaxFileBytes) return false;
                var document = JsonSerializer.Deserialize<CupDocument>(File.ReadAllBytes(path));
                if (document == null || document.Version != CurrentVersion || document.Seasons == null ||
                    document.Seasons.Any(pair => pair.Key != pair.Value.SeasonYear || !IsValid(pair.Value))) return false;
                seasons = document.Seasons;
            }
            else seasons = new Dictionary<int, BountyCupState>();

            _path = path;
            _seasons = seasons;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Plugin.Logger.LogWarning($"BLAST Bounty save unavailable: {exception.Message}");
            return false;
        }
    }

    private static bool Save(Dictionary<int, BountyCupState> next)
    {
        if (_path == null || next.Values.Any(state => !IsValid(state))) return false;
        var temporaryPath = _path + "." + Guid.NewGuid().ToString("N") + ".pending";
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new CupDocument(CurrentVersion, next));
            if (bytes.Length > MaxFileBytes) return false;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(temporaryPath, bytes);
            File.Move(temporaryPath, _path, true);
            _seasons = next;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Plugin.Logger.LogWarning($"BLAST Bounty save failed: {exception.Message}");
            return false;
        }
        finally
        {
            try { File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static bool TryResolvePath(out string path)
    {
        path = "";
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Length > 64 ||
            slot.Any(character => !char.IsLetterOrDigit(character) && character is not '-' and not '_')) return false;
        path = Path.Combine(MessagePackStorage.PATH, "DualRoster", $"bounty-cups-{slot}.json");
        return true;
    }

    private static bool IsValid(BountyCupState state)
    {
        return !string.IsNullOrWhiteSpace(state.CupId) && state.CupId.Length <= 128 &&
            !string.IsNullOrWhiteSpace(state.UserTeamId) && state.UserTeamId.Length <= 128 &&
            state.SeasonYear is >= 1900 and <= 9998 && state.EntrantCount is >= 8 and <= 32 &&
            (state.EntrantCount & (state.EntrantCount - 1)) == 0 &&
            state.Teams is { Length: >= 8 and <= 32 } && state.Teams.Length == state.EntrantCount &&
            state.Teams.All(team => team != null && team.TeamId is { Length: > 0 and <= 128 } && team.Name is { Length: <= 128 } &&
                team.InitialBounty >= 0 && team.EarnedBounty >= 0 && team.BankedAmount >= 0 &&
                team.BankedInitial >= 0 && team.BankedEarned >= 0 && team.DeferredEarned >= 0) &&
            state.Teams.Select(team => team.TeamId).Distinct(StringComparer.Ordinal).Count() == state.Teams.Length &&
            state.Matches is { Length: <= 31 } && state.Matches.All(match => match != null && match.MatchId is { Length: > 0 and <= 192 } &&
                match.Team1Id != match.Team2Id && state.Teams.Any(team => team.TeamId == match.Team1Id) &&
                state.Teams.Any(team => team.TeamId == match.Team2Id)) &&
            state.Payouts is { Length: <= 31 } && state.Payouts.All(payout => payout != null && payout.Amount > 0 && payout.Amount <= int.MaxValue &&
                state.Teams.Any(team => team.TeamId == payout.TeamId));
    }
}
