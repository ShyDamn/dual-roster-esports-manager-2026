namespace DualRoster.CareerInvitations;

internal readonly record struct EventCommitment(DateTime Starts, DateTime Ends, int Prestige, bool Lan);

internal static class ParticipationPolicy
{
    internal static bool ShouldDecline(EventCommitment target, int standing,
        IReadOnlyList<EventCommitment> booked, IReadOnlyList<EventCommitment> potentialMajorEvents)
    {
        if (booked.Any(eventSlot => eventSlot.Starts <= target.Ends && target.Starts <= eventSlot.Ends)) return true;
        if (!target.Lan || target.Prestige >= 4 || standing is < 1 or > 32) return false;

        var previous = booked.Where(eventSlot => eventSlot.Lan && eventSlot.Ends < target.Starts &&
            eventSlot.Ends >= target.Starts.AddDays(-21)).ToArray();
        if (previous.Length == 0) return false;

        var betterAhead = booked.Concat(potentialMajorEvents).Any(eventSlot => eventSlot.Lan &&
            eventSlot.Prestige > target.Prestige && eventSlot.Starts > target.Ends &&
            eventSlot.Starts <= target.Ends.AddDays(9));
        var littleRest = previous.Any(eventSlot => eventSlot.Ends >= target.Starts.AddDays(-4));
        return betterAhead && (littleRest || previous.Length >= 2);
    }
}
