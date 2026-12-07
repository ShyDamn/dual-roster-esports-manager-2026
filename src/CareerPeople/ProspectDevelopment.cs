using HarmonyLib;

namespace DualRoster.CareerPeople;

internal sealed class ProspectDevelopment
{
    private readonly Dictionary<string, SeasonForm> _performances = new(StringComparer.Ordinal);
    private readonly long _recentSince;

    internal ProspectDevelopment(DateTime recentSince = default) => _recentSince = recentSince.Date.Ticks;

    internal static void Process(DateTime today)
    {
        if (today.Day != 1 || !MonthMarker.TryOpen(out var marker) || !marker.Ready(today)) return;
        var development = new ProspectDevelopment(today.AddMonths(-1));
        foreach (var match in MatchParticipation.OfficialSeries(today.AddDays(-BreakoutDevelopmentPolicy.ObservationDays), today.AddDays(-1)))
            development.Record(match);
        marker.Complete(today);
        development.RewardEarnedProgress();
    }

    internal void Record(DataMatch match)
    {
        var tournament = DataTournaments.Get(match.TournamentId);
        if (tournament == null || match.MapStats is not { Count: > 0 } maps) return;
        var tier = tournament.Tier;
        if (tier is not (TournamentType.T4 or TournamentType.T3 or TournamentType.T2 or TournamentType.T1 or TournamentType.Major)) return;
        var upper = tier is TournamentType.T2 or TournamentType.T1 or TournamentType.Major;
        var recent = match.Date.Ticks >= _recentSince;
        var players = new Dictionary<string, SeriesForm?>(StringComparer.Ordinal);
        for (var i = 0; i < maps.Count; i++)
        {
            var map = maps[i];
            var stats = map?.PlayerStats?.TryCast<Il2CppSystem.Collections.Generic.Dictionary<string, MapRecord>>();
            if (stats == null) continue;
            foreach (var entry in stats)
            {
                var id = entry.Key;
                if (!players.TryGetValue(id, out var series))
                    players.Add(id, series = StartSeries(match, map!, id, recent));
                if (series is { TrackImpact: true } && entry.Value is { } record) series.RecordMap(record);
            }
        }
        foreach (var (id, series) in players)
        {
            if (series == null) continue;
            if (!_performances.TryGetValue(id, out var form)) _performances.Add(id, form = new SeasonForm());
            form.Record(series, upper, recent, string.Equals(match.MVPId, id, StringComparison.Ordinal));
        }
    }

    private static SeriesForm? StartSeries(DataMatch match, MapOverallRecord map, string id, bool recent)
    {
        var player = DataPlayers.Get(id);
        if (player == null || player.Retired || player.Age is < 16 or > 22) return null;
        var trackImpact = BreakoutDevelopmentPolicy.CanAccelerate(player.Age, player.Potential);
        if (!recent && !trackImpact) return null;
        var team = map.GetPlayerTeam(id);
        var opponent = team == match.Team1Id ? match.Team2Id : team == match.Team2Id ? match.Team1Id : null;
        return string.IsNullOrEmpty(opponent) ? null : new SeriesForm(opponent, trackImpact);
    }

    internal static bool Apply(DataPlayer player, TalentReward reward)
    {
        if (reward.Reputation == 0 || player.Retired) return false;
        var beforeReputation = player.PrRating;
        player.AddPrWithinCeiling(reward.Reputation);
        return ImproveAttribute(player, AttributeType.Skill, reward.SkillProgressFraction) || player.PrRating != beforeReputation;
    }

    private static bool ImproveAttribute(DataPlayer player, AttributeType type, float progress)
    {
        var attributes = player.Attributes;
        if (attributes?.AttributesDictionary?.ContainsKey(type) != true) return false;
        var before = attributes.GetValue(type);
        var next = TalentPolicy.SkillAfterReward(before, player.GrowthCeiling, Attributes.MinValue, Attributes.MaxValue, new TalentReward(0, progress));
        if (next <= before || !float.IsFinite(next)) return false;
        attributes.SetValue(type, next, false, false);
        return attributes.GetValue(type) > before;
    }

