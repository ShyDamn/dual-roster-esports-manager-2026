using System.Text.Json;

namespace DualRoster.RosterRules;

internal sealed class RosterRuleRecord
{
    public RosterRuleRecord() { }
    public string TournamentId { get; set; } = "";
    public string TeamId { get; set; } = "";
    public TournamentRosterMode Mode { get; set; }
    public string[] InvitedCorePlayerIds { get; set; } = Array.Empty<string>();
    public string[] RegisteredCorePlayerIds { get; set; } = Array.Empty<string>();
    public string? EmergencySubstitutePlayerId { get; set; }
    public bool Locked { get; set; }
    public bool Automatic { get; set; }

    internal RosterRuleRecord Copy() => new()
    {
        TournamentId = TournamentId,
        TeamId = TeamId,
        Mode = Mode,
        InvitedCorePlayerIds = InvitedCorePlayerIds.ToArray(),
        RegisteredCorePlayerIds = RegisteredCorePlayerIds.ToArray(),
        EmergencySubstitutePlayerId = EmergencySubstitutePlayerId,
        Locked = Locked,
        Automatic = Automatic
    };
}

internal sealed class RosterRuleDocument
{
    public RosterRuleDocument() { }
    public int Schema { get; set; } = 1;
    public Dictionary<string, RosterRuleRecord> Entries { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class RosterRuleStore
{
    private const int MaxFileBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = false };
    private readonly string _path;

    private RosterRuleStore(string path) => _path = path;

    internal static RosterRuleStore? ForCurrentCareer()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Length > 64 ||
            slot.Any(c => !char.IsLetterOrDigit(c) && c is not ('-' or '_'))) return null;

        try
        {
            var root = Path.GetFullPath(MessagePackStorage.PATH);
            var directory = Path.GetFullPath(Path.Combine(root, "DualRoster"));
            var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!directory.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            var path = Path.GetFullPath(Path.Combine(directory, $"tournament-rosters-{slot}.json"));
            if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
            return new RosterRuleStore(path);
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    internal bool TryGet(string tournamentId, string teamId, out RosterRuleRecord? record, out string? error)
    {
        record = null;
        if (!TryLoad(out var document, out error)) return false;
        document.Entries.TryGetValue(Key(tournamentId, teamId), out record);
        record = record?.Copy();
        return true;
    }

    internal bool TryGetAll(out IReadOnlyList<RosterRuleRecord> records, out string? error)
    {
        records = Array.Empty<RosterRuleRecord>();
        if (!TryLoad(out var document, out error)) return false;
        records = document.Entries.Values.Select(value => value.Copy()).ToArray();
        return true;
    }

    internal bool TrySave(RosterRuleRecord record, out string? error)
    {
        if (!TryLoad(out var document, out error)) return false;
        if (document.Entries.Count >= 256)
        {
            foreach (var key in document.Entries.Where(pair => pair.Value.Automatic &&
                         DataTournaments.Get(pair.Value.TournamentId) is { State: TournamentState.Finished })
                     .Select(pair => pair.Key).ToArray())
                document.Entries.Remove(key);
        }
        document.Entries[Key(record.TournamentId, record.TeamId)] = record.Copy();
        return TryWrite(document, out error);
    }

    internal bool TryRemove(string tournamentId, string teamId, out string? error)
    {
        if (!TryLoad(out var document, out error)) return false;
        document.Entries.Remove(Key(tournamentId, teamId));
        return TryWrite(document, out error);
    }

    private bool TryLoad(out RosterRuleDocument document, out string? error)
    {
        document = new RosterRuleDocument();
        error = null;
        try
        {
            if (!File.Exists(_path)) return true;
            var info = new FileInfo(_path);
            if (info.Length > MaxFileBytes) { error = "Roster-rule file exceeds the size limit."; return false; }
            var bytes = File.ReadAllBytes(_path);
            var parsed = JsonSerializer.Deserialize<RosterRuleDocument>(bytes, JsonOptions);
            if (parsed == null || parsed.Schema != 1 || parsed.Entries == null ||
                parsed.Entries.Count > 512 || parsed.Entries.Any(pair => !ValidRecord(pair.Key, pair.Value)))
            { error = "Roster-rule file has an unsupported or invalid format."; return false; }
            document = parsed;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            error = e.Message;
            return false;
        }
    }

    private bool TryWrite(RosterRuleDocument document, out string? error)
    {
        error = null;
        var temp = _path + "." + Guid.NewGuid().ToString("N") + ".pending";
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
            if (bytes.Length > MaxFileBytes) { error = "Roster-rule file exceeds the size limit."; return false; }
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, _path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            error = e.Message;
            return false;
        }
        finally
        {
            try { File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static bool ValidRecord(string key, RosterRuleRecord? record) =>
        record != null && !string.IsNullOrEmpty(record.TournamentId) && !string.IsNullOrEmpty(record.TeamId) &&
        key == Key(record.TournamentId, record.TeamId) &&
        record.TournamentId.Length <= 128 && record.TeamId.Length <= 128 &&
        Enum.IsDefined(typeof(TournamentRosterMode), record.Mode) && record.InvitedCorePlayerIds != null && record.RegisteredCorePlayerIds != null &&
        record.InvitedCorePlayerIds.Length <= 5 && record.RegisteredCorePlayerIds.Length <= 5 &&
        record.InvitedCorePlayerIds.All(IsPlayerId) && record.RegisteredCorePlayerIds.All(IsPlayerId) &&
        (record.EmergencySubstitutePlayerId == null || IsPlayerId(record.EmergencySubstitutePlayerId));

    private static bool IsPlayerId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 128;
    private static string Key(string tournamentId, string teamId) => $"{tournamentId.Length}:{tournamentId}{teamId}";
}
