using System.Text.Json;
using BepInEx;

namespace DualRoster;

internal sealed class EconomyConfiguration
{
    public int SchemaVersion { get; set; } = 1;
    public MajorStickerOptions MajorStickers { get; set; } = new();
    public TravelExpenseOptions Travel { get; set; } = new();
}

internal sealed class MajorStickerOptions
{
    public bool Enabled { get; set; } = true;
    // Gameplay calibration only: real Valve/TO sales totals are not public.
    public long GrossEventRevenueEstimate { get; set; } = 30_000_000;
    public int OrganizationPercent { get; set; } = 50;
    public List<int> PlacementBasisPoints { get; set; } = MajorRoyaltyCalculator.DefaultPlacementBasisPoints.ToList();
}

internal sealed class TravelExpenseOptions
{
    public bool Enabled { get; set; } = true;
    public int RosterPlayers { get; set; } = 5;
    // Default travel party: five players, one coach and two support staff.
    public int AdditionalTravelers { get; set; } = 3;
    public int HotelRoomCapacity { get; set; } = 2;
    public bool ForecastBusinessClass { get; set; }
    public bool ForecastFiveStarHotel { get; set; }
    public Dictionary<string, TravelCoverage> OrganizerCoverageByTier { get; set; } =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Major"] = new(50, 50),
            ["T1"] = new(35, 35),
            ["T2"] = new(20, 20),
            ["T3"] = new(10, 10),
            ["T4"] = new(0, 0)
        };
}

internal static class EconomySettings
{
    private const long MaxRevenueEstimate = 10_000_000_000;
    private const int MaxConfigurationBytes = 128 * 1024;
    private static readonly object Sync = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
    private static EconomyConfiguration? _current;

    internal static EconomyConfiguration Current
    {
        get { lock (Sync) return _current ??= Load(); }
    }

    internal static string FilePath => Path.Combine(Paths.GameRootPath, "DualRoster", "economy.json");

    private static EconomyConfiguration Load()
    {
        var defaults = new EconomyConfiguration();
        try
        {
            var path = FilePath;
            if (!File.Exists(path))
            {
                SaveDefaults(path, defaults);
                return defaults;
            }
            if (new FileInfo(path).Length > MaxConfigurationBytes)
                throw new InvalidDataException("The economy configuration exceeds 128 KiB.");
            var loaded = JsonSerializer.Deserialize<EconomyConfiguration>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidDataException("The economy configuration is empty.");
            Validate(loaded);
            return loaded;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Economy configuration could not be loaded; defaults used and the original file kept: {e.Message}");
            return defaults;
        }
    }

    private static void SaveDefaults(string path, EconomyConfiguration defaults)
    {
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(defaults, JsonOptions));
            try { File.Move(temporary, path, false); }
            catch (IOException) when (File.Exists(path) && new FileInfo(path).Length <= MaxConfigurationBytes) { }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void Validate(EconomyConfiguration configuration)
    {
        if (configuration.SchemaVersion != 1 || configuration.MajorStickers == null || configuration.Travel == null)
            throw new InvalidDataException("Unsupported economy configuration schema.");
        var stickers = configuration.MajorStickers;
        if (stickers.GrossEventRevenueEstimate is < 0 or > MaxRevenueEstimate || stickers.OrganizationPercent is < 0 or > 100)
            throw new InvalidDataException("Major royalty estimate or organization split is outside its supported range.");
        stickers.PlacementBasisPoints = MajorRoyaltyCalculator.NormalizePlacementWeights(stickers.PlacementBasisPoints).ToList();

        var travel = configuration.Travel;
        if (travel.RosterPlayers is < 1 or > 25 || travel.AdditionalTravelers is < 0 or > 25 || travel.HotelRoomCapacity is < 1 or > 8)
            throw new InvalidDataException("Travel party settings are outside their supported range.");
        travel.OrganizerCoverageByTier = travel.OrganizerCoverageByTier == null
            ? new Dictionary<string, TravelCoverage>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, TravelCoverage>(travel.OrganizerCoverageByTier, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in travel.OrganizerCoverageByTier)
            if (pair.Value == null || pair.Value.FlightsPercent is < 0 or > 100 || pair.Value.HotelPercent is < 0 or > 100)
                throw new InvalidDataException($"Organizer coverage for {pair.Key} must be between 0 and 100 percent.");
    }
}