    internal static bool ApplyBreakout(DataPlayer player, BreakoutReward reward)
    {
        if (player.Retired || reward == default) return false;
        var attributes = player.Attributes;
        var awp = attributes?.AttributesDictionary?.ContainsKey(AttributeType.Awp) == true ? attributes.GetValue(AttributeType.Awp) : 0f;
        var rifle = attributes?.AttributesDictionary?.ContainsKey(AttributeType.Rifle) == true ? attributes.GetValue(AttributeType.Rifle) : 0f;
        var weapon = awp > rifle ? AttributeType.Awp : AttributeType.Rifle;
        var main = Apply(player, reward.Skill);
        var weaponImproved = ImproveAttribute(player, weapon, reward.WeaponProgressFraction);
        var reaction = ImproveAttribute(player, AttributeType.Reaction, reward.ReactionProgressFraction);
        var clutch = ImproveAttribute(player, AttributeType.Clutch, reward.ClutchProgressFraction);
        return main || weaponImproved || reaction || clutch;
    }

    internal int RewardEarnedProgress()
    {
        var accelerated = SelectBreakouts();
        var changed = 0;
        foreach (var (id, form) in _performances)
        {
            var player = DataPlayers.Get(id);
            if (player == null) continue;
            if (accelerated.TryGetValue(id, out var breakthrough))
            {
                if (!ApplyBreakout(player, breakthrough)) continue;
                Plugin.Logger.LogInfo($"Sustained competitive form accelerated {player.Nick}'s development at age {player.Age}.");
                changed++;
            }
            else if (Apply(player, TalentPolicy.Assess(form.RegularEvidence(player.Age)))) changed++;
        }
        if (changed > 0) Plugin.Logger.LogInfo($"Competitive form advanced {changed} young players through native development.");
        return changed;
    }

    private Dictionary<string, BreakoutReward> SelectBreakouts()
    {
        var candidates = new List<(string Id, BreakoutEvidence Evidence, BreakoutReward Reward)>();
        foreach (var (id, form) in _performances)
        {
            if (!form.HasBreakoutEvidence || DataPlayers.Get(id) is not { Retired: false } player) continue;
            var evidence = form.BreakoutEvidence(player.Age, player.Potential);
            var reward = BreakoutDevelopmentPolicy.Assess(evidence);
            if (reward != default) candidates.Add((id, evidence, reward));
        }
        return candidates.OrderByDescending(candidate => candidate.Evidence.StrongEventSeries)
            .ThenByDescending(candidate => (double)candidate.Evidence.Kills / candidate.Evidence.Rounds)
            .ThenBy(candidate => candidate.Id, StringComparer.Ordinal)
            .Take(BreakoutDevelopmentPolicy.MonthlyLimit)
            .ToDictionary(candidate => candidate.Id, candidate => candidate.Reward, StringComparer.Ordinal);
    }

    private sealed class SeriesForm
    {
        internal string Opponent { get; }
        internal bool TrackImpact { get; }
        internal int Maps { get; private set; }
        internal int Rounds { get; private set; }
        internal int Kills { get; private set; }
        internal int Deaths { get; private set; }

        internal SeriesForm(string opponent, bool trackImpact) => (Opponent, TrackImpact) = (opponent, trackImpact);

        internal void RecordMap(MapRecord map)
        {
            var rounds = map.RoundCount;
            if (rounds < 12) return;
            Maps++;
            Rounds += rounds;
            Kills += map.Kills;
            Deaths += map.Deaths;
        }
    }

    private sealed class SeasonForm
    {
        private readonly HashSet<string> _opponents = new(StringComparer.Ordinal);
        private readonly HashSet<string> _breakoutOpponents = new(StringComparer.Ordinal);
        private int _lower, _upper, _lowerMvp, _upperMvp;
        private int _series, _maps, _kills, _deaths, _rounds, _recentImpactSeries, _strongEventSeries, _mvps;

