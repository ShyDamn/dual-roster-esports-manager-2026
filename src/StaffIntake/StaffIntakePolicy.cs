using System.Globalization;

namespace DualRoster.StaffIntake;

internal readonly record struct StaffIntakePeriod(int Year, int Quarter)
{
    internal static StaffIntakePeriod Containing(DateOnly date) => new(date.Year, (date.Month - 1) / 3 + 1);

    internal string StaffId(int seed, bool domestic, int slot) =>
        string.Create(CultureInfo.InvariantCulture, $"dr-staff-{unchecked((uint)seed):x8}-{Year:D4}q{Quarter}-{(domestic ? "local" : "world")}-{slot:D2}");

    internal float StartingRating(int seed, bool domestic, int slot)
    {
        var variation = unchecked((uint)seed * 16777619u + (uint)(Year * 37 + Quarter * 19 + slot * 41 + (domestic ? 313 : 701)));
        return 11.8f + variation % 290 / 100f;
    }
}

internal readonly record struct StaffMarketCell(string Country, int Role, int Clubs, int Free);

internal sealed class StaffIntakePolicy
{
    internal const int DomesticLimit = 2;
    internal const int InternationalLimit = 8;
    private readonly Dictionary<int, int> _priority;

    internal StaffIntakePolicy(IEnumerable<int> roles) =>
        _priority = roles.Select((role, priority) => (role, priority)).ToDictionary(value => value.role, value => value.priority);

    internal IReadOnlyList<StaffMarketCell> SelectDomestic(string home, IReadOnlyList<StaffMarketCell> cells,
        IReadOnlyCollection<StaffMarketCell> alreadyFunded) => cells
        .Where(cell => cell.Country == home && cell.Free < 2 && !WasFunded(cell, alreadyFunded))
        .OrderBy(cell => _priority[cell.Role]).ThenBy(cell => cell.Free)
        .Take(Math.Max(0, DomesticLimit - alreadyFunded.Count)).ToArray();

    internal IReadOnlyList<StaffMarketCell> SelectInternational(string home, IReadOnlyList<StaffMarketCell> cells,
        IReadOnlyCollection<StaffMarketCell> alreadyFunded) => cells
        .Where(cell => cell.Country != home && cell.Clubs >= 4 && cell.Free == 0 && !WasFunded(cell, alreadyFunded))
        .OrderByDescending(cell => cell.Clubs).ThenBy(cell => _priority[cell.Role]).ThenBy(cell => cell.Country, StringComparer.Ordinal)
        .Take(Math.Max(0, InternationalLimit - alreadyFunded.Count)).ToArray();

    private static bool WasFunded(StaffMarketCell cell, IEnumerable<StaffMarketCell> funded) =>
        funded.Any(previous => previous.Country == cell.Country && previous.Role == cell.Role);
}
