#if DUALROSTER_TESTING
namespace DualRoster.NationalWorldCup;

internal static class NationalWorldCupNativeChecks
{
    internal static void Run()
    {
        var club = GlobalValues.DataTeam;
        FeatureChecks.Check(club != null, "national EWC validation has the player club");
        if (club == null) return;

        FeatureChecks.Check(NationalWorldCupPolicy.IsEligibleClub(club),
            "the current all-Polish Phantom lineup qualifies for its Polish home country");
        FeatureChecks.Check(!NationalClubRosterPolicy.CanAutoSelect(true, true, false, true),
            "an eligible player club still requires an explicit signup");

        var spirit = DataTeams.ERSTable().ToArray().FirstOrDefault(team => team != null &&
            team.Name.Contains("Spirit", StringComparison.OrdinalIgnoreCase) &&
            CountrySpellings.SameCountry(team.Country, "Serbia"));
        if (spirit?.MainSquad is { Count: 5 } spiritRoster && spiritRoster.ToArray().Any(id =>
                !CountrySpellings.SameCountry(DataPlayers.Get(id)?.Country ?? "", "Serbia")))
            FeatureChecks.Check(!NationalWorldCupPolicy.IsEligibleClub(spirit),
                "the Serbian-based Spirit club is excluded while any starter is non-Serbian");

        var today = GlobalValues.CurrentDate;
        var ewc = DataTournaments.GetByDateRange(today.AddDays(-14), today.AddYears(1), null).ToArray()
            .FirstOrDefault(NationalWorldCupPolicy.IsEwcTournament);
        FeatureChecks.Check(ewc != null, "the July 2028 career contains its Esports World Cup event");
        if (ewc == null) return;

        if (ewc.State is TournamentState.Upcoming or TournamentState.Registration)
        {
            FeatureChecks.Check(NationalWorldCupPolicy.RegistrationRestriction(ewc, club) == null,
                "eligible Phantom roster has no EWC country restriction");
            FeatureChecks.Check(NationalWorldCupPolicy.NativeParticipation(ewc, club, true) == false,
                "national EWC signup stays manual and does not auto-invite the player club");
        }

        foreach (var active in DataTournaments.GetByDateRange(today.AddDays(-14), today, null).ToArray()
                     .Where(NationalWorldCupPolicy.IsEwcTournament))
        {
            if (Rules.Registered(active, club))
                FeatureChecks.Check(NationalWorldCupPolicy.NativeParticipation(active, club, false) == true,
                    "an existing EWC participant remains eligible after the event begins");
        }

        Plugin.Logger.LogInfo("NATIONAL WORLD CUP NATIVE CHECKS PASSED");
    }
}
#endif