        internal bool HasBreakoutEvidence => _series >= 8 && _recentImpactSeries >= 2;

        internal void Record(SeriesForm series, bool upper, bool recent, bool mvp)
        {
            if (recent)
            {
                _opponents.Add(series.Opponent);
                if (upper) { _upper++; if (mvp) _upperMvp++; }
                else { _lower++; if (mvp) _lowerMvp++; }
            }
            if (series.Maps == 0) return;
            _breakoutOpponents.Add(series.Opponent);
            _series++;
            _maps += series.Maps;
            _kills += series.Kills;
            _deaths += series.Deaths;
            _rounds += series.Rounds;
            if (upper) _strongEventSeries++;
            if (mvp) _mvps++;
            if (recent && BreakoutDevelopmentPolicy.HasImpact(series.Kills, series.Deaths, series.Rounds)) _recentImpactSeries++;
        }

        internal TalentEvidence RegularEvidence(int age) => new(age, _lower, _upper, _lowerMvp, _upperMvp, _opponents.Count);

        internal BreakoutEvidence BreakoutEvidence(int age, float potential) => new(age, potential, _series, _maps,
            _breakoutOpponents.Count, _recentImpactSeries, _strongEventSeries, _mvps, _rounds, _kills, _deaths);
    }

    private sealed class MonthMarker
    {
        private readonly string _path;

        private MonthMarker(string path) => _path = path;

        internal static bool TryOpen(out MonthMarker marker)
        {
            var slot = SlotController.CurrentSlot;
            if (string.IsNullOrEmpty(slot) || slot.Any(c => c is not (>= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_' or '-')))
            {
                marker = null!;
                return false;
            }
            marker = new MonthMarker(Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"prospects-{GlobalValues.WorldSeed}.txt"));
            return true;
        }

        internal bool Ready(DateTime date)
        {
            if (!File.Exists(_path)) return true;
            if (new FileInfo(_path).Length > 16) return false;
            return int.TryParse(File.ReadAllText(_path), out var completed) && completed != Month(date);
        }

        internal void Complete(DateTime date)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            try
            {
                File.WriteAllText(temporary, Month(date).ToString(System.Globalization.CultureInfo.InvariantCulture));
                File.Move(temporary, _path, true);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static int Month(DateTime date) => date.Year * 100 + date.Month;
    }
}

[HarmonyPatch(typeof(PlayerGeneration), nameof(PlayerGeneration.ChecForCreateEvent))]
internal static class YouthGenerationPatch
{
    private static void Prefix(out float __state)
    {
        __state = PlayerGeneration._wonderkidPercent;
        var owed = RetirementRoll.BirthsOwed;
        if (owed <= 0 || string.IsNullOrEmpty(SlotController.CurrentSlot)) return;
        try
        {
            var players = DataPlayers.List;
            var count = players?.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count ?? 0;
            var active = 0;
            var young = 0;
            var prospects = 0;
            for (var i = 0; i < count; i++)
            {
                var player = players![i];
                if (player == null || player.Retired) continue;
                active++;
                if (player.Age > 20) continue;
                young++;
                if (player.Potential >= .85f) prospects++;
            }
            PlayerGeneration._wonderkidPercent = TalentPolicy.BalancedWonderkidProbability(__state, active, young, prospects, owed);
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Native free-agent generation evidence was unavailable: {e.Message}"); }
    }

    private static Exception? Finalizer(Exception? __exception, float __state)
    {
        PlayerGeneration._wonderkidPercent = __state;
        return __exception;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.NextDay))]
internal static class CareerPeopleDayPatch
{
    private static void Postfix()
    {
        if (string.IsNullOrEmpty(SlotController.CurrentSlot)) return;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        try { RestRequests.Tick(today); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Player rest requests were skipped: {e.Message}"); }
        try { ProspectDevelopment.Process(today); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Monthly player development was skipped: {e.Message}"); }
    }
}
