namespace DualRoster.CoreBuyout;

internal sealed record BuyoutCandidate(string Id, int Fee);

internal static class CoreBuyoutSelection
{
    internal const int MinimumCore = 3;

    internal static string[] Recommended(IReadOnlyList<BuyoutCandidate> available,
        IReadOnlyList<IReadOnlyList<string>> cores)
    {
        var candidates = available.DistinctBy(player => player.Id, StringComparer.Ordinal)
            .OrderBy(player => player.Fee).ThenBy(player => player.Id, StringComparer.Ordinal).ToArray();
        return cores.Select(core => candidates.Where(player => core.Contains(player.Id, StringComparer.Ordinal))
                .Take(MinimumCore).ToArray())
            .Where(group => group.Length == MinimumCore)
            .OrderBy(group => group.Sum(player => (long)player.Fee))
            .FirstOrDefault()?.Select(player => player.Id).ToArray() ?? Array.Empty<string>();
    }

    internal static int Retained(IEnumerable<string> selected, IReadOnlyList<IReadOnlyList<string>> cores)
    {
        var ids = selected.ToHashSet(StringComparer.Ordinal);
        return cores.Count == 0 ? 0 : cores.Max(core => core.Distinct(StringComparer.Ordinal).Count(ids.Contains));
    }
}
