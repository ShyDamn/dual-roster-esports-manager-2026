using System.Text.Json;

namespace DualRoster.MapRotation;

internal sealed record MapRotationState(string ClubId, RotationPlan? Rotation, DateTime? AppliedOn, MapCamp[] Camps)
{
    internal bool IsValid => MapRotationBook.IsKey(ClubId, 256) && Camps is { Length: <= 2 } &&
        Camps.All(ValidCamp) && Camps.Select(camp => camp.TeamId).Distinct(StringComparer.Ordinal).Count() == Camps.Length &&
        (Rotation == null ? Camps.Length == 0 : ValidRotation(Rotation) &&
            Camps.All(camp => camp.Map == Rotation.Incoming && camp.BookedOn >= Rotation.Announced && Rotation.BookingOpen(camp.BookedOn))) &&
        (AppliedOn == null || Rotation != null && AppliedOn.Value >= Rotation.Effective);

    private static bool ValidRotation(RotationPlan plan) => plan.Before is { Length: 7 } &&
        RotationPlan.TryCreate(plan.Announced, plan.Before, MapRotationService.EnumMaps, plan.Outgoing, plan.Incoming) != null;

    private static bool ValidCamp(MapCamp? camp) => camp != null && Guid.TryParseExact(camp.Id, "N", out _) &&
        MapRotationBook.IsKey(camp.TeamId, 256) && MapRotationService.EnumMaps.Contains(camp.Map) &&
        camp.BookedOn.Year is >= 2000 and < 9998 && camp.BookedOn == camp.BookedOn.Date && camp.Cost is > 0 and <= 7_000 &&
        camp.Sessions is { Length: <= MapCamp.Duration } &&
        camp.Sessions.All(session => session != null && camp.Covers(session.Date) && session.Date == session.Date.Date &&
            float.IsFinite(session.MasteryAfter) && session.MasteryAfter is >= 0 and <= 100) &&
        camp.Sessions.Select(session => session.Date).Distinct().Count() == camp.Sessions.Length;
}

internal static class MapRotationBook
{
    private const int MaximumBytes = 16 * 1024;
    private static readonly object CacheLock = new();
    private static (string Path, DateTime WrittenAt, long Length, MapRotationState Data)? _cached;
    internal static MapRotationState? Read(string clubId)
    {
        var path = PathForCareer();
        if (path == null || !IsKey(clubId, 256)) return null;
        var initial = new MapRotationState(clubId, null, null, Array.Empty<MapCamp>());
        if (!File.Exists(path)) return initial;
        try
        {
            var info = new FileInfo(path);
            if (info.Length > MaximumBytes) throw new InvalidDataException("Map plans are too large.");
            lock (CacheLock)
            {
                if (_cached is not { } cache || cache.Path != path || cache.WrittenAt != info.LastWriteTimeUtc || cache.Length != info.Length)
                {
                    using var stream = info.OpenRead();
                    var state = JsonSerializer.Deserialize<MapRotationState>(stream);
                    if (state?.IsValid != true) throw new InvalidDataException("Map plans are invalid.");
                    cache = (path, info.LastWriteTimeUtc, info.Length, state);
                    _cached = cache;
                }
                return cache.Data.ClubId == clubId ? cache.Data : initial;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Logger.LogWarning($"Map rotation data could not be read: {error.Message}");
            return null;
        }
    }

    internal static bool Write(MapRotationState state)
    {
        var path = PathForCareer();
        if (path == null || !state.IsValid) return false;
        var pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(pending, JsonSerializer.SerializeToUtf8Bytes(state));
            lock (CacheLock)
            {
                File.Move(pending, path, true);
                _cached = null;
            }
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"Map rotation data could not be written: {error.Message}");
            return false;
        }
        finally
        {
            try { File.Delete(pending); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    internal static bool IsKey(string value, int maximum) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximum && !value.Any(char.IsControl);

    private static string? PathForCareer()
    {
        var slot = SlotController.CurrentSlot;
        return IsKey(slot, 64) && slot.All(character => char.IsLetterOrDigit(character) || character is '-' or '_')
            ? Path.Combine(MessagePackStorage.PATH, "DualRoster", "map-rotation-" + slot + ".json") : null;
    }
}
