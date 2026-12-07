using System.Globalization;
using DualRoster.RegionalVrs;

namespace DualRoster;

/// <summary>Game estimates for a budget round trip and shared rooms throughout a LAN stay.</summary>
internal static class StandardTravelQuote
{
    private readonly record struct Hub(double Latitude, double Longitude, int NightlyRate);
    private static readonly Dictionary<string, Hub> CountryHubs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PL"] = new(52.17, 20.97, 70), ["BR"] = new(-23.43, -46.47, 70),
        ["US"] = new(40.64, -73.78, 110), ["CA"] = new(43.68, -79.63, 105),
        ["AR"] = new(-34.82, -58.54, 65), ["DE"] = new(50.04, 8.56, 95),
        ["FR"] = new(49.01, 2.55, 105), ["GB"] = new(51.47, -.45, 110),
        ["SE"] = new(59.65, 17.92, 95), ["DK"] = new(55.62, 12.65, 105),
        ["FI"] = new(60.32, 24.97, 90), ["NO"] = new(60.19, 11.10, 105),
        ["NL"] = new(52.31, 4.77, 100), ["BE"] = new(50.90, 4.48, 95),
        ["ES"] = new(40.47, -3.56, 85), ["PT"] = new(38.77, -9.13, 80),
        ["IT"] = new(41.80, 12.24, 95), ["MT"] = new(35.86, 14.48, 85),
        ["RO"] = new(44.57, 26.09, 70), ["RS"] = new(44.82, 20.31, 70),
        ["HU"] = new(47.44, 19.26, 75), ["CZ"] = new(50.10, 14.26, 80),
        ["UA"] = new(50.35, 30.89, 65), ["RU"] = new(55.97, 37.41, 80),
        ["TR"] = new(41.26, 28.74, 80), ["KZ"] = new(51.02, 71.47, 65),
        ["SA"] = new(24.96, 46.70, 100), ["AE"] = new(25.25, 55.37, 105),
        ["CN"] = new(40.08, 116.58, 75), ["MN"] = new(47.65, 106.82, 65),
        ["HK"] = new(22.31, 113.91, 110), ["SG"] = new(1.36, 103.99, 110),
        ["JP"] = new(35.77, 140.39, 95), ["KR"] = new(37.46, 126.44, 90),
        ["AU"] = new(-33.95, 151.18, 105), ["NZ"] = new(-37.01, 174.79, 100)
    };

    private static readonly Dictionary<string, Hub> CityHubs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PL:Katowice"] = new(50.47, 19.08, 70),
        ["PL:Kraków"] = new(50.08, 19.79, 75),
        ["BR:Rio de Janeiro"] = new(-22.81, -43.25, 70),
        ["DE:Cologne"] = new(50.87, 7.14, 95),
        ["RO:Cluj-Napoca"] = new(46.79, 23.69, 70),
        ["ES:Barcelona"] = new(41.30, 2.08, 95),
        ["PT:Porto"] = new(41.24, -8.68, 80),
        ["US:Atlanta"] = new(33.64, -84.43, 105),
        ["US:Fort Worth"] = new(32.90, -97.04, 105),
        ["CN:Suzhou"] = new(31.20, 121.34, 75)
    };

    private static readonly IReadOnlyDictionary<string, string> CountryCodes = BuildCountryCodes();

    internal static TravelEstimate Estimate(string origin, string destination, string? city, int nights, int travelers,
        int roomCapacity, TravelCoverage coverage)
    {
        if (nights <= 0) throw new ArgumentOutOfRangeException(nameof(nights));
        if (travelers <= 0) throw new ArgumentOutOfRangeException(nameof(travelers));
        if (roomCapacity <= 0) throw new ArgumentOutOfRangeException(nameof(roomCapacity));
        var originCode = CountryCode(origin);
        var destinationCode = CountryCode(destination);
        var knownCity = CityHubs.TryGetValue(destinationCode + ":" + city?.Trim(), out var end);
        if (!knownCity) end = CountryHubs.GetValueOrDefault(destinationCode);
        var distance = Distance(originCode, destinationCode, end, knownCity);
        var returnFare = (long)(Math.Round((90 + .076 * distance) / 10, MidpointRounding.AwayFromZero) * 10);
        var rooms = (travelers + roomCapacity - 1) / roomCapacity;
        var nightlyRate = end.NightlyRate > 0 ? end.NightlyRate : 90;
        return new(
            TravelCostCalculator.ScaleAndCover(returnFare, travelers, 1, coverage.FlightsPercent),
            TravelCostCalculator.ScaleAndCover(nightlyRate * (long)nights, rooms, 1, coverage.HotelPercent));
    }

    // The stock booking without an event manager doubles its field internally.
    internal static int NativePrice(long quote, int originalField, bool automaticBooking) =>
        (int)Math.Clamp(quote / (automaticBooking ? 2 : 1), 0, Math.Max(0, originalField));

    private static double Distance(string origin, string destination, Hub end, bool exactDestination)
    {
        var domestic = StringComparer.OrdinalIgnoreCase.Equals(origin, destination);
        if (domestic && !exactDestination) return 450;
        if (end.NightlyRate > 0 && CountryHubs.TryGetValue(origin, out var start))
            return Math.Max(250, GreatCircleDistance(start, end));
        if (domestic) return 450;
        var fromRegion = VrsRegions.ForLineup(new[] { origin });
        var toRegion = VrsRegions.ForLineup(new[] { destination });
        return fromRegion != null && fromRegion == toRegion ? 1800 : 8500;
    }

    private static double GreatCircleDistance(Hub start, Hub end)
    {
        const double radians = Math.PI / 180;
        const double earthRadiusKm = 6371;
        var latitude = Math.Sin((end.Latitude - start.Latitude) * radians / 2);
        var longitude = Math.Sin((end.Longitude - start.Longitude) * radians / 2);
        var haversine = latitude * latitude +
            Math.Cos(start.Latitude * radians) * Math.Cos(end.Latitude * radians) * longitude * longitude;
        return 2 * earthRadiusKm * Math.Asin(Math.Sqrt(Math.Clamp(haversine, 0, 1)));
    }

    private static string CountryCode(string name)
    {
        var trimmed = name.Trim();
        return CountryCodes.GetValueOrDefault(trimmed, trimmed);
    }

    private static IReadOnlyDictionary<string, string> BuildCountryCodes()
    {
        var countries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Czech Republic"] = "CZ", ["Brasil"] = "BR", ["PRC"] = "CN",
            ["Russian Federation"] = "RU", ["UK"] = "GB", ["USA"] = "US", ["UAE"] = "AE"
        };
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            var region = new RegionInfo(culture.Name);
            countries.TryAdd(region.EnglishName, region.TwoLetterISORegionName);
            countries.TryAdd(region.ThreeLetterISORegionName, region.TwoLetterISORegionName);
        }
        return countries;
    }
}
