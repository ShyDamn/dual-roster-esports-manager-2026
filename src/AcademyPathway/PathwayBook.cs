using System.Text.Json;
using DualRoster.ClubManagement;

namespace DualRoster.AcademyPathway;

internal sealed record PathwayState(string AcademyId, DateTime? RecruitmentOpenedOn, AcademyTrial[] Trials, AcademyListing? Listing)
{
    internal static PathwayState Empty(string academyId) => new(academyId, null, Array.Empty<AcademyTrial>(), null);

    internal bool IsValid => !string.IsNullOrWhiteSpace(AcademyId) && Trials is { Length: <= 5 } &&
        Trials.All(ValidTrial) && Trials.Select(x => x.PlayerId).Distinct(StringComparer.Ordinal).Count() == Trials.Length &&
        (RecruitmentOpenedOn == null || RecruitmentOpenedOn.Value.Year is >= 2000 and < 9999) &&
        (Listing == null || (Listing.IsValid && Listing.TeamId == AcademyId));

    private static bool ValidTrial(AcademyTrial? trial) => trial != null && !string.IsNullOrWhiteSpace(trial.PlayerId)
        && trial.Starts.Year is >= 2000 and < 9999 && float.IsFinite(trial.InitialRating);
}

internal static class PathwayBook
{
    private const int MaxBytes = 128 * 1024;

    internal static PathwayState? Read(DataTeam academy)
    {
        var path = PathForCareer();
        if (path == null) return null;
        if (!File.Exists(path)) return PathwayState.Empty(academy.Id);
        try
        {
            if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("Academy pathway data is too large.");
            var state = JsonSerializer.Deserialize<PathwayState>(File.ReadAllBytes(path));
            if (state?.IsValid != true) throw new InvalidDataException("Academy pathway data is invalid.");
            if (state.AcademyId != academy.Id) return PathwayState.Empty(academy.Id);
            var today = AcademyOperations.Today;
            return state with
            {
                RecruitmentOpenedOn = state.RecruitmentOpenedOn <= today ? state.RecruitmentOpenedOn : null,
                Trials = state.Trials.Where(x => x.Starts <= today).ToArray(),
                Listing = state.Listing?.ListedOn <= today ? state.Listing : null
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Logger.LogWarning($"Academy pathway could not be read: {e.Message}");
            return null;
        }
    }

    internal static bool Write(PathwayState state)
    {
        var path = PathForCareer();
        if (path == null || !state.IsValid) return false;
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(state));
            File.Move(temporary, path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Plugin.Logger.LogWarning($"Academy pathway could not be saved: {e.Message}");
            return false;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string? PathForCareer()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Length > 64 || slot.Any(c => !char.IsLetterOrDigit(c) && c != '-' && c != '_')) return null;
        return Path.Combine(MessagePackStorage.PATH, "DualRoster", "academy-pathway-" + slot + ".json");
    }
}
