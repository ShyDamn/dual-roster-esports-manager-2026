using HarmonyLib;

namespace DualRoster.TournamentFormats;

/// <summary>
/// An edition with non-midnight native bucket dates opts into scheduled waves.
/// Match dates stay on the native calendar day. The persisted buckets retain the time and pairing.
/// </summary>
internal static class TournamentMatchDay
{
    [ThreadStatic]
    private static bool _refreshing;

    internal static bool TryDescribe(DataMatch match, out int minuteOfDay)
    {
        minuteOfDay = 0;
        if (string.IsNullOrEmpty(match.TournamentId) || DataTournaments.Get(match.TournamentId) is not { Stages: { } stages })
            return false;

        foreach (var stage in stages)
        foreach (var round in stage.Rounds)
        foreach (var bucket in round.Value)
        {
            var minute = Minute(bucket);
            if (minute == 0) continue;
            foreach (var pair in bucket.Pairs)
            {
                if (pair.MatchId != match.Id) continue;
                minuteOfDay = minute;
                return true;
            }
        }
        return false;
    }

    internal static int[] PossibleLaterSlots(DataTournament tournament)
    {
        if (tournament is not { State: TournamentState.InProgress, CurrentStage: { Rounds: { } rounds } stage })
            return Array.Empty<int>();

        var today = GlobalValues.CurrentDate.Date.Ticks;
        var times = new SortedSet<int>();
        foreach (var round in rounds)
        {
            if (round.Key < stage.Round) continue;
            foreach (var bucket in round.Value)
            {
                var minute = Minute(bucket);
                if (minute > 0 && bucket.DateTime.Date.Ticks == today) times.Add(minute);
            }
        }
        return times.ToArray();
    }

    internal static bool CanCreateRound(DataTournament tournament)
    {
        var stage = tournament.CurrentStage;
        if (!TryWave(stage, stage?.Round ?? 0, out var wave)) return true;
        if (wave[0].DateTime.Date.Ticks > GlobalValues.CurrentDate.Date.Ticks) return false;
        return !TryWave(stage, stage!.Round - 1, out var previous) || IsComplete(previous);
    }

    internal static void BeforeCalendarSelection()
    {
        if (_refreshing || GlobalValues.CurrentMatch is { IsMatchOver: false }) return;
        _refreshing = true;
        try
        {
            Refresh();
        }
        finally
        {
            _refreshing = false;
        }
    }

    internal static void AfterMatchClosed()
    {
        if (_refreshing || GlobalValues.CurrentMatch is { IsMatchOver: false } ||
            GlobalValues.TodayMatches?.ToArray().Any(match => match.IsMatchOver &&
                MatchesEngine.IsOurMatch(match) && TryDescribe(match, out _)) != true) return;

        _refreshing = true;
        try
        {
            Refresh();
        }
        finally
        {
            _refreshing = false;
        }
    }

    private static void Refresh()
    {
        if (MatchesEngine.Instance is not { } engine || GlobalValues.TodayMatches is not { } queue ||
            DataTournaments.ActiveTournaments is not { } active) return;

        var today = GlobalValues.CurrentDate.Date.Ticks;
        var count = active.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTournament>>().Count;
        for (var index = 0; index < count; index++)
        {
            var tournament = active[index];
            if (tournament is { State: TournamentState.InProgress, CurrentStage: { } stage })
                RefreshTournament(tournament, stage, engine, queue, today);
        }
        OrderPlayableMatches(queue);
    }

    private static void RefreshTournament(DataTournament tournament, Stage stage, MatchesEngine engine,
        Il2CppSystem.Collections.Generic.List<DataMatch> queue, long today)
    {
        // Only configured elapsed waves can be replayed. Each successful iteration increases the native round.
        while (TryWave(stage, stage.Round - 1, out var previous) &&
            previous[0].DateTime.Date.Ticks <= today)
        {
            RestoreAndSimulate(previous, engine, queue);
            if (!IsComplete(previous) || !TryWave(stage, stage.Round, out var next) ||
                next[0].DateTime.Date.Ticks > today) return;

            var before = stage.Round;
            tournament.ProcessCurrentStage();
            if (stage.Round <= before) return;
        }
    }

    private static void RestoreAndSimulate(Il2CppSystem.Collections.Generic.List<StageBucket> wave,
        MatchesEngine engine, Il2CppSystem.Collections.Generic.List<DataMatch> queue)
    {
        var scheduled = MatchesIn(wave).Where(match => !match.IsMatchOver).ToArray();
        if (scheduled.Length == 0) return;

        // After reloading, the persisted pair is authoritative even if the working queue is empty.
        var present = queue.ToArray().Select(match => match.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var match in scheduled)
        {
            if (present.Add(match.Id)) queue.Add(match);
            if (!MatchesEngine.IsOurMatch(match)) engine.ProccesAIMatch(match, true);
        }
    }

    private static void OrderPlayableMatches(Il2CppSystem.Collections.Generic.List<DataMatch> queue)
    {
        var timed = new List<(int Index, int Minute, DataMatch Match)>();
        for (var index = 0; index < queue.Count; index++)
        {
            var match = queue[index];
            if (!match.IsMatchOver && MatchesEngine.IsOurMatch(match) && TryDescribe(match, out var minute))
                timed.Add((index, minute, match));
        }
        if (timed.Count < 2) return;
        var ordered = timed.OrderBy(item => item.Minute).ThenBy(item => item.Index).ToArray();
        for (var index = 0; index < timed.Count; index++)
        {
            if (ordered[index].Index != timed[index].Index)
                queue[timed[index].Index] = ordered[index].Match;
        }
    }

    private static bool IsComplete(Il2CppSystem.Collections.Generic.List<StageBucket> wave)
    {
        foreach (var bucket in wave)
        foreach (var pair in bucket.Pairs)
        {
            if (pair.IsFull && (!pair.HasMatch || MatchStorage.Get(pair.MatchId) is not { IsMatchOver: true }))
                return false;
        }
        return true;
    }

    private static IEnumerable<DataMatch> MatchesIn(Il2CppSystem.Collections.Generic.List<StageBucket> wave)
    {
        foreach (var bucket in wave)
        foreach (var pair in bucket.Pairs)
        {
            if (pair.HasMatch && MatchStorage.Get(pair.MatchId) is { } match) yield return match;
        }
    }

    private static bool TryWave(Stage? stage, int round, out Il2CppSystem.Collections.Generic.List<StageBucket> wave)
    {
        if (round >= 0 && stage?.Rounds is { } rounds && rounds.TryGetValue(round, out var buckets) &&
            buckets.Count > 0 && Minute(buckets[0]) > 0)
        {
            wave = buckets;
            return true;
        }
        wave = null!;
        return false;
    }

    private static int Minute(StageBucket bucket) =>
        (int)(bucket.DateTime.Ticks % TimeSpan.TicksPerDay / TimeSpan.TicksPerMinute);
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.ProcessCurrentStage))]
internal static class TournamentWaveSchedulingPatch
{
    private static bool Prefix(DataTournament __instance) => TournamentMatchDay.CanCreateRound(__instance);
}

[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.CheckForEvents))]
internal static class TournamentWaveCalendarPatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix()
    {
        try { TournamentMatchDay.BeforeCalendarSelection(); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Tournament match-day schedule: {error.Message}"); }
    }
}

[HarmonyPatch(typeof(CalendarController), nameof(CalendarController.OnMatchEnded))]
internal static class TournamentWaveAfterMatchPatch
{
    private static void Prefix()
    {
        try { TournamentMatchDay.AfterMatchClosed(); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Next tournament series: {error.Message}"); }
    }
}
