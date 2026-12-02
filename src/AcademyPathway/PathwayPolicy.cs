namespace DualRoster.AcademyPathway;

internal enum TrialState { InProgress, Ready, Unavailable }

internal sealed record AcademyTrial(string PlayerId, DateTime Starts, float InitialRating)
{
    internal DateTime Ends => Starts.Date.AddDays(14);

    internal TrialState State(DateTime date, bool stillAvailable)
    {
        if (!stillAvailable) return TrialState.Unavailable;
        return date.Date >= Ends ? TrialState.Ready : TrialState.InProgress;
    }
}

internal sealed record AcademyListing(string Id, string TeamId, string[] Players, string CoachId, int Price, DateTime ListedOn)
{
    internal DateTime RespondOn => ListedOn.Date.AddDays(7);
    internal DateTime ExpiresOn => ListedOn.Date.AddDays(21);
    internal bool CanReceiveOffers(DateTime date) => date.Date >= RespondOn && date.Date <= ExpiresOn;

    internal bool HasIdenticalMembers(IEnumerable<string> playerIds, string coachId) =>
        CoachId == coachId && playerIds.OrderBy(x => x, StringComparer.Ordinal)
            .SequenceEqual(Players.OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal);

    internal bool IsValid => Guid.TryParseExact(Id, "N", out _) && !string.IsNullOrWhiteSpace(TeamId) &&
        Players?.Length == 5 && Players.Distinct(StringComparer.Ordinal).Count() == Players.Length &&
        Players.All(x => !string.IsNullOrWhiteSpace(x)) && !string.IsNullOrWhiteSpace(CoachId) &&
        Price > 0 && ListedOn.Year is >= 2000 and < 9999;
}

internal static class PathwayPolicy
{
    internal static bool CanApply(int age, bool retired, bool freeAgent, bool pendingDeal) =>
        age is >= 16 and <= 20 && !retired && freeAgent && !pendingDeal;
}
