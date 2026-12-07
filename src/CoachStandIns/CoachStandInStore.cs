using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DualRoster.CoachStandIns;

internal sealed record CoachStandInIdentity(string Id, string StaffId, string Nick, string Name, string Surname,
    string Country, string Photo, long BirthTicks, bool IsMale, bool CustomPhoto, string? FormerPlayerId)
{
    internal static CoachStandInIdentity Capture(DataStaff coach)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(coach.Id));
        var id = $"dr-coach-{Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant()}";
        return new(id, coach.Id, coach.Nick, coach.Name, coach.Surname, coach.Country, coach.PhotoKey,
            coach.BirthDate.Ticks, coach.IsMale, coach.IsCustomPhoto, RetirementRoll.TryGetFormerPlayerId(coach.Id));
    }
}

internal sealed record CoachStandInEntry(string TournamentId, string TeamId, CoachStandInIdentity Identity, string[] Core,
    string? InjuredId = null, string? FirstMatchId = null, bool Returned = false);

internal sealed class CoachStandInStore
{
    private readonly string _path;
    private readonly List<CoachStandInEntry> _entries;

    private CoachStandInStore(string path, List<CoachStandInEntry> entries)
    {
        _path = path;
        _entries = entries;
    }

    internal static CoachStandInStore? Open()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Any(ch => ch is < '0' or > '9')) return null;
        var path = Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"coach-stand-ins-{GlobalValues.WorldSeed}.json");
        try
        {
            var entries = File.Exists(path) ? JsonSerializer.Deserialize<List<CoachStandInEntry>>(File.ReadAllText(path)) : new();
            return entries == null ? null : new(path, entries);
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"Coach stand-in state could not be read: {error.Message}");
            return null;
        }
    }

    internal CoachStandInEntry? Find(string tournament, string team) =>
        _entries.FirstOrDefault(item => item.TournamentId == tournament && item.TeamId == team);

    internal CoachStandInIdentity? Identity(string id) =>
        _entries.FirstOrDefault(item => item.Identity.Id == id)?.Identity;

    internal CoachStandInEntry[] AppearancesAt(string tournamentId) => _entries.Where(item =>
        item.TournamentId == tournamentId && item.FirstMatchId != null).ToArray();

    internal CoachStandInEntry[] ActiveFor(string injuredId) => _entries.Where(item =>
        item.InjuredId == injuredId && !item.Returned).ToArray();

    internal bool HasOtherActiveCoach(string staffId, string tournamentId, string teamId) => _entries.Any(item =>
        item.Identity.StaffId == staffId && !item.Returned && item.InjuredId != null &&
        (item.TournamentId != tournamentId || item.TeamId != teamId) &&
        DataTournaments.Get(item.TournamentId) is { State: not TournamentState.Finished });

    internal bool Put(CoachStandInEntry entry)
    {
        var updated = _entries.Where(item => item.TournamentId != entry.TournamentId || item.TeamId != entry.TeamId).ToList();
        updated.Add(entry);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(updated));
            File.Move(_path + ".tmp", _path, overwrite: true);
            _entries.Clear();
            _entries.AddRange(updated);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"Coach stand-in state could not be recorded: {error.Message}");
            return false;
        }
    }
}
