using System.Text.Json;
using System.Text;

namespace DualRoster;

internal sealed record LanTravelProfileAssignment(string TournamentId, string ProfileId, DateTime AssignedAt);

internal sealed class LanTravelProfileState
{
    public int SchemaVersion { get; set; } = 1;
    public List<LanTravelProfile> CustomProfiles { get; set; } = new();
    public Dictionary<string, LanTravelProfileAssignment> Assignments { get; set; } = new(StringComparer.Ordinal);
}

internal static class LanTravelProfileStore
{
    private const int MaxStateBytes = 128 * 1024;
    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static string _path = "";
    private static LanTravelProfileState _state = new();
    private static bool _writable = true;

    internal static IReadOnlyList<LanTravelProfile> Profiles
    {
        get { lock (Sync) return LanTravelProfileCatalog.BuiltIns.Concat(Load().CustomProfiles).ToArray(); }
    }

    internal static LanTravelProfileAssignment? Assignment(string tournamentId)
    {
        lock (Sync)
            return Load().Assignments.TryGetValue(tournamentId, out var assignment) ? assignment : null;
    }

    internal static string[] AssignedTournamentIds()
    {
        lock (Sync) return Load().Assignments.Keys.ToArray();
    }

    internal static bool TryResolve(
        string tournamentId,
        string tournamentName,
        string organizerName,
        out LanTravelProfile? profile,
        out DateTime assignedAt)
    {
        lock (Sync)
        {
            var state = Load();
            if (state.Assignments.TryGetValue(tournamentId, out var assignment))
            {
                assignedAt = assignment.AssignedAt.Date;
                profile = LanTravelProfileResolver.ResolveSelected(assignment.ProfileId, Available(state));
                return profile != null;
            }

            assignedAt = DateTime.MinValue;
            profile = null;
            foreach (var candidate in Available(state))
            {
                profile = LanTravelProfileResolver.ResolveExact(candidate, tournamentId, tournamentName, organizerName);
                if (profile != null) return true;
            }
            return false;
        }
    }

    internal static bool TryAssign(string tournamentId, string profileId, DateTime assignedAt)
    {
        if (string.IsNullOrWhiteSpace(tournamentId) || tournamentId.Length > 256) return false;
        var id = profileId?.Trim() ?? "";
        if (!string.Equals(id, LanTravelProfileCatalog.LegacyProfileId, StringComparison.OrdinalIgnoreCase)
            && ResolveProfile(id) == null) return false;
        lock (Sync)
        {
            var state = Load();
            if (!_writable) return false;
            state.Assignments.TryGetValue(tournamentId, out var current);
            var hasActivity = HasRecordedOperation(tournamentId);
            if (!LanTravelProfileMutationPolicy.CanChangeAssignment(current?.ProfileId, id, hasActivity,
                    HasBookingForProfile(tournamentId, id))) return false;
            if (current != null && string.Equals(current.ProfileId, id, StringComparison.OrdinalIgnoreCase)) return true;
            state.Assignments[tournamentId] = new(tournamentId, id, assignedAt.Date);
            return Save(state);
        }
    }

    internal static bool TryAddCustomProfile(LanTravelProfile profile)
    {
        if (profile == null) return false;
        try { profile.Validate(); }
        catch (ArgumentException) { return false; }
        lock (Sync)
        {
            var state = Load();
            if (!_writable || Available(state).Any(x => string.Equals(x.Id, profile.Id, StringComparison.OrdinalIgnoreCase))) return false;
            profile = profile with
            {
                ExactTournamentIds = Array.Empty<string>(),
                ExactTournamentNames = Array.Empty<string>(),
                ExactOrganizerNames = Array.Empty<string>(),
                SourceUrl = ""
            };
            state.CustomProfiles.Add(profile);
            return Save(state);
        }
    }

