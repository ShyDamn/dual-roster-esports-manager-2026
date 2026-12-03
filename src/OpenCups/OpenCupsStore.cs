using System.Text.Json;

namespace DualRoster.OpenCups;

internal sealed class OpenCupsBook
{
    public int SchemaVersion { get; set; } = 1;
    public List<OpenCupsPath> Paths { get; set; } = new();
}

internal static class OpenCupsStore
{
    private const int MaxFileBytes = 64 * 1024;
    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static string _path = "";
    private static OpenCupsBook _book = new();
    private static bool _readable;
    private static bool _writable;

    internal static bool TryRead(out OpenCupsPath[] paths)
    {
        lock (Sync)
        {
            if (!Load()) { paths = Array.Empty<OpenCupsPath>(); return false; }
            paths = _book.Paths.ToArray();
            return true;
        }
    }

    internal static bool TryGet(string teamId, out OpenCupsPath? path)
    {
        lock (Sync)
        {
            path = null;
            if (!Load()) return false;
            path = _book.Paths.FirstOrDefault(x => string.Equals(x.TeamId, teamId, StringComparison.Ordinal));
            return true;
        }
    }

    internal static bool TryUpsert(OpenCupsPath path)
    {
        if (!ValidPath(path)) return false;
        lock (Sync)
        {
            if (!Load() || !_writable) return false;
            var next = new OpenCupsBook { SchemaVersion = 1, Paths = new List<OpenCupsPath>(_book.Paths) };
            var index = next.Paths.FindIndex(x => string.Equals(x.TeamId, path.TeamId, StringComparison.Ordinal));
            if (index >= 0) next.Paths[index] = path;
            else
            {
                if (next.Paths.Count >= 2) return false;
                next.Paths.Add(path);
            }
            return Save(next);
        }
    }

    internal static bool TryRemove(string teamId)
    {
        lock (Sync)
        {
            if (!Load() || !_writable) return false;
            var next = new OpenCupsBook { SchemaVersion = 1, Paths = _book.Paths.Where(x => x.TeamId != teamId).ToList() };
            return Save(next);
        }
    }

    private static bool Load()
    {
        var path = PathForCareer();
        if (path == null)
        {
            _path = "";
            _book = new();
            _readable = _writable = false;
            return false;
        }
        if (path == _path) return _readable;

        _path = path;
        _book = new();
        _readable = _writable = true;
        try
        {
            if (!File.Exists(path)) return true;
            if (new FileInfo(path).Length > MaxFileBytes) throw new InvalidDataException("Open Cups career data exceeds 64 KiB.");
            var saved = JsonSerializer.Deserialize<OpenCupsBook>(File.ReadAllBytes(path), JsonOptions)
                ?? throw new InvalidDataException("Open Cups career data is empty.");
            Validate(saved);
            _book = saved;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            _readable = _writable = false;
            Plugin.Logger.LogWarning($"Open Cups progression is unavailable; existing data was left unchanged: {e.Message}");
            return false;
        }
    }

    private static void Validate(OpenCupsBook book)
    {
        if (book.SchemaVersion != 1 || book.Paths == null || book.Paths.Count > 2 || book.Paths.Any(x => !ValidPath(x)) ||
            book.Paths.Select(x => x.TeamId).Distinct(StringComparer.Ordinal).Count() != book.Paths.Count)
            throw new InvalidDataException("Open Cups career data is invalid.");
    }

    private static bool ValidPath(OpenCupsPath? path) => path != null &&
        !string.IsNullOrWhiteSpace(path.TeamId) && path.TeamId.Length <= 256 &&
        !string.IsNullOrWhiteSpace(path.OpenCupId) && path.OpenCupId.Length <= 256 &&
        !string.IsNullOrWhiteSpace(path.RegionalFinalId) && path.RegionalFinalId.Length <= 256 &&
        !string.IsNullOrWhiteSpace(path.ProLeagueId) && path.ProLeagueId.Length <= 256 &&
        path.OpenCupId != path.RegionalFinalId && path.OpenCupId != path.ProLeagueId && path.RegionalFinalId != path.ProLeagueId &&
        path.CorePlayerIds is { Length: OpenCupsPolicy.CoreSize } &&
        path.CorePlayerIds.All(x => !string.IsNullOrWhiteSpace(x) && x.Length <= 256) &&
        path.CorePlayerIds.Distinct(StringComparer.Ordinal).Count() == OpenCupsPolicy.CoreSize &&
        Enum.IsDefined(typeof(OpenCupsStage), path.Stage) &&
        Enum.IsDefined(typeof(OpenCupsStatus), path.Status) &&
        Enum.IsDefined(typeof(OpenCupsReason), path.Reason);

    private static string? PathForCareer()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrWhiteSpace(slot) || slot.Length > 64 ||
            slot.Any(c => !char.IsLetterOrDigit(c) && c is not '-' and not '_')) return null;
        return Path.Combine(MessagePackStorage.PATH, "DualRoster", "open-cups-" + slot + ".json");
    }

    private static bool Save(OpenCupsBook next)
    {
        var path = _path;
        if (!_writable || string.IsNullOrEmpty(path)) return false;
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(next, JsonOptions);
            if (bytes.Length > MaxFileBytes) return false;
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, true);
            _book = next;
            _readable = _writable = true;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"Open Cups progression could not be saved: {e.Message}");
            return false;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
