namespace DualRoster.CareerMobility;

internal sealed class CountryMobilityPolicy
{
    internal const string DefaultRestrictions = "Ukraine > Russia; Cyprus > Turkey";
    private readonly HashSet<(string Nationality, string ClubCountry)> _restrictions = new();

    private CountryMobilityPolicy() { }

    internal static CountryMobilityPolicy Parse(string? setting)
    {
        var policy = new CountryMobilityPolicy();
        if (string.IsNullOrWhiteSpace(setting)) return policy;
        foreach (var line in setting.Split(';', StringSplitOptions.RemoveEmptyEntries))
            policy.AddRestriction(line.Split('>'));
        return policy;
    }

    internal bool Restricts(string? nationality, string? clubCountry) =>
        _restrictions.Contains((CountryKey(nationality), CountryKey(clubCountry)));

    private void AddRestriction(string[] pair)
    {
        if (pair.Length != 2) return;
        var nationality = CountryKey(pair[0]);
        var country = CountryKey(pair[1]);
        if (nationality.Length != 0 && country.Length != 0 && nationality != country)
            _restrictions.Add((nationality, country));
    }

    private static string CountryKey(string? value)
    {
        var key = value?.Trim().ToUpperInvariant() ?? "";
        return key switch
        {
            "UA" or "UKR" or "УКРАИНА" or "УКРАЇНА" => "UKRAINE",
            "RU" or "RUS" or "RUSSIAN FEDERATION" or "РОССИЯ" or "РОССИЙСКАЯ ФЕДЕРАЦИЯ" => "RUSSIA",
            "CY" or "CYP" or "REPUBLIC OF CYPRUS" or "КИПР" => "CYPRUS",
            "TR" or "TUR" or "TÜRKIYE" or "TÜRKİYE" or "TURKIYE" or "REPUBLIC OF TÜRKIYE" or "ТУРЦИЯ" => "TURKEY",
            _ => key
        };
    }
}
