namespace DualRoster.CareerMobility;

internal enum MobilityBarrier { None, Moderate, High, Refusal }

internal sealed class CountryMobilityPolicy
{
    internal const string DefaultRestrictions = "Ukraine > Russia; Cyprus > Turkey";
    internal const string DefaultModerate = "Belarus > Lithuania";
    internal const string DefaultHigh = "Russia > Poland";
    private readonly Dictionary<(string Nationality, string ClubCountry), MobilityBarrier> _barriers = new();

    private CountryMobilityPolicy() { }

    internal static CountryMobilityPolicy Parse(string? setting, string? moderate = null, string? high = null)
    {
        var policy = new CountryMobilityPolicy();
        policy.ReadPairs(moderate, MobilityBarrier.Moderate);
        policy.ReadPairs(high, MobilityBarrier.High);
        policy.ReadPairs(setting, MobilityBarrier.Refusal);
        return policy;
    }

    internal bool Restricts(string? nationality, string? clubCountry) =>
        Barrier(nationality, clubCountry) == MobilityBarrier.Refusal;

    internal MobilityBarrier Barrier(string? nationality, string? clubCountry) =>
        _barriers.GetValueOrDefault((CountryKey(nationality), CountryKey(clubCountry)));

    internal static int WagePremium(MobilityBarrier barrier) =>
        barrier switch { MobilityBarrier.Moderate => 10, MobilityBarrier.High => 25, _ => 0 };

    internal static int NegotiationWage(int current, MobilityBarrier barrier)
    {
        if (current <= 0) return current;
        var premium = WagePremium(barrier);
        return (int)Math.Min(int.MaxValue, ((long)current * (100 + premium) + 99) / 100);
    }

    private void ReadPairs(string? config, MobilityBarrier barrier)
    {
        if (string.IsNullOrWhiteSpace(config)) return;
        foreach (var line in config.Split(';', StringSplitOptions.RemoveEmptyEntries))
            AddPair(line.Split('>'), barrier);
    }

    private void AddPair(string[] pair, MobilityBarrier barrier)
    {
        if (pair.Length != 2) return;
        var nationality = CountryKey(pair[0]);
        var country = CountryKey(pair[1]);
        if (nationality.Length != 0 && country.Length != 0 && nationality != country)
            _barriers[(nationality, country)] = barrier;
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
            "BY" or "BLR" or "REPUBLIC OF BELARUS" or "БЕЛАРУСЬ" or "БЕЛОРУССИЯ" => "BELARUS",
            "LT" or "LTU" or "REPUBLIC OF LITHUANIA" or "ЛИТВА" => "LITHUANIA",
            "PL" or "POL" or "REPUBLIC OF POLAND" or "ПОЛЬША" => "POLAND",
            _ => key
        };
    }
}
