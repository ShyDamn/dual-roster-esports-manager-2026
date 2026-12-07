using System.Text.Json.Serialization;

namespace DualRoster.CareerPeople;

internal readonly record struct VacationSeat(string Starter, long StartedAt, string? Reserve);

internal sealed class VacationLineup
{
    private const int TeamSize = 5;

    [JsonConstructor]
    public VacationLineup(string[] starters, VacationSeat[] away)
    {
        Starters = starters;
        Away = away;
    }

    public string[] Starters { get; }
    public VacationSeat[] Away { get; }

    internal bool IsValid() => Starters is { Length: > 0 and <= TeamSize } && Away is { Length: <= TeamSize } &&
        Starters.All(IsId) && Starters.Distinct(StringComparer.Ordinal).Count() == Starters.Length &&
        Away.All(seat => seat.StartedAt > 0 && Starters.Contains(seat.Starter, StringComparer.Ordinal) &&
            (seat.Reserve == null || IsId(seat.Reserve) && !Starters.Contains(seat.Reserve, StringComparer.Ordinal))) &&
        Away.Select(seat => seat.Starter).Distinct(StringComparer.Ordinal).Count() == Away.Length &&
        Order() is { } order && order.Distinct(StringComparer.Ordinal).Count() == order.Length;

    internal string[] Order() => Starters.Select(starter => Away
            .Where(seat => seat.Starter == starter).Select(seat => seat.Reserve).DefaultIfEmpty(starter).First())
        .OfType<string>().ToArray();

    internal static VacationLineup? Start(VacationLineup? previous, string[] before, string playerId,
        long startedAt, string? reserve)
    {
        if (!before.Contains(playerId, StringComparer.Ordinal) || startedAt <= 0)
            return null;

        var plan = previous != null && previous.Order().SequenceEqual(before, StringComparer.Ordinal)
            ? previous : new VacationLineup(before, Array.Empty<VacationSeat>());
        if (reserve != null && (plan.Starters.Contains(reserve, StringComparer.Ordinal) || before.Contains(reserve, StringComparer.Ordinal)))
            reserve = null;
        var temporary = plan.Away.FirstOrDefault(seat => seat.Reserve == playerId);
        var seat = string.IsNullOrEmpty(temporary.Starter)
            ? new VacationSeat(playerId, startedAt, reserve)
            : temporary with { Reserve = reserve };
        var result = new VacationLineup(plan.Starters, plan.Away.Where(other => other.Starter != seat.Starter).Append(seat).ToArray());
        return result.IsValid() ? result : null;
    }

    internal VacationLineup? End(string[] current, string playerId, long startedAt, bool returnStarter)
    {
        var seat = Away.FirstOrDefault(candidate => candidate.Starter == playerId && candidate.StartedAt == startedAt);
        if (string.IsNullOrEmpty(seat.Starter) || !Order().SequenceEqual(current, StringComparer.Ordinal))
            return null;
        var starters = returnStarter ? Starters : Starters.Select(starter => starter == playerId ? seat.Reserve : starter)
            .OfType<string>().ToArray();
        return new VacationLineup(starters, Away.Where(candidate => candidate.Starter != playerId).ToArray());
    }

    private static bool IsId(string? id) => id is { Length: > 0 and <= 256 } && !id.Any(char.IsControl);
}