    internal static bool TryUpdateCustomProfile(LanTravelProfile profile)
    {
        if (profile == null || LanTravelProfileCatalog.BuiltIns.Any(x => string.Equals(x.Id, profile.Id, StringComparison.OrdinalIgnoreCase))) return false;
        try { profile.Validate(); }
        catch (ArgumentException) { return false; }
        lock (Sync)
        {
            var state = Load();
            if (!_writable) return false;
            var hasActivity = HasProfileBooking(profile.Id) || state.Assignments.Values.Any(x =>
                string.Equals(x.ProfileId, profile.Id, StringComparison.OrdinalIgnoreCase) && HasRecordedOperation(x.TournamentId));
            if (!LanTravelProfileMutationPolicy.CanEditTerms(hasActivity)) return false;
            var index = state.CustomProfiles.FindIndex(x => string.Equals(x.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return false;
            profile = profile with
            {
                ExactTournamentIds = Array.Empty<string>(),
                ExactTournamentNames = Array.Empty<string>(),
                ExactOrganizerNames = Array.Empty<string>(),
                SourceUrl = ""
            };
            state.CustomProfiles[index] = profile;
            return Save(state);
        }
    }

    internal static LanTravelProfile NewCustomProfile(string displayName)
    {
        var cleanName = string.IsNullOrWhiteSpace(displayName) ? "Custom LAN profile" : displayName.Trim();
        return LanTravelProfileCatalog.BlastPremier2026 with
        {
            Id = "custom-" + Guid.NewGuid().ToString("N"),
            DisplayName = cleanName,
            FlightReimbursementPercent = 0,
            HotelProvidedPercent = 0,
            AdvanceDiscountPercent = 0,
            AdvanceHotelDiscountPercent = 0,
            VisaEstimatePerTraveler = 0,
            OtherEstimatePerTraveler = 0,
            ExactTournamentIds = Array.Empty<string>(),
            ExactTournamentNames = Array.Empty<string>(),
            ExactOrganizerNames = Array.Empty<string>(),
            SourceDocumentTitle = "User-configured estimate",
            SourceUrl = "",
            SourceEvidence = "Organizer terms and estimated amounts are configured by the user.",
            SourceEvidenceRussian = "Условия организатора и суммы оценок настраивает пользователь.",
            FlightClassNote = "Route duration and ticket class are not verified by the profile.",
            FlightClassNoteRussian = "Профиль не подтверждает длительность маршрута и класс билета.",
            HasApproximateValues = true
        };
    }

    private static LanTravelProfile? ResolveProfile(string id) => LanTravelProfileResolver.ResolveSelected(id, Profiles);

    private static IEnumerable<LanTravelProfile> Available(LanTravelProfileState state) =>
        LanTravelProfileCatalog.BuiltIns.Concat(state.CustomProfiles);

    private static bool HasRecordedOperation(string tournamentId)
    {
        var eventToken = LanTravelPostingPolicy.EventToken(tournamentId);
        var eventNeedle = "|" + eventToken + "|";
        return HasRecordedOperation(DataFinances.Club, "main", eventNeedle)
            || HasRecordedOperation(DataFinances.Academy, "academy", eventNeedle);
    }

    private static bool HasRecordedOperation(BudgetLedger? ledger, string wallet, string eventNeedle)
    {
        var transactions = ledger?.Transactions;
        if (transactions == null) return false;
        for (var i = 0; i < transactions.Count; i++)
        {
            var transaction = transactions[i];
            var description = transaction.Description ?? "";
            if (transaction.Amount != 0 && description.Contains(eventNeedle, StringComparison.Ordinal)
                && (description.StartsWith("DRLANBOOK|" + wallet + "|", StringComparison.Ordinal)
                    || description.StartsWith("DRLAN|" + wallet + "|", StringComparison.Ordinal))) return true;
        }
        return false;
    }

    private static bool HasBookingForProfile(string tournamentId, string profileId)
    {
        var eventToken = LanTravelPostingPolicy.EventToken(tournamentId);
        var profileToken = LanTravelPostingPolicy.ProfileToken(profileId);
        var marker = "|" + eventToken + "|" + profileToken + "|";
        return HasBookingForProfile(DataFinances.Club, "main", marker)
            || HasBookingForProfile(DataFinances.Academy, "academy", marker);
    }

    private static bool HasBookingForProfile(BudgetLedger? ledger, string wallet, string marker)
    {
        var transactions = ledger?.Transactions;
        if (transactions == null) return false;
        for (var i = 0; i < transactions.Count; i++)
        {
            var transaction = transactions[i];
            if (transaction.Amount < 0 && transaction.Description.StartsWith("DRLANBOOK|" + wallet + "|", StringComparison.Ordinal)
                && transaction.Description.Contains(marker, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static bool HasProfileBooking(string profileId)
    {
        var profileToken = LanTravelPostingPolicy.ProfileToken(profileId);
        return HasProfileBooking(DataFinances.Club, "main", profileToken)
            || HasProfileBooking(DataFinances.Academy, "academy", profileToken);
    }

    internal static bool HasFinancialActivity(string tournamentId)
    {
        lock (Sync) return HasRecordedOperation(tournamentId);
    }

    internal static bool HasFinancialActivityForProfile(string profileId)
    {
        lock (Sync)
        {
            var state = Load();
            return HasProfileBooking(profileId) || state.Assignments.Values.Any(x =>
                string.Equals(x.ProfileId, profileId, StringComparison.OrdinalIgnoreCase) && HasRecordedOperation(x.TournamentId));
        }
    }

    private static bool HasProfileBooking(BudgetLedger? ledger, string wallet, string profileToken)
    {
        var transactions = ledger?.Transactions;
        if (transactions == null) return false;
        var marker = "|" + profileToken + "|";
        for (var i = 0; i < transactions.Count; i++)
        {
            var transaction = transactions[i];
            if (transaction.Amount < 0 && transaction.Description.StartsWith("DRLANBOOK|" + wallet + "|", StringComparison.Ordinal)
                && transaction.Description.Contains(marker, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static LanTravelProfileState Load()
    {
        var path = CurrentPath();
        if (path == null)
        {
            _path = "";
            _state = new();
            _writable = false;
            return _state;
        }
        if (path == _path) return _state;

        _path = path;
        _state = new();
        _writable = true;
        try
        {
            if (!File.Exists(path)) return _state;
            if (new FileInfo(path).Length > MaxStateBytes) throw new InvalidDataException("LAN travel settings exceed 128 KiB.");
            _state = JsonSerializer.Deserialize<LanTravelProfileState>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidDataException("LAN travel settings are empty.");
            Validate(_state);
        }
        catch (Exception e)
        {
            _writable = false;
            _state = new();
            Plugin.Logger.LogWarning($"LAN travel selections are unavailable; original settings kept: {e.Message}");
        }
        return _state;
    }

    private static string? CurrentPath()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrWhiteSpace(slot) || slot.Length > 64
            || slot.Any(c => !char.IsLetterOrDigit(c) && c != '-' && c != '_')) return null;
        return Path.Combine(MessagePackStorage.PATH, "DualRoster", "lan-travel-" + slot + ".json");
    }

    private static void Validate(LanTravelProfileState state)
    {
        if (state.SchemaVersion != 1 || state.CustomProfiles == null || state.Assignments == null)
            throw new InvalidDataException("Unsupported LAN travel settings schema.");
        if (state.CustomProfiles.Count > 50 || state.Assignments.Count > 500)
            throw new InvalidDataException("LAN travel settings contain too many entries.");
        foreach (var profile in state.CustomProfiles)
        {
            profile.Validate();
            if (profile.SourceUrl != "" || profile.ExactTournamentIds.Length != 0
                || profile.ExactTournamentNames.Length != 0 || profile.ExactOrganizerNames.Length != 0)
                throw new InvalidDataException("Custom LAN profiles cannot define automatic aliases or external source links.");
        }
        foreach (var pair in state.Assignments)
        {
            var assignment = pair.Value;
            if (assignment == null || pair.Key.Length > 256 || pair.Key != assignment.TournamentId
                || string.IsNullOrWhiteSpace(assignment.ProfileId) || assignment.ProfileId.Length > 64)
                throw new InvalidDataException("LAN travel assignment is invalid.");
        }
    }

    private static bool Save(LanTravelProfileState state)
    {
        var path = CurrentPath();
        if (!_writable || path == null) return false;
        try
        {
            var directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var json = JsonSerializer.Serialize(state, JsonOptions);
                if (Encoding.UTF8.GetByteCount(json) > MaxStateBytes) return false;
                File.WriteAllText(temporary, json);
                File.Move(temporary, path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            _path = path;
            _state = state;
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"LAN travel settings could not be saved: {e.Message}");
            return false;
        }
    }
}
