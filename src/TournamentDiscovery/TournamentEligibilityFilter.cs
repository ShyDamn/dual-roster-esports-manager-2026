namespace DualRoster.TournamentDiscovery;

internal enum TournamentEligibilityFilter
{
    All,
    MainAvailable,
    AcademyAvailable,
    EitherRosterAvailable,
    NoRosterAvailable,
    EnteredOrParticipating
}

internal static class TournamentEligibilityFilterPolicy
{
    internal static bool Matches(TournamentEligibilityFilter filter, bool registrationOpen,
        bool mainAvailable, bool academyAvailable, bool hasEntry)
    {
        var eitherRosterAvailable = mainAvailable || academyAvailable;
        return filter switch
        {
            TournamentEligibilityFilter.All => true,
            TournamentEligibilityFilter.MainAvailable => mainAvailable,
            TournamentEligibilityFilter.AcademyAvailable => academyAvailable,
            TournamentEligibilityFilter.EitherRosterAvailable => eitherRosterAvailable,
            TournamentEligibilityFilter.NoRosterAvailable => registrationOpen && !eitherRosterAvailable && !hasEntry,
            TournamentEligibilityFilter.EnteredOrParticipating => hasEntry,
            _ => true
        };
    }
}
