namespace DualRoster.MapRotation;

internal sealed record RotationPlan(DateTime Announced, int[] Before, int Outgoing, int Incoming)
{
    internal const int NoticeDays = 14;
    internal DateTime Effective => Announced.AddDays(NoticeDays);
    internal bool BookingOpen(DateTime date) => date.Date < Effective.AddDays(NoticeDays);
    internal int[] After => Before.Select(map => map == Outgoing ? Incoming : map).ToArray();
    internal bool IsEffective(DateTime date) => date.Date >= Effective;
    internal bool UsesPreviousPool(DateTime eventStart, DateTime matchDate) =>
        eventStart.Date < Effective && IsEffective(matchDate);

    internal static RotationPlan? TryCreate(DateTime date, IReadOnlyCollection<int> active,
        IReadOnlyCollection<int> supported, int outgoing, int incoming)
    {
        if (date.Year is < 2000 or >= 9998 || active.Count != 7 || active.Distinct().Count() != 7 ||
            active.Any(map => !supported.Contains(map)) || !active.Contains(outgoing) ||
            active.Contains(incoming) || !supported.Contains(incoming)) return null;
        return new RotationPlan(date.Date, active.ToArray(), outgoing, incoming);
    }
}

internal sealed record CampSession(DateTime Date, float MasteryAfter);

internal sealed record MapCamp(string Id, string TeamId, int Map, DateTime BookedOn, int Cost, CampSession[] Sessions)
{
    internal const int Duration = 7;
    internal DateTime Starts => BookedOn.AddDays(1);
    internal DateTime Ends => BookedOn.AddDays(Duration);
    internal bool Covers(DateTime date) => date.Date >= Starts && date.Date <= Ends;

    internal static MapCamp Book(string teamId, int map, DateTime date, int cost) =>
        new(Guid.NewGuid().ToString("N"), teamId, map, date.Date, cost, Array.Empty<CampSession>());

    internal CampSession? PlanSession(DateTime date, float mastery)
    {
        if (!Covers(date) || !float.IsFinite(mastery)) return null;
        var existing = Sessions.FirstOrDefault(session => session.Date == date.Date);
        return existing ?? new CampSession(date.Date, Math.Clamp(mastery + 1.25f, 0f, 100f));
    }

    internal MapCamp Record(CampSession session) =>
        Sessions.Any(item => item.Date == session.Date) ? this : this with { Sessions = Sessions.Append(session).ToArray() };
}
