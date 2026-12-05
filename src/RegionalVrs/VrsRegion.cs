using System.Globalization;

namespace DualRoster.RegionalVrs;

internal enum VrsRegion { Europe, Americas, Asia }

internal static class VrsRegions
{
    internal static readonly IReadOnlyList<VrsRegion> All = Array.AsReadOnly(Enum.GetValues<VrsRegion>());
    private static readonly IReadOnlyDictionary<string, VrsRegion> Countries = BuildCountries();

    internal static VrsRegion? ForLineup(IEnumerable<string?> citizenships)
    {
        var counts = new int[All.Count];
        foreach (var citizenship in citizenships)
            if (citizenship != null && Countries.TryGetValue(citizenship.Trim(), out var region)) counts[(int)region]++;
        var most = counts.Max();
        return most == 0 ? null : All[Array.IndexOf(counts, most)];
    }

    private static Dictionary<string, VrsRegion> BuildCountries()
    {
        // Regions derived from Valve's published ISO grouping. MENA joins Europe,
        // Oceania joins Asia and unassigned African citizenships do not vote.
        // https://github.com/ValveSoftware/counter-strike_regional_standings/blob/main/model/util/region.js
        var codes = new Dictionary<string, VrsRegion>(StringComparer.OrdinalIgnoreCase);
        AddCodes(codes, VrsRegion.Europe,
            "KZ AX AL AD AT BY BE BA BG HR CZ DK EE FO FI FR DE GI GR GG VA HU IS IE IM IT JE LV LI LT LU MK MT MD MC ME NL NO PL PT RO RU SM RS SK SI ES SJ SE CH TR UA GB XK DZ EG LY MA TN AM AZ BH CY GE IQ IL JO KW LB OM PS QA SA SY AE YE");
        AddCodes(codes, VrsRegion.Americas,
            "AI AG AW BS BB BZ BM BQ CA KY CR CU CW DM DO SV GL GD GP GT HT HN JM MQ MX MS NI PA PR BL KN LC MF PM VC SX TT TC US VG VI AR BO BR CL CO EC FK GF GY PY PE SR UY VE");
        AddCodes(codes, VrsRegion.Asia,
            "AF BD BT IO BN KH CN CX CC HK IN ID IR JP KP KR KG LA MO MY MV MN MM NP PK PH SG LK TW TJ TH TL TM UZ VN AS AU CK FJ PF GU KI MH FM NR NC NZ NU NF MP PW PG PN WS SB TK TO TV UM VU WF");

        var countries = new Dictionary<string, VrsRegion>(codes, StringComparer.OrdinalIgnoreCase);
        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            var info = new RegionInfo(culture.Name);
            if (codes.TryGetValue(info.TwoLetterISORegionName, out var region))
            {
                countries.TryAdd(info.EnglishName, region);
                countries.TryAdd(info.ThreeLetterISORegionName, region);
            }
        }

        countries["Czech Republic"] = codes["CZ"];
        countries["Kosovo"] = codes["XK"];
        countries["Macau"] = codes["MO"];
        countries["Moldova"] = codes["MD"];
        countries["Russia"] = codes["RU"];
        countries["Russian Federation"] = codes["RU"];
        countries["South Korea"] = codes["KR"];
        countries["Taiwan"] = codes["TW"];
        countries["Timor-Leste"] = codes["TL"];
        countries["Turkey"] = codes["TR"];
        countries["Türkiye"] = codes["TR"];
        countries["UAE"] = codes["AE"];
        countries["UK"] = codes["GB"];
        countries["USA"] = codes["US"];
        return countries;
    }

    private static void AddCodes(Dictionary<string, VrsRegion> countries, VrsRegion region, string codes)
    {
        foreach (var code in codes.Split(' ')) countries.Add(code, region);
    }
}
