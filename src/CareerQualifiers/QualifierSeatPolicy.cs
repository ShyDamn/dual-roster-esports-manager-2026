namespace DualRoster.CareerQualifiers;

internal sealed record QualifierCandidate(string Id, string SeatKey);
internal sealed record CupResult(string? Winner, string? RunnerUp);

internal static class QualifierSeatPolicy
{
    internal static string[] EarnedSeats(IReadOnlyList<CupResult> results, IReadOnlyDictionary<string, QualifierCandidate> candidates)
    {
        var occupied = new HashSet<string>(StringComparer.Ordinal);
        var selected = new List<string>();
        var repeats = new List<string>();
        foreach (var result in results)
        {
            if (result.Winner == null || !candidates.TryGetValue(result.Winner, out var winner)) continue;
            if (occupied.Add(winner.SeatKey))
                selected.Add(winner.Id);
            else if (result.RunnerUp != null)
                repeats.Add(result.RunnerUp);
        }
        AddSeats(repeats, candidates, int.MaxValue, occupied, selected);
        return selected.ToArray();
    }

    internal static string[] FinalField(int capacity, IEnumerable<string> earned, IEnumerable<string> ranked,
        IReadOnlyDictionary<string, QualifierCandidate> candidates)
    {
        var selected = new List<string>();
        AddSeats(earned.Concat(ranked), candidates, capacity, new(StringComparer.Ordinal), selected);
        return selected.ToArray();
    }

    private static void AddSeats(IEnumerable<string> priority, IReadOnlyDictionary<string, QualifierCandidate> candidates, int capacity,
        HashSet<string> occupied, List<string> selected)
    {
        foreach (var id in priority)
        {
            if (selected.Count >= capacity) break;
            if (candidates.TryGetValue(id, out var entry) && occupied.Add(entry.SeatKey)) selected.Add(id);
        }
    }
}
