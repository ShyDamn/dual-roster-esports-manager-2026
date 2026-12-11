using System.Runtime.CompilerServices;
using System.Text.Json;
using DualRoster.CareerInvitations;

namespace DualRoster.RegionalVrs;

internal sealed record MajorRegistration(long InviteDay, long Starts, RegionalRoster[] Candidates,
    VrsRegion[] StageTwoAdvancers, VrsRegion[] PlayoffTeams, RegionalMajorSeat[]? Field)
{
    private static readonly ConditionalWeakTable<MajorRegistration, CachedPlan> Plans = new();

    internal RegionalInvitePlan? Plan() => Plans.GetValue(this, static registration => new CachedPlan(
        RegionalInvitePlan.Create(registration.Candidates,
            MajorRegionalQuotas.FromPrevious(registration.StageTwoAdvancers, registration.PlayoffTeams) ??
            MajorRegionalQuotas.ForSeason(new DateTime(registration.Starts))))).Value;

    private sealed record CachedPlan(RegionalInvitePlan? Value);
}

internal sealed record MajorOutcome(long Finished, VrsRegion[] StageTwoAdvancers, VrsRegion[] PlayoffTeams);
internal sealed record RegionalRosterMonth(long Month, Dictionary<string, VrsRegion> Regions);

internal sealed class RegionalMajorStore
{
    private static string? _activeFile;
    private static RegionalMajorStore? _active;

    public int Schema { get; init; } = 1;
    public Dictionary<string, MajorRegistration> Registrations { get; init; } = new(StringComparer.Ordinal);
    public List<MajorOutcome> Outcomes { get; init; } = new();
    public List<RegionalRosterMonth> Months { get; init; } = new();
    public Dictionary<string, EarlyEventInvitation> EarlyInvitations { get; init; } = new(StringComparer.Ordinal);
    public RegionalRoster[]? Atlanta2026Order { get; set; }

    internal static RegionalMajorStore? Active()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrWhiteSpace(slot) || slot.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-' or '_')))
            return null;
        var file = Path.GetFullPath(Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"vrs-{GlobalValues.WorldSeed}.json"));
        if (string.Equals(_activeFile, file, StringComparison.Ordinal)) return _active;
        _activeFile = file;
        _active = null;
        if (!File.Exists(file)) return _active = new();
        try
        {
            if (new FileInfo(file).Length > 8 * 1024 * 1024) throw new InvalidDataException("Regional VRS state exceeds 8 MB.");
            using var stream = File.OpenRead(file);
            _active = JsonSerializer.Deserialize<RegionalMajorStore>(stream) is
                { Schema: 1, Registrations: not null, Outcomes: not null, Months: not null, EarlyInvitations: not null } state
                ? state : throw new InvalidDataException("Regional VRS state schema is unsupported.");
            return _active;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Plugin.Logger.LogWarning($"Regional VRS state for slot {slot} could not be loaded: {ex.Message}");
            return null;
        }
    }

#if DUALROSTER_TESTING
    internal static void ReloadForTest()
    {
        _active = null;
        _activeFile = null;
    }
#endif

    internal void Save()
    {
        if (_activeFile is not { } file) throw new InvalidOperationException("No active career for the regional Major plan.");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + ".tmp";
        try
        {
            using (var stream = File.Create(temp)) JsonSerializer.Serialize(stream, this);
            File.Move(temp, file, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    internal bool WasInAnotherRegion(RegionalRoster team, DateTime asOf)
    {
        var month = new DateTime(asOf.Year, asOf.Month, 1);
        return Months.Any(record => record.Month >= month.AddMonths(-3).Ticks && record.Month < month.Ticks &&
            record.Regions.TryGetValue(team.Id, out var previous) && previous != team.Region);
    }
}
