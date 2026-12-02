using System.Globalization;
using System.Text;

namespace DualRoster.Development;

/// <summary>A read-only observation copied from the game's native player model.</summary>
public sealed record PlayerObservation(
    string Id,
    string Name,
    string TeamId,
    int Age,
    float Rating,
    float Potential,
    int PrRating,
    bool Retired);

public sealed record ProgressPoint(DateTime Date, int Age, float Rating, float Potential, int PrRating);

public sealed record CohortObservation(
    DateTime Date,
    int ActivePlayers,
    int Under18,
    int Age18To20,
    int Age21To24,
    int Age25To29,
    int Age30Plus,
    double AverageAge,
    double AverageRating,
    double AveragePotentialUnder21,
    int NewIdsSinceLastSample,
    int NewUnder21IdsSinceLastSample,
    int RetirementTransitionsSinceLastSample,
    int NetPopulationChangeSinceLastSample);

/// <summary>Tracks world age distribution and player-ID turnover without mutating the world.</summary>
public sealed class WorldCohortDiagnostic
{
    private readonly Dictionary<string, PlayerObservation> _previousPlayers = new(StringComparer.Ordinal);
    private readonly List<CohortObservation> _observations = new();

    public IReadOnlyList<CohortObservation> Observations => _observations;

    public void Reset()
    {
        _previousPlayers.Clear();
        _observations.Clear();
    }

