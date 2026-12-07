namespace DualRoster.CareerInvitations;

internal readonly record struct EventCommitment(DateTime Starts, DateTime Ends, int Prestige, bool Lan);

internal static class ParticipationPolicy
{
    internal const int TierOneWorldInviteCutoff = 24;
    internal const int TierTwoInviteCutoff = 12;

    internal static bool CanTakeDirectInvite(int prestige, int standing) =>
        prestige != 2 || !RanksIn(standing, TierTwoInviteCutoff);

    internal static bool ShouldEnterChallengerCup(int standing) => !RanksIn(standing, 24);

    private static bool RanksIn(int standing, int positions) => standing > 0 && standing <= positions;

    internal static bool ShouldDecline(EventCommitment target, int standing,
        IReadOnlyList<EventCommitment> booked, IReadOnlyList<EventCommitment> potentialHigherEvents)
    {
        if (booked.Any(eventSlot => eventSlot.Starts <= target.Ends && target.Starts <= eventSlot.Ends)) return true;
        if (target.Prestige < 3 && RanksIn(standing, TierOneWorldInviteCutoff) && potentialHigherEvents.Any(eventSlot =>
                eventSlot.Lan && eventSlot.Prestige > target.Prestige && eventSlot.Starts <= target.Ends &&
                target.Starts <= eventSlot.Ends)) return true;
        if (!target.Lan || target.Prestige >= 4 || standing is < 1 or > 32) return false;

        var previous = booked.Where(eventSlot => eventSlot.Lan && eventSlot.Ends < target.Starts &&
            eventSlot.Ends >= target.Starts.AddDays(-21)).ToArray();
        if (previous.Length == 0) return false;

        var betterAhead = booked.Concat(potentialHigherEvents).Any(eventSlot => eventSlot.Lan &&
            eventSlot.Prestige > target.Prestige && eventSlot.Starts > target.Ends &&
            eventSlot.Starts <= target.Ends.AddDays(9));
        var littleRest = previous.Any(eventSlot => eventSlot.Ends >= target.Starts.AddDays(-4));
        return betterAhead && (littleRest || previous.Length >= 2);
    }
}
