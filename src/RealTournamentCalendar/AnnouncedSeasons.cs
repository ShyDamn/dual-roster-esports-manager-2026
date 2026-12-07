namespace DualRoster.RealTournamentCalendar;

internal static partial class RealTournamentCatalog
{
    private const string Esl2028 = Esl + "2025/10/2028-counter-strike-calendar/";
    private const string Esl2028Revision = Esl + "2026/11/esl-pro-league-season-26-additional-information/";
    private const string Esl2029 = Esl + "2026/12/2029-counter-strike-calendar/";
    private const string Pgl2028 = "https://www.hltv.org/news/45740/pgl-adjust-2028-calendar";
    private const string Blast2028 = "https://blast.tv/cs/news/blast-2028-dates-announced";
    private const string Blast2028SecondHalf = "https://www.hltv.org/news/44202/blast-unveils-final-two-2028-events-with-another-potential-clash";
    private const string Fissure2028 = "https://fissure.pro/news/fissure-playground-cs2-2028-update";
    private const string MajorWindows2028 = "https://www.hltv.org/news/40764/valve-sets-start-of-march-as-deadline-for-2027-and-2028-major-proposals";

    private static readonly RealTournamentEdition[] Season2028 =
    {
        Announced(2028, "BLAST", 1, 1, 24, Blast2028),
        Announced(2028, "PGL", 1, 1, 24, Pgl2028, 1_000_000),
        Announced(2028, "ESL", 1, 2, 6, Esl2028),
        Announced(2028, "PGL", 2, 2, 21, Pgl2028, 1_000_000),
        Announced(2028, "FISSURE", 1, 2, 28, Fissure2028),
        Announced(2028, "BLAST", 2, 3, 6, Blast2028SecondHalf),
        Announced(2028, "ESL", 2, 3, 19, Esl2028Revision),
        Announced(2028, "PGL", 3, 4, 3, Pgl2028, 1_000_000),
        Announced(2028, "BLAST", 3, 4, 16, "https://www.hltv.org/events/9062/blast-event-3-2028"),
        Announced(2028, "ESL", 3, 4, 16, Esl + "2026/06/iem-usa-additional-information/"),
        Announced(2028, "PGL", 4, 5, 1, Pgl2028, 1_000_000),
        Announced(2028, "FISSURE", 2, 5, 8, "https://www.hltv.org/events/8335/fissure-event-2-2028"),
        Announced(2028, "BLAST", 4, 5, 15, Blast2028SecondHalf),
        Lan(2028, "starseries-22", "StarLadder StarSeries Season 22", 5, 21, "", "", 0,
            "https://www.starladder.com/en/news/starladder-s-starseries-2028-announced-full-roadmap"),
        Major(2028, "major-1", "Major #1 2028", 6, 18, "", "", MajorWindows2028,
            "IEM Cologne", "World Strike Major"),
        Announced(2028, "ESL", 4, 8, 13, Esl2028),
        Announced(2028, "BLAST", 5, 8, 28, Blast2028SecondHalf),
        Announced(2028, "FISSURE", 3, 8, 28, "https://fissure.pro/news/fissure-playground-4-cs"),
        Announced(2028, "PGL", 5, 9, 11, Pgl2028, 1_000_000),
        Announced(2028, "BLAST", 6, 9, 18, Blast2028SecondHalf),
        Announced(2028, "ESL", 5, 10, 1, Esl2028Revision),
        Announced(2028, "PGL", 6, 10, 16, Pgl2028, 1_000_000),
        Announced(2028, "FISSURE", 4, 10, 22, Fissure2028),
        Lan(2028, "iem-beijing", "IEM Beijing 2028", 10, 29, "China", "Beijing", 0,
            Esl + "2026/11/intel-extreme-masters-commits-to-beijing-for-three-consecutive-years/", "IEM Beijing", "Catalyst Championship"),
        Lan(2028, "perfect-world-lan", "Perfect World Event November 2028", 11, 12, "", "", 0,
            "https://www.hltv.org/events/9527/perfect-world-event-november-2028"),
        Major(2028, "major-2", "Major #2 2028", 12, 10, "", "", MajorWindows2028,
            "PGL Major Singapore", "Legacy Global Major")
    };

    private static readonly RealTournamentEdition[] Season2029 =
    {
        Announced(2029, "ESL", 1, 2, 4, Esl2029),
        Announced(2029, "ESL", 2, 3, 4, Esl2029),
        Announced(2029, "ESL", 3, 4, 1, Esl2029),
        Announced(2029, "ESL", 4, 5, 6, Esl2029),
        Announced(2029, "ESL", 5, 8, 5, Esl2029),
        Announced(2029, "ESL", 6, 9, 30, Esl2029),
        Announced(2029, "ESL", 7, 11, 4, Esl2029)
    };

    private static RealTournamentEdition Announced(int year, string organizer, int number, int month, int day,
        string source, int prizeFund = 0) =>
        Lan(year, $"{organizer.ToLowerInvariant()}-{number}", $"{organizer} Event #{number} {year}",
            month, day, "", "", prizeFund, source);
}
