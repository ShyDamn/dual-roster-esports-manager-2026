using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DualRoster.LanVisas;

internal sealed record VisaCase(string PlayerId, DateTime? ExpectedClearance, DateTime Deadline)
{
    internal bool AtRisk => ExpectedClearance == null || ExpectedClearance.Value.Date > Deadline.Date;
}

internal sealed record VisaPlanRecord(string CaseKey, DateTime NotifiedOn, string? ApprovedReserve = null, DateTime? ApprovedOn = null)
{
    internal string? ReserveOn(DateTime date) => ApprovedOn is { } approval && approval.Date <= date.Date
        ? ApprovedReserve : null;
}

internal sealed class VisaDecision
{
    private readonly HashSet<string> _unavailable;
    private readonly string? _reserve;

    internal VisaDecision(IEnumerable<VisaCase> cases, string? reserve, bool reserveClears)
    {
        _unavailable = cases.Where(item => item.AtRisk).Select(item => item.PlayerId)
            .ToHashSet(StringComparer.Ordinal);
        _reserve = reserveClears && _unavailable.Count == 1 ? reserve : null;
    }

    internal bool HasRisk => _unavailable.Count > 0;
    internal bool CanAuthorizeReserve => _reserve != null;
    internal bool CanPlay(string id) => !_unavailable.Contains(id);
    internal string? ActiveReserve(string? approvedReserve) =>
        _reserve != null && _reserve == approvedReserve ? _reserve : null;
}

internal static class VisaPolicy
{
    internal const int MinimumNoticeDays = 7;
    private const int MaximumProcessingDays = 31;
    private const int RefusalReviewDays = 10;
    private static readonly HashSet<string> SimulatedPassports = new(
        "AR BR BY CN CO IN ID IR KZ MX MN PK PH RU RS TR UA VN ZA".Split(' '), StringComparer.Ordinal);
    private static readonly HashSet<string> Destinations = new(
        "US CA GB AU CN DE FR DK SE PL CZ AT ES PT HU".Split(' '), StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, string> Countries = CountryCodes();

    internal static bool IsSupportedHost(string? country) => Destinations.Contains(Code(country));
    internal static DateTime Deadline(DateTime arrival) => arrival.Date.AddDays(-2);
    internal static bool IsConfirmedRefusal(VisaCase? visa, DateTime appliedOn, DateTime today) =>
        visa is { ExpectedClearance: null } && (today.Date - appliedOn.Date).Days >= RefusalReviewDays;
    internal static bool CanClearRoster(int refusedStarters, bool hasEligibleReserve) =>
        refusedStarters == 0 || refusedStarters == 1 && hasEligibleReserve;

    internal static VisaCase? Evaluate(string eventKey, string playerId, string? nationality, string? host,
        DateTime appliedOn, DateTime deadline)
    {
        var passport = Code(nationality);
        var destination = Code(host);
        // This is a game balance table. Passport and host pairs outside it are out of scope.
        if (!Destinations.Contains(destination) || !SimulatedPassports.Contains(passport) || passport == destination)
            return null;
        var seed = SHA256.HashData(Encoding.UTF8.GetBytes($"{eventKey}\n{playerId}\n{passport}\n{destination}"));
        var percentile = BinaryPrimitives.ReadUInt16LittleEndian(seed) % 100;
        var lead = 9 + seed[2] % 8;
        if (percentile is >= 3 and < 19) lead += 7 + seed[3] % 9;
        DateTime? completion = percentile < 3 ? null : appliedOn.Date.AddDays(Math.Min(lead, MaximumProcessingDays));
        return new VisaCase(playerId, completion, deadline.Date);
    }

    internal static string CaseKey(string eventId, string teamId, DateTime date, IEnumerable<string>? starters = null)
    {
        var ticks = date.Date.Ticks.ToString(CultureInfo.InvariantCulture);
        var lineup = starters == null ? "" : string.Join("\n", starters.OrderBy(id => id, StringComparer.Ordinal));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{eventId}\n{teamId}\n{ticks}\n{lineup}")).AsSpan(0, 12));
    }

    private static string Code(string? country) =>
        string.IsNullOrWhiteSpace(country) ? "" : Countries.GetValueOrDefault(country.Trim(), country.Trim().ToUpperInvariant());

    private static Dictionary<string, string> CountryCodes()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["USA"] = "US", ["UK"] = "GB", ["Czech Republic"] = "CZ", ["Brasil"] = "BR",
            ["Russia"] = "RU", ["Russian Federation"] = "RU", ["PRC"] = "CN", ["Turkey"] = "TR"
        };
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            var region = new RegionInfo(culture.Name);
            result.TryAdd(region.EnglishName, region.TwoLetterISORegionName);
            result.TryAdd(region.ThreeLetterISORegionName, region.TwoLetterISORegionName);
        }
        return result;
    }
}
