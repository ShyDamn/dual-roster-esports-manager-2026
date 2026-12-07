using System.Text.Json;

namespace DualRoster.ClubBranding;

internal sealed record ClubNameIdentity(string FullName, string ShortName, string[] PreviousFullNames);

internal static class ClubNameStore
{
    private static readonly object Gate = new();
    private static string? _loadedPath;
    private static Dictionary<string, ClubNameIdentity>? _loadedNames;

    internal static string? CareerPath(string? slot, int worldSeed) =>
        string.IsNullOrEmpty(slot) || slot.Any(character => character is < '0' or > '9') ? null :
            Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"club-names-{worldSeed}.json");

    internal static ClubNameIdentity? Read(string? path, string id)
    {
        if (path == null) return null;
        lock (Gate) return Load(path)?.GetValueOrDefault(id);
    }

    internal static bool Write(string path, string id, ClubNameIdentity identity)
    {
        lock (Gate)
        {
            if (Load(path) is not { } current) return false;
            var names = new Dictionary<string, ClubNameIdentity>(current, StringComparer.Ordinal) { [id] = identity };
            var temporary = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(temporary, JsonSerializer.Serialize(names));
                File.Move(temporary, path, overwrite: true);
                _loadedPath = path;
                _loadedNames = names;
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Plugin.Logger.LogWarning($"The club name could not be saved: {error.Message}");
                return false;
            }
        }
    }

    internal static void Invalidate()
    {
        lock (Gate)
        {
            _loadedPath = null;
            _loadedNames = null;
        }
    }

    private static Dictionary<string, ClubNameIdentity>? Load(string path)
    {
        if (path == _loadedPath) return _loadedNames;
        try
        {
            var names = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, ClubNameIdentity>>(File.ReadAllText(path))
                : new Dictionary<string, ClubNameIdentity>(StringComparer.Ordinal);
            if (names == null || names.Values.Any(identity => identity == null || identity.PreviousFullNames == null ||
                ClubNamePolicy.Normalize(identity.FullName, identity.ShortName).Problem != ClubNameProblem.None))
                return null;
            _loadedPath = path;
            return _loadedNames = names;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"The saved club name could not be read: {error.Message}");
            return null;
        }
    }
}
