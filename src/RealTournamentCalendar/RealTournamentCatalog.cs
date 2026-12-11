using DualRoster.CareerQualifiers;
using DualRoster.TournamentFormats;

namespace DualRoster.RealTournamentCalendar;

internal sealed record RealTournamentEdition(string Key, string Name, TournamentType Tier, DateTime? FinalDay,
    string Country, string City, int PrizeFund, string Source, string[] Aliases, bool IsLan = true)
{
    internal PublishedInvitationPlaces? PublishedPlaces { get; init; }
}

internal sealed record PublishedInvitationPlaces(int Direct, int Qualifier, string Source);

/// <summary>Announced club editions and the modeled biennial Nations Cup calendar.</summary>
internal static partial class RealTournamentCatalog
{
    private const string Blast = "https://blast.tv/cs/tournaments/";
    private const string Pgl = "https://www.pglesports.com/cs2/";
    private const string Esl = "https://pro.eslgaming.com/tour/";
    private const string Esl2026Dates = "https://eslfaceitgroup.com/press/esl-faceit-group-announces-brazil-usa--china-as-2026-intel-extreme-masters-destinations/";

    internal static IReadOnlyList<RealTournamentEdition> ForYear(int year)
    {
        var clubEvents = ClubEvents(year);
        if (year < 2027 || (year - 2027) % 2 != 0) return clubEvents;
        var november = new DateTime(year, 11, 21);
        var final = november.AddDays((7 - (int)november.DayOfWeek) % 7);
        var nationsCup = new RealTournamentEdition($"dr-calendar-{year}-enc-riyadh", $"Esports Nations Cup {year}",
            TournamentType.T1, final, "Saudi Arabia", "Riyadh", 1_320_000,
            "https://esportsnationscup.com/en/news/road-to-enc-2027", Array.Empty<string>());
        return clubEvents.Append(nationsCup).ToArray();
    }

    internal static IReadOnlyList<RealTournamentEdition> ForScheduleYear(int year) => year >= 2026
        ? ForYear(year).Append(EditionFormat.RegionalEdition(year)).ToArray()
        : ForYear(year);

    internal static bool IsNationsCupEdition(RealTournamentEdition edition) =>
        edition.Key.Contains("-enc-", StringComparison.Ordinal);

    private static IReadOnlyList<RealTournamentEdition> ClubEvents(int year) => year switch
    {
        2026 => Season2026WithQualifiers,
        2027 => Season2027,
        2028 => Season2028,
        2029 => Season2029,
        _ => Array.Empty<RealTournamentEdition>()
    };

    internal static PublishedInvitationPlaces? PublishedPlaces(DataTournament tournament) => ForYear(tournament.DateEnd.Year)
        .FirstOrDefault(edition => edition.PublishedPlaces != null &&
            (edition.Key == tournament.Id || edition.Key == tournament.CupId ||
             StringComparer.OrdinalIgnoreCase.Equals(edition.Name, tournament.Name)))?.PublishedPlaces;

