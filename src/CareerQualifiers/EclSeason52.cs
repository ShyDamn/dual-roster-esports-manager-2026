namespace DualRoster.CareerQualifiers;

internal sealed record QualifierEdition(string Key, string Name, DateTime FinalDay, int PrizeFund, string Source);

internal static class EclSeason52
{
    private const string EventPrefix = "dr-calendar-2026-ecl52-europe-";
    private const string CupPrefix = EventPrefix + "cup-";
    private const string CupsSource = "https://pro.eslgaming.com/tour/details/esl-challenger-league-season-52-regional-cups/";
    private const string FinalsSource = "https://pro.eslgaming.com/tour/details/esl-challenger-league-season-52-regional-finals/";
    internal const string ProLeagueKey = "dr-calendar-2027-epl-25";
    internal const string ProLeagueName = "ESL Pro League Season 25";

    internal static QualifierEdition EuropeFinals { get; } = new(EventPrefix + "finals",
        "ESL Challenger League Season 52 Europe Regional Finals", new DateTime(2026, 12, 18), 2_000, FinalsSource);

    internal static IReadOnlyList<QualifierEdition> EuropeCups { get; } = new (int Month, int Day)[]
    {
        (7, 14), (8, 4), (8, 16), (8, 20), (9, 1), (9, 8), (9, 24), (10, 9),
        (10, 23), (11, 5), (11, 9), (11, 14), (12, 5), (12, 9)
    }.Select((date, index) => new QualifierEdition(CupPrefix + (index + 1).ToString("00"),
        $"ESL Challenger League Season 52 Europe Cup {index + 1}", new DateTime(2026, date.Month, date.Day),
        7_000, CupsSource)).ToArray();

    internal static bool IsCup(string? key) => key != null && key.StartsWith(CupPrefix, StringComparison.Ordinal)
        && EuropeCups.Any(cup => cup.Key == key);
}
