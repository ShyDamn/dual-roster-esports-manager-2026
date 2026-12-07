using BepInEx.Configuration;
using DualRoster.Shared;

namespace DualRoster.CareerMobility;

internal static class CareerMobilityRules
{
    private static volatile CountryMobilityPolicy _policy = CountryMobilityPolicy.Parse(CountryMobilityPolicy.DefaultRestrictions);

    internal static string Refusal => UiText.T(
        "Переход недоступен из-за текущих отношений между странами.",
        "This move is unavailable because of current relations between the countries.");

    internal static void Configure(ConfigFile file)
    {
        var setting = file.Bind("Recruitment", "Country mobility restrictions", CountryMobilityPolicy.DefaultRestrictions,
            "Career rules for new hires. Use directional nationality > club country pairs separated by semicolons. Empty disables the restrictions.");
        _policy = CountryMobilityPolicy.Parse(setting.Value);
        setting.SettingChanged += (_, _) => _policy = CountryMobilityPolicy.Parse(setting.Value);
    }

    internal static bool RefusesMove(DataUser? candidate, DataTeam? destination)
    {
        if (candidate == null || destination == null || candidate.TeamId == destination.Id) return false;
        var club = Organization(destination);
        if (!_policy.Restricts(candidate.Country, club.Country)) return false;
        if (string.IsNullOrEmpty(candidate.TeamId)) return true;
        var source = DataTeams.Get(candidate.TeamId);
        return source == null || Organization(source).Id != club.Id;
    }

    internal static bool RefusesOffer(ContractOffer? offer) =>
        offer != null && !string.IsNullOrEmpty(offer.TeamInput) &&
        RefusesMove(offer.User, DataTeams.Get(offer.TeamInput)) && !offer.IsAlreadySigned() &&
        DataOffers.ContractTransfers?.ToArray().Any(booked => booked.Id == offer.Id) != true;

    private static DataTeam Organization(DataTeam team) =>
        team.IsAcademy && !string.IsNullOrEmpty(team.OriginTeamId)
            ? DataTeams.Get(team.OriginTeamId) ?? team
            : team;
}