    private static readonly RealTournamentEdition[] Season2026 =
    {
        Lan(2026, "blast-bounty-1", "BLAST Premier Bounty S1 2026", 1, 25, "Malta", "", 1_150_000,
            Blast + "bounty-2026-season-1"),
        Lan(2026, "iem-krakow", "IEM Kraków 2026", 2, 8, "Poland", "Kraków", 1_250_000,
            "https://eslfaceitgroup.com/press/a-new-chapter-of-intel-extreme-masters-begins-as-elite-competition-arrives-in-krakow-poland/",
            "IEM Katowice", "Nova Pro League"),
        Lan(2026, "pgl-cluj", "PGL Cluj-Napoca 2026", 2, 22, "Romania", "Cluj-Napoca", 1_250_000,
            Pgl + "pgl-cluj-napoca-2026/"),
        Lan(2026, "epl-23", "ESL Pro League Season 23", 3, 15, "Sweden", "Stockholm", 1_000_000,
            "https://pro.eslgaming.com/csgo/proleague/season23/", "ESL Pro League", "Prime Strike League"),
        Lan(2026, "blast-rotterdam", "BLAST Premier Open Rotterdam 2026", 3, 29, "Netherlands", "Rotterdam", 1_100_000,
            Blast + "open-2026-season-1", "Blast Open Spring", "Nexus Masters"),
        Lan(2026, "pgl-bucharest", "PGL Bucharest 2026", 4, 11, "Romania", "Bucharest", 1_250_000,
            Pgl + "pgl-bucharest-2026/", "PGL Bucharest", "Zenith Championship Series"),
        Lan(2026, "iem-rio", "IEM Rio 2026", 4, 19, "Brazil", "Rio de Janeiro", 1_000_000,
            Esl + "pt/2025/12/intel-extreme-masters-rio-2026-location-unveil/", "IEM Rio", "Hyperion Series"),
        Lan(2026, "blast-rivals-fort-worth", "BLAST Premier Rivals Fort Worth 2026", 5, 3, "United States", "Fort Worth", 1_000_000,
            Blast + "rivals-2026-season-1", "BLAST Rivals", "Ascendancy League"),
        Lan(2026, "pgl-astana", "PGL Astana 2026", 5, 17, "Kazakhstan", "Astana", 1_600_000,
            Pgl + "pgl-astana-2026/"),
        Lan(2026, "iem-atlanta", "IEM Atlanta 2026", 5, 17, "United States", "Atlanta", 1_000_000,
            Esl2026Dates, "IEM Atlanta", "Vanguard Elite"),
        Major(2026, "major-cologne", "IEM Cologne Major 2026", 6, 21, "Germany", "Cologne",
            Esl + "2025/08/iem-cologne-major-announcement/", "IEM Cologne", "World Strike Major"),
        Lan(2026, "blast-bounty-2", "BLAST Premier Bounty S2 2026", 8, 2, "Malta", "", 1_150_000,
            Blast + "bounty-2026-season-2"),
        Lan(2026, "ewc-paris", "Esports World Cup 2026", 8, 23, "France", "Paris", 2_000_000,
            "https://ewc-web.prod.esf-systems.com/en/competitions/2026/cs2", "Esports World Cup", "Dominion Pro Circuit"),
        Lan(2026, "blast-porto", "BLAST Premier Open Porto 2026", 9, 6, "Portugal", "Porto", 1_100_000,
            Blast + "open-2026-season-2", "BLAST Open Fall", "Apex Masters"),
        Lan(2026, "fissure-suzhou", "FISSURE Playground 3 2026", 9, 13, "China", "Suzhou", 1_250_000,
            "https://fissure.pro/news/fissure-playground-3-cs-starts-on-september-8th-in-suzhou", "Fissure Playground"),
        Lan(2026, "starseries-20", "StarLadder StarSeries Season 20", 9, 20, "Spain", "Barcelona", 500_000,
            "https://www.starladder.com/en/news/team-vitality-wins-starladder-starseries-season-20-as-grand-final-peaks-at-over-318-000-viewers"),
        Lan(2026, "epl-24", "ESL Pro League Season 24", 10, 11, "Poland", "Katowice", 1_000_000,
            "https://pro.eslgaming.com/csgo/proleague/2026/09/esl-pro-league-returns-to-the-big-stage-as-competition-kicks-off-in-katowice/"),
        Lan(2026, "thunderpick-malta", "Thunderpick World Championship 2026", 10, 18, "Malta", "Attard", 1_000_000,
            "https://www.prnewswire.com/news-releases/thunderpick-world-championship-2026-reveals-eight-team-field-for-1-million-malta-finals-302880731.html",
            "Thunderpick World Championship"),
        Lan(2026, "pgl-masters-bucharest", "PGL Masters Bucharest 2026", 10, 31, "Romania", "Bucharest", 1_250_000,
            Pgl + "pgl-masters-bucharest-2026/"),
        Lan(2026, "iem-beijing", "IEM Beijing 2026", 11, 8, "China", "Beijing", 1_250_000,
            Esl + "2026/11/intel-extreme-masters-commits-to-beijing-for-three-consecutive-years/", "IEM Beijing", "Catalyst Championship"),
        Lan(2026, "blast-rivals-hong-kong", "BLAST Premier Rivals Hong Kong 2026", 11, 15, "Hong Kong", "Hong Kong", 1_000_000,
            "https://blast.tv/cs/news/blast-rivals-hk-26-teams"),
        Major(2026, "major-singapore", "PGL Major Singapore 2026", 12, 13, "Singapore", "Singapore",
            Pgl + "pgl-major-singapore-2026/", "PGL Major Singapore", "Legacy Global Major")
    };

    private static readonly RealTournamentEdition[] Season2026WithQualifiers = Season2026
        .Concat(EclSeason52.EuropeCups.Append(EclSeason52.EuropeFinals).Select(edition => new RealTournamentEdition(
            edition.Key, edition.Name, TournamentType.T2, edition.FinalDay, "", "", edition.PrizeFund,
            edition.Source, Array.Empty<string>(), IsLan: false)))
        .Concat(AtlantaQualifierFormat.Editions)
        .ToArray();