    public CohortObservation Observe(DateTime date, IEnumerable<PlayerObservation> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var players = source.Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Id))
            .GroupBy(p => p.Id, StringComparer.Ordinal).Select(group => group.Last()).ToArray();
        var current = players.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var active = players.Where(p => !p.Retired && p.Age >= 0).ToArray();
        var addedPlayers = _observations.Count == 0 ? Array.Empty<PlayerObservation>() : current.Values
            .Where(player => !_previousPlayers.ContainsKey(player.Id)).ToArray();
        var retired = current.Values.Count(player => player.Retired && _previousPlayers.TryGetValue(player.Id, out var prior) && !prior.Retired);
        var priorActive = _previousPlayers.Values.Count(player => !player.Retired && player.Age >= 0);
        var observation = new CohortObservation(
            date,
            active.Length,
            active.Count(p => p.Age < 18),
            active.Count(p => p.Age is >= 18 and <= 20),
            active.Count(p => p.Age is >= 21 and <= 24),
            active.Count(p => p.Age is >= 25 and <= 29),
            active.Count(p => p.Age >= 30),
            active.Length == 0 ? 0 : active.Average(p => p.Age),
            active.Length == 0 ? 0 : active.Average(p => p.Rating),
            active.Count(p => p.Age <= 20) == 0 ? 0 : active.Where(p => p.Age <= 20).Average(p => p.Potential),
            addedPlayers.Length,
            addedPlayers.Count(p => p.Age >= 0 && p.Age <= 20),
            retired,
            _observations.Count == 0 ? 0 : active.Length - priorActive);

        _previousPlayers.Clear();
        foreach (var pair in current) _previousPlayers.Add(pair.Key, pair.Value);
        if (_observations.Count > 0 && _observations[^1].Date.Date == date.Date)
            _observations[^1] = observation;
        else
            _observations.Add(observation);
        return observation;
    }

    public string ToCsv()
    {
        var csv = new StringBuilder("date,active,u18,age18_20,age21_24,age25_29,age30_plus,average_age,average_rating,average_potential_u21,new_ids,new_u21_ids,retirement_transitions,net_population_change\n");
        foreach (var item in _observations)
            csv.Append(item.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(',')
                .Append(item.ActivePlayers).Append(',').Append(item.Under18).Append(',').Append(item.Age18To20).Append(',')
                .Append(item.Age21To24).Append(',').Append(item.Age25To29).Append(',').Append(item.Age30Plus).Append(',')
                .Append(item.AverageAge.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                .Append(item.AverageRating.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                .Append(item.AveragePotentialUnder21.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                .Append(item.NewIdsSinceLastSample).Append(',').Append(item.NewUnder21IdsSinceLastSample).Append(',')
                .Append(item.RetirementTransitionsSinceLastSample).Append(',')
                .Append(item.NetPopulationChangeSinceLastSample).AppendLine();
        return csv.ToString();
    }
}

public sealed record ProspectReportRow(
    string Id,
    string Name,
    string TeamId,
    bool IsMainRoster,
    bool IsAcademyRoster,
    int Age,
    float Rating,
    float Potential,
    int PrRating,
    float? ChangeOverSixMonths,
    int MonthsObserved);

public sealed record ScoutingReportData(
    DateTime Date,
    int ActivePlayers,
    int Under21,
    double Under21Share,
    int MainTeamProspects,
    int AcademyProspects,
    IReadOnlyList<(string Label, int Count)> Cohorts,
    IReadOnlyList<ProspectReportRow> Prospects);

public static class DevelopmentReportBuilder
{
    public static ScoutingReportData Build(DateTime date, IEnumerable<PlayerObservation> source,
        IReadOnlyDictionary<string, IReadOnlyList<ProgressPoint>>? progress = null, int take = 15,
        string? mainTeamId = null, string? academyTeamId = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var players = source.Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Id))
            .GroupBy(p => p.Id, StringComparer.Ordinal).Select(group => group.Last()).ToArray();
        var active = players.Where(p => !p.Retired && p.Age >= 0).ToArray();
        var prospects = active.Where(p => p.Age <= 23)
            .Select(p => BuildRow(p, progress, mainTeamId, academyTeamId))
            .OrderByDescending(p => p.IsMainRoster || p.IsAcademyRoster)
            .ThenByDescending(p => p.ChangeOverSixMonths ?? float.MinValue)
            .ThenByDescending(p => p.Potential)
            .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(Math.Clamp(take, 1, 100)).ToArray();
        var under21 = active.Count(p => p.Age <= 20);
        return new ScoutingReportData(date, active.Length, under21,
            active.Length == 0 ? 0 : (double)under21 / active.Length,
            string.IsNullOrEmpty(mainTeamId) ? 0 : active.Count(p => p.TeamId == mainTeamId && p.Age <= 23),
            string.IsNullOrEmpty(academyTeamId) ? 0 : active.Count(p => p.TeamId == academyTeamId && p.Age <= 23),
            new[]
            {
                ("<18", active.Count(p => p.Age < 18)),
                ("18–20", active.Count(p => p.Age is >= 18 and <= 20)),
                ("21–24", active.Count(p => p.Age is >= 21 and <= 24)),
                ("25–29", active.Count(p => p.Age is >= 25 and <= 29)),
                ("30+", active.Count(p => p.Age >= 30))
            }, prospects);
    }

    private static ProspectReportRow BuildRow(PlayerObservation player,
        IReadOnlyDictionary<string, IReadOnlyList<ProgressPoint>>? progress, string? mainTeamId, string? academyTeamId)
    {
        if (progress is null || !progress.TryGetValue(player.Id, out var points) || points.Count < 2)
            return new(player.Id, player.Name, player.TeamId, IsMain(player, mainTeamId), IsAcademy(player, academyTeamId),
                player.Age, player.Rating, player.Potential, player.PrRating, null,
                progress != null && progress.TryGetValue(player.Id, out var saved) ? saved.Count : 0);
        var first = points.OrderBy(p => p.Date).First();
        var latest = points.OrderByDescending(p => p.Date).First();
        var months = Math.Max(0, (latest.Date.Year - first.Date.Year) * 12 + latest.Date.Month - first.Date.Month);
        if (months < 6) return new(player.Id, player.Name, player.TeamId, IsMain(player, mainTeamId), IsAcademy(player, academyTeamId),
            player.Age, player.Rating, player.Potential, player.PrRating, null, points.Count);
        var sixMonth = latest.Date.AddMonths(-6);
        var baseline = points.Where(p => p.Date <= sixMonth).OrderByDescending(p => p.Date).FirstOrDefault()
            ?? first;
        return new(player.Id, player.Name, player.TeamId, IsMain(player, mainTeamId), IsAcademy(player, academyTeamId),
            player.Age, player.Rating, player.Potential, player.PrRating, player.Rating - baseline.Rating, points.Count);
    }

    private static bool IsMain(PlayerObservation player, string? teamId) =>
        !string.IsNullOrEmpty(teamId) && player.TeamId == teamId;

    private static bool IsAcademy(PlayerObservation player, string? teamId) =>
        !string.IsNullOrEmpty(teamId) && player.TeamId == teamId;
}

public readonly record struct BalanceCorrectionPlan(bool Apply, float OriginalWonderkidShare,
    float AdjustedWonderkidShare, string Reason)
{
    public float Increase => Math.Max(0, AdjustedWonderkidShare - OriginalWonderkidShare);
}

public static class PopulationBalancePolicy
{
    public const int MinimumWorldPopulation = 25;
    public const double DeficitThreshold = 0.12;
    public const float MaxIncreasePerGenerationCycle = 0.10f;
    public const float MaxWonderkidShare = 0.75f;

    public static BalanceCorrectionPlan Evaluate(int activePlayers, int under21Players,
        float nativeWonderkidShare, bool enabled)
    {
        if (!float.IsFinite(nativeWonderkidShare) || nativeWonderkidShare < 0 || nativeWonderkidShare > 1)
            return new(false, 0, 0, "native share is outside the expected 0–1 range");
        var native = nativeWonderkidShare;
        if (!enabled) return new(false, native, native, "disabled");
        if (activePlayers < MinimumWorldPopulation) return new(false, native, native, "world sample too small");
        var share = (double)Math.Clamp(under21Players, 0, activePlayers) / activePlayers;
        if (share >= DeficitThreshold) return new(false, native, native, "young cohort above deficit threshold");
        if (native >= MaxWonderkidShare) return new(false, native, native, "native ceiling already reached");
        var adjusted = Math.Min(MaxWonderkidShare, native + MaxIncreasePerGenerationCycle);
        return new(true, native, adjusted, $"under-21 cohort {share:P1} below {DeficitThreshold:P0}; native birth count unchanged");
    }
}
