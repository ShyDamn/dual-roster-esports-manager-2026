using System.Text.Json;
using BepInEx;
using DualRoster.Development;
using DualRoster.Identity;

namespace DualRoster;

public static class DevelopmentDiagnostics
{
    private static readonly WorldCohortDiagnostic Cohorts = new();

    public static IReadOnlyList<PlayerObservation> CaptureWorld()
    {
        var result = new List<PlayerObservation>();
        var players = DataPlayers.List;
        if (players == null) return result;
        var playerCount = players.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        for (var i = 0; i < playerCount; i++)
        {
            var player = players[i];
            if (player == null || string.IsNullOrWhiteSpace(player.Id)) continue;
            result.Add(new PlayerObservation(player.Id, IdentityAliasRuntime.PlayerNick(player), player.TeamId ?? "", player.Age,
                player.Rating, player.Potential, player.PrRating, player.Retired));
        }
        return result;
    }

    /// <summary>Capture the current world at a monthly interval in long-run diagnostic runners.</summary>
    public static CohortObservation ObserveWorld(DateTime? date = null) =>
        Cohorts.Observe(date ?? CurrentGameDate, CaptureWorld());

    public static DateTime CurrentGameDate
    {
        get
        {
            var current = GlobalValues.CurrentDate;
            return new DateTime(current.Year, current.Month, current.Day,
                current.Hour, current.Minute, current.Second, current.Millisecond, DateTimeKind.Unspecified);
        }
    }

    public static string ExportCohortCsv() => Cohorts.ToCsv();

    public static void ResetCohortProbe() => Cohorts.Reset();

    public static int PopulationCorrectionApplications => PopulationBalance.ApplicationCount;

    /// <summary>Temporary in-memory override for isolated long-run/native checks; null returns to the saved UI setting.</summary>
    public static void SetPopulationCorrectionOverride(bool? enabled) => PopulationBalance.SetOverride(enabled);
}

public static class ScoutingReport
{
    public static ScoutingReportData Build(DataTeam? main, DataTeam? academy)
    {
        var observations = DevelopmentDiagnostics.CaptureWorld();
        var date = DevelopmentDiagnostics.CurrentGameDate;
        ProgressJournal.RecordMonthly(date, observations);
        return DevelopmentReportBuilder.Build(date, observations, ProgressJournal.Read(),
            mainTeamId: main?.Id, academyTeamId: academy?.Id);
    }
}

internal static class ProgressJournal
{
    private const int Schema = 1;
    private const int MaxPointsPerPlayer = 13;
    private const long MaxFileBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    internal static IReadOnlyDictionary<string, IReadOnlyList<ProgressPoint>> Read()
    {
        if (string.IsNullOrWhiteSpace(SlotController.CurrentSlot))
            return new Dictionary<string, IReadOnlyList<ProgressPoint>>(StringComparer.Ordinal);
        var store = ReadStore();
        return store.Players.GroupBy(p => p.Id, StringComparer.Ordinal).ToDictionary(group => group.Key,
            group => (IReadOnlyList<ProgressPoint>)group.Last().Points.OrderBy(point => point.Date).ToArray(), StringComparer.Ordinal);
    }

    internal static void RecordMonthly(DateTime date, IReadOnlyList<PlayerObservation> players)
    {
        if (date == default || string.IsNullOrWhiteSpace(SlotController.CurrentSlot)) return;
        var store = ReadStore();
        var month = date.Year * 12 + date.Month;
        if (store.LastMonth == month) return;
        var timelines = store.Players.GroupBy(p => p.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal);
        var currentProspects = players.Where(player => !player.Retired && player.Age is >= 0 and <= 23).ToArray();
        var currentIds = currentProspects.Select(player => player.Id).ToHashSet(StringComparer.Ordinal);
        store.Players.RemoveAll(timeline => !currentIds.Contains(timeline.Id));
        foreach (var player in currentProspects)
        {
            if (!timelines.TryGetValue(player.Id, out var timeline))
            {
                timeline = new PlayerTimeline { Id = player.Id };
                store.Players.Add(timeline);
                timelines.Add(timeline.Id, timeline);
            }
            timeline.Points.Add(new ProgressPoint(date.Date, player.Age, player.Rating, player.Potential, player.PrRating));
            if (timeline.Points.Count > MaxPointsPerPlayer)
                timeline.Points.RemoveRange(0, timeline.Points.Count - MaxPointsPerPlayer);
        }
        store.LastMonth = month;
        Save(store);
    }

    private static JournalStore ReadStore()
    {
        if (string.IsNullOrWhiteSpace(SlotController.CurrentSlot)) return EmptyStore();
        var path = StorePath();
        if (!File.Exists(path)) return EmptyStore();
        try
        {
            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > MaxFileBytes) throw new InvalidDataException("Progress journal size is outside the allowed range.");
            using var stream = File.OpenRead(path);
            var store = JsonSerializer.Deserialize<JournalStore>(stream, JsonOptions);
            if (store is not { SchemaVersion: Schema } || store.Players == null ||
                store.Players.Any(timeline => timeline == null || string.IsNullOrWhiteSpace(timeline.Id) || timeline.Points == null))
                throw new InvalidDataException("Scouting journal schema or entries are invalid.");
            var career = CareerKey();
            return store.CareerKey == career ? store : EmptyStore();
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Scouting history is unreadable; ignoring it until a valid snapshot can be recorded: {e.Message}");
            return EmptyStore();
        }
    }

    private static JournalStore EmptyStore() => new() { SchemaVersion = Schema, CareerKey = CareerKey() };

    private static void Save(JournalStore store)
    {
        var path = StorePath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(store, JsonOptions));
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static string StorePath()
    {
        var currentSlot = SlotController.CurrentSlot ?? "";
        var slot = string.Concat(currentSlot.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
        if (string.IsNullOrWhiteSpace(slot)) slot = "unknown";
        return Path.Combine(Paths.ConfigPath, "DualRoster", $"scouting-{slot}.json");
    }

    private static string CareerKey()
    {
        var start = GlobalValues.StartGameDate;
        return $"{GlobalValues.WorldSeed}:{start.Year:D4}-{start.Month:D2}-{start.Day:D2}";
    }

    private sealed class JournalStore
    {
        public JournalStore() { }
        public int SchemaVersion { get; set; }
        public int LastMonth { get; set; } = int.MinValue;
        public string CareerKey { get; set; } = "";
        public List<PlayerTimeline> Players { get; set; } = new();
    }

    private sealed class PlayerTimeline
    {
        public PlayerTimeline() { }
        public string Id { get; set; } = "";
        public List<ProgressPoint> Points { get; set; } = new();
    }
}