    private static readonly RealTournamentEdition[] Season2027 =
    {
        Lan(2027, "blast-bounty-1", "BLAST Premier Bounty S1 2027", 1, 24, "Malta", "", 1_250_000,
            Blast + "blast-premier-event-1-2027"),
        Lan(2027, "pgl-bucharest", "PGL Bucharest 2027", 1, 24, "Romania", "Bucharest", 1_000_000,
            "https://news.pglesports.com/news/1791296246337-pgl-bucharest-2027-invited-teams-revealed-european-open-qualifiers-are-now-open",
            "PGL Bucharest", "Zenith Championship Series"),
        Lan(2027, "iem-krakow", "IEM Kraków 2027", 2, 7, "Poland", "Kraków", 0,
            Esl + "cs/krakow/", "IEM Katowice", "Nova Pro League"),
        Lan(2027, "pgl-cluj", "PGL Cluj-Napoca 2027", 2, 21, "Romania", "Cluj-Napoca", 0,
            "https://news.pglesports.com/news/1794488573936"),
        Lan(2027, "epl-25", EclSeason52.ProLeagueName, 3, 14, "Saudi Arabia", "", 0,
            Esl + "2026/05/esl-pro-league-season-25-additional-information/", "ESL Pro League", "Prime Strike League"),
        Lan(2027, "blast-open-singapore", "BLAST Premier Open Singapore 2027", 3, 28, "Singapore", "Singapore", 1_250_000,
            "https://www.prnewswire.com/apac/news-releases/blast-premier-open-set-to-take-place-in-singapore-in-march-2027-302745541.html",
            "Blast Open Spring", "Nexus Masters") with
            { PublishedPlaces = new(12, 4, "https://assets.blast.tv/rulebook/BLAST_Premier_Handbook_2027.pdf#page=58") },
        Lan(2027, "pgl-lodz", "PGL Łódź 2027", 3, 28, "Poland", "Łódź", 1_000_000,
            Pgl + "pgl-lodz-2027/") with { PublishedPlaces = new(14, 2, Pgl + "pgl-lodz-2027/") },
        Lan(2027, "iem-usa", "IEM USA 2027", 4, 11, "United States", "", 0,
            Esl + "details/iem-usa-2027/", "IEM Atlanta", "Vanguard Elite"),
        Lan(2027, "iem-brazil", "IEM Brazil 2027", 5, 9, "Brazil", "", 0,
            Esl + "details/iem-brazil-2027/", "IEM Rio", "Hyperion Series"),
        Lan(2027, "blast-open-ulaanbaatar", "BLAST Premier Open Ulaanbaatar 2027", 5, 23, "Mongolia", "Ulaanbaatar", 1_250_000,
            "https://dev.blast.tv/cs/news/blast-open-2027-travels-to-mongolia"),
        Major(2027, "major-buenos-aires", "FiReMAJOR Buenos Aires 2027", 6, 20, "Argentina", "Buenos Aires",
            "https://www.hltv.org/news/43664/official-firemajor-buenos-aires-2027-announced", "IEM Cologne", "World Strike Major"),
        Lan(2027, "ewc-riyadh", "Esports World Cup 2027", 8, 1, "Saudi Arabia", "Riyadh", 2_000_000,
            "https://ewc-web.prod.esf-systems.com/en/competitions/2027/cs2", "Esports World Cup", "Dominion Pro Circuit"),
        Lan(2027, "iem-cologne", "IEM Cologne 2027", 8, 15, "Germany", "Cologne", 0,
            Esl + "2026/10/iem-cologne-2027-additional-information/"),
        Lan(2027, "blast-open-usa", "BLAST Premier Open 3 2027", 9, 12, "United States", "", 1_250_000,
            "https://blast.tv/blast-premier-open-3-2027-announcement", "BLAST Open Fall", "Apex Masters"),
        Lan(2027, "epl-26", "ESL Pro League Season 26", 10, 3, "", "", 0,
            Esl + "2026/11/esl-pro-league-season-26-additional-information/"),
        Lan(2027, "blast-rio", "BLAST Premier Event 5 2027", 10, 17, "Brazil", "Rio de Janeiro", 1_250_000,
            Blast + "blast-premier-event-5-2027"),
        Lan(2027, "starseries-21", "StarLadder StarSeries Season 21", 10, 24, "", "", 0,
            "https://www.starladder.com/en/news/starseries-21-officially-announced-for-2027"),
        Lan(2027, "iem-beijing", "IEM Beijing 2027", 11, 7, "China", "Beijing", 0,
            Esl + "cs/", "IEM Beijing", "Catalyst Championship"),
        Lan(2027, "blast-rivals-hong-kong", "BLAST Premier Rivals Hong Kong 2027", 11, 14, "Hong Kong", "Hong Kong", 1_250_000,
            "https://blast.tv/cs/news/blast-returns-to-hong-kong-in-2027", "BLAST Rivals", "Ascendancy League"),
        Major(2027, "major-shanghai", "Perfect World Shanghai Major 2027", 12, 12, "China", "Shanghai",
            "https://www.csgo.com.cn/article/details/20260915/225917.html", "PGL Major Singapore", "Legacy Global Major")
    };

    private static RealTournamentEdition Lan(int year, string key, string name, int month, int day, string country,
        string city, int prizeFund, string source, params string[] aliases) =>
        Lan(year, key, name, month, day, country, city, prizeFund, source, TournamentType.T1, aliases);

    private static RealTournamentEdition Lan(int year, string key, string name, int month, int day, string country,
        string city, int prizeFund, string source, TournamentType tier, params string[] aliases) =>
        new($"dr-calendar-{year}-{key}", name, tier, new DateTime(year, month, day), country, city, prizeFund, source, aliases);

    private static RealTournamentEdition Major(int year, string key, string name, int month, int day, string country,
        string city, string source, params string[] aliases) =>
        Lan(year, key, name, month, day, country, city, 0, source, TournamentType.Major, aliases);
}
