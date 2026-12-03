using System.Text.Json;

namespace DualRoster.SponsorObligations;

internal sealed class SponsorCampaignRecord
{
    public SponsorCampaignTerms Terms { get; set; } = null!;
    public SponsorObligationProgress[] Progress { get; set; } = Array.Empty<SponsorObligationProgress>();
    public long PenaltiesSettled { get; set; }
    public bool Closed { get; set; }
}

internal sealed class SponsorObligationsDocument
{
    public int SchemaVersion { get; set; } = 1;
    public List<SponsorCampaignRecord> Campaigns { get; set; } = new();
}

internal static class SponsorObligationsStore
{
    private const int MaxFileBytes = 256 * 1024;
    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = false };

    internal static bool TryRead(out SponsorObligationsDocument document, out string? error)
    {
        lock (Sync)
        {
            document = new SponsorObligationsDocument();
            error = null;
            if (!TryPath(out var path, out error)) return false;
            if (!File.Exists(path)) return true;
            try
            {
                var info = new FileInfo(path);
                if (info.Length > MaxFileBytes)
                {
                    error = "Sponsor obligation data exceeds the supported size.";
                    return false;
                }
                var loaded = JsonSerializer.Deserialize<SponsorObligationsDocument>(File.ReadAllText(path), JsonOptions);
                if (!IsValid(loaded))
                {
                    error = "Sponsor obligation data is invalid and was left unchanged.";
                    return false;
                }
                document = loaded!;
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
            {
                error = e.Message;
                return false;
            }
        }
    }

    internal static bool TryWrite(SponsorObligationsDocument document, out string? error)
    {
        lock (Sync)
        {
            error = null;
            if (!IsValid(document))
            {
                error = "Sponsor obligation state is outside the supported limits.";
                return false;
            }
            if (!TryPath(out var path, out error)) return false;
            var temp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var json = JsonSerializer.Serialize(document, JsonOptions);
                if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxFileBytes)
                {
                    error = "Sponsor obligation data exceeds the supported size.";
                    return false;
                }
                File.WriteAllText(temp, json);
                File.Move(temp, path, true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
            {
                error = e.Message;
                return false;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static bool TryPath(out string path, out string? error)
    {
        path = "";
        error = null;
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Length > 64 ||
            slot.Any(character => !char.IsLetterOrDigit(character) && character is not ('-' or '_')))
        {
            error = "The current career slot is unavailable.";
            return false;
        }
        try
        {
            var root = Path.GetFullPath(MessagePackStorage.PATH);
            var directory = Path.GetFullPath(Path.Combine(root, "DualRoster"));
            var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!directory.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                error = "The sponsor data directory is outside the current career.";
                return false;
            }
            path = Path.GetFullPath(Path.Combine(directory, $"sponsor-obligations-{slot}.json"));
            if (!path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                error = "The sponsor data file is outside the current career.";
                path = "";
                return false;
            }
            return true;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = e.Message;
            return false;
        }
    }

    private static bool IsValid(SponsorObligationsDocument? document)
    {
        if (document?.SchemaVersion != 1 || document.Campaigns == null || document.Campaigns.Count > 32) return false;
        foreach (var campaign in document.Campaigns)
        {
            if (campaign == null) return false;
            var terms = campaign.Terms;
            if (terms == null || !Guid.TryParseExact(terms.Id, "N", out _) ||
                string.IsNullOrWhiteSpace(terms.TeamId) || terms.TeamId.Length > 128 ||
                terms.SignedOn.TimeOfDay != TimeSpan.Zero || terms.EndsOn != terms.SignedOn.AddDays(30) ||
                string.IsNullOrWhiteSpace(terms.SponsorName) || terms.SponsorName.Length > 80 || terms.MissedPenalty != 1_000 || terms.PenaltyCap != 2_500 ||
                terms.Obligations == null || terms.Obligations.Length != 3 ||
                terms.Obligations.Any(item => item == null) ||
                terms.Obligations.Select(item => item.Kind).Distinct().Count() != 3 ||
                campaign.Progress == null || campaign.Progress.Length != 3 ||
                campaign.PenaltiesSettled < 0 || campaign.PenaltiesSettled > terms.PenaltyCap)
                return false;

            var expected = new Dictionary<SponsorDeliverableKind, (string Id, int Due, int Players, int Matches, long Reward, long LatePenalty)>
            {
                [SponsorDeliverableKind.MediaDay] = (terms.Id + "-media", 7, 3, 0, 8_000, 800),
                [SponsorDeliverableKind.Interview] = (terms.Id + "-interview", 14, 1, 0, 6_000, 600),
                [SponsorDeliverableKind.JerseyExposure] = (terms.Id + "-jersey", 30, 5, 3, 16_000, 1_600)
            };
            foreach (var obligation in terms.Obligations)
            {
                if (!expected.TryGetValue(obligation.Kind, out var rule) || obligation.Id != rule.Id ||
                    obligation.DueOn != terms.SignedOn.AddDays(rule.Due) || obligation.GraceEndsOn != terms.EndsOn.AddDays(7) ||
                    obligation.RequiredPlayers != rule.Players || obligation.RequiredMatchDays != rule.Matches ||
                    obligation.Reward != rule.Reward || obligation.LatePenalty != rule.LatePenalty)
                    return false;
            }

            var ids = terms.Obligations.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            if (campaign.Progress.Any(item => item == null || !ids.Contains(item.ObligationId) ||
                item.ParticipantIds == null || item.ParticipantIds.Length > 5 ||
                item.ExposureDays == null || item.ExposureDays.Length > 37 ||
                item.SettledCredit < 0 || item.SettledCredit > 16_000 ||
                item.SettledPenalty < 0 || item.SettledPenalty > terms.PenaltyCap)) return false;
            if (campaign.Progress.Select(item => item.ObligationId).Distinct(StringComparer.Ordinal).Count() != 3) return false;
            foreach (var state in campaign.Progress)
            {
                if (state.ExposureDays.Any(item => item == null)) return false;
                var obligation = terms.Obligations.Single(item => item.Id == state.ObligationId);
                if (!SponsorObligationsPolicy.IsPersistableScheduleDate(terms, obligation, state.ScheduledOn)) return false;
                if (state.CompletedOn != null && (state.CompletedOn.Value.Date < terms.SignedOn ||
                    state.CompletedOn.Value.Date > terms.EndsOn.AddDays(7))) return false;
                if (state.ExposureDays.Select(item => item.Date.Date).Distinct().Count() != state.ExposureDays.Length ||
                    state.ExposureDays.Any(item => item == null || item.Date.Date < terms.SignedOn ||
                        item.Date.Date > terms.EndsOn.AddDays(7) || string.IsNullOrWhiteSpace(item.TournamentId) ||
                        item.TournamentId.Length > 128 || item.PlayerIds == null || item.PlayerIds.Length > 5 ||
                        item.PlayerIds.Distinct(StringComparer.Ordinal).Count() != item.PlayerIds.Length)) return false;
            }
        }
        return true;
    }
}
