using BepInEx.Configuration;
using DualRoster.Shared;

namespace DualRoster.CareerMobility;

internal static class CareerMobilityRules
{
    private static volatile CountryMobilityPolicy _policy = CountryMobilityPolicy.Parse(
        CountryMobilityPolicy.DefaultRestrictions, CountryMobilityPolicy.DefaultModerate,
        CountryMobilityPolicy.DefaultHigh, CountryMobilityPolicy.DefaultSevere);

    internal static string Refusal => UiText.T(
        "Переход недоступен из-за текущих отношений между странами.",
        "This move is unavailable because of current relations between the countries.");

    internal static void Configure(ConfigFile file)
    {
        var restricted = file.Bind("Recruitment", "Country mobility restrictions", CountryMobilityPolicy.DefaultRestrictions,
            "Simulation preferences for new hires; they do not imply every person shares them. Use directional nationality > club country pairs separated by semicolons. Empty disables the restrictions.");
        var moderate = file.Bind("Recruitment", "Moderate relocation barriers", CountryMobilityPolicy.DefaultModerate,
            "Directional hiring pairs with a 10% higher salary benchmark in negotiations. Separate multiple pairs with semicolons.");
        var high = file.Bind("Recruitment", "High relocation barriers", CountryMobilityPolicy.DefaultHigh,
            "Directional hiring pairs with a 25% higher salary benchmark in negotiations. Separate multiple pairs with semicolons.");
        var severe = file.Bind("Recruitment", "Severe relocation barriers", CountryMobilityPolicy.DefaultSevere,
            "Directional hiring pairs with a 40% higher salary benchmark in negotiations. This simulates demanding relocation and limited work or visa routes. It does not block the hire. Separate multiple pairs with semicolons.");
        var migrated = MigrateDefault(restricted, CountryMobilityPolicy.LegacyDefaultRestrictions,
            CountryMobilityPolicy.DefaultRestrictions);
        migrated |= MigrateDefault(moderate, CountryMobilityPolicy.LegacyDefaultModerate,
            CountryMobilityPolicy.DefaultModerate);
        migrated |= MigrateDefault(high, CountryMobilityPolicy.LegacyDefaultHigh, CountryMobilityPolicy.DefaultHigh);
        if (migrated) file.Save();
        void Reload() => _policy = CountryMobilityPolicy.Parse(restricted.Value, moderate.Value, high.Value, severe.Value);
        Reload();
        restricted.SettingChanged += (_, _) => Reload();
        moderate.SettingChanged += (_, _) => Reload();
        high.SettingChanged += (_, _) => Reload();
        severe.SettingChanged += (_, _) => Reload();
    }

    private static bool MigrateDefault(ConfigEntry<string> entry, string legacyDefault, string currentDefault)
    {
        var migrated = CountryMobilityPolicy.MigrateLegacyDefault(entry.Value, legacyDefault, currentDefault);
        if (string.Equals(entry.Value, migrated, StringComparison.Ordinal)) return false;
        entry.Value = migrated;
        return true;
    }

    internal static bool RefusesMove(DataUser? candidate, DataTeam? destination) =>
        BarrierForMove(candidate, destination) == MobilityBarrier.Refusal;

    private static MobilityBarrier BarrierForMove(DataUser? candidate, DataTeam? destination)
    {
        if (candidate == null || destination == null || candidate.TeamId == destination.Id) return MobilityBarrier.None;
        var club = Organization(destination);
        var barrier = _policy.Barrier(candidate.Country, club.Country);
        if (barrier == MobilityBarrier.None || string.IsNullOrEmpty(candidate.TeamId)) return barrier;
        var source = DataTeams.Get(candidate.TeamId);
        return source == null || Organization(source).Id != club.Id ? barrier : MobilityBarrier.None;
    }

    internal static bool RefusesOffer(ContractOffer? offer) =>
        BarrierForOffer(offer) == MobilityBarrier.Refusal;

    internal static MobilityBarrier BarrierForOffer(ContractOffer? offer)
    {
        if (offer == null || string.IsNullOrEmpty(offer.TeamInput)) return MobilityBarrier.None;
        var barrier = BarrierForMove(offer.User, DataTeams.Get(offer.TeamInput));
        return barrier != MobilityBarrier.None && !offer.IsAlreadySigned() &&
            DataOffers.ContractTransfers?.ToArray().Any(booked => booked.Id == offer.Id) != true
            ? barrier : MobilityBarrier.None;
    }

    private static DataTeam Organization(DataTeam team) =>
        team.IsAcademy && !string.IsNullOrEmpty(team.OriginTeamId)
            ? DataTeams.Get(team.OriginTeamId) ?? team
            : team;
}
