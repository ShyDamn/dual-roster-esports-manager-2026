using HarmonyLib;

namespace DualRoster.CareerPeople;

internal sealed class ProspectDevelopment
{
    private readonly Dictionary<string, SeasonForm> _performances = new(StringComparer.Ordinal);

    internal static void Process(DateTime today)
    {
        if (today.Day != 1 || !MonthMarker.TryOpen(out var marker) || !marker.Ready(today)) return;
        var development = new ProspectDevelopment();
        foreach (var match in MatchParticipation.OfficialSeries(today.AddMonths(-1), today.AddDays(-1)))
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
        var played = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < maps.Count; i++)
        {
            var map = maps[i];
            var stats = map?.PlayerStats?.TryCast<Il2CppSystem.Collections.Generic.Dictionary<string, MapRecord>>();
            if (stats == null) continue;
            foreach (var entry in stats)
            {
                var id = entry.Key;
                if (!played.Add(id)) continue;
                var player = DataPlayers.Get(id);
                if (player == null || player.Retired || player.Age is < 16 or > 22) continue;
                var team = map!.GetPlayerTeam(id);
                var opponent = team == match.Team1Id ? match.Team2Id : team == match.Team2Id ? match.Team1Id : null;
                if (string.IsNullOrEmpty(opponent)) continue;
                if (!_performances.TryGetValue(id, out var form)) _performances.Add(id, form = new SeasonForm());
                form.Record(opponent, upper, string.Equals(match.MVPId, id, StringComparison.Ordinal));
            }
        }
    }

    internal static bool Apply(DataPlayer player, TalentReward reward)
    {
        if (reward.Reputation == 0 || player.Retired) return false;
        var beforeReputation = player.PrRating;
        player.AddPrWithinCeiling(reward.Reputation);
        var attributes = player.Attributes;
        if (attributes?.AttributesDictionary?.ContainsKey(AttributeType.Skill) != true)
            return player.PrRating != beforeReputation;
        var beforeSkill = attributes.GetValue(AttributeType.Skill);
        var ceiling = Math.Min(Attributes.MaxValue, player.GrowthCeiling);
        if (!float.IsFinite(ceiling) || !float.IsFinite(beforeSkill) || beforeSkill >= ceiling)
            return player.PrRating != beforeReputation;
        attributes.SetValue(AttributeType.Skill, Math.Min(ceiling, beforeSkill + reward.SkillProgress), false, false);
        return attributes.GetValue(AttributeType.Skill) > beforeSkill || player.PrRating != beforeReputation;
    }

    internal int RewardEarnedProgress()
    {
        var changed = 0;
        foreach (var (id, form) in _performances)
        {
            var player = DataPlayers.Get(id);
            if (player != null && Apply(player, TalentPolicy.Assess(form.Evidence(player.Age)))) changed++;
        }
        if (changed > 0) Plugin.Logger.LogInfo($"Competitive form advanced {changed} young players through native development.");
        return changed;
    }

    private sealed class SeasonForm
    {
        private readonly HashSet<string> _opponents = new(StringComparer.Ordinal);
        private int _lower, _upper, _lowerMvp, _upperMvp;

        internal void Record(string opponent, bool upper, bool mvp)
        {
            _opponents.Add(opponent);
            if (upper) { _upper++; if (mvp) _upperMvp++; }
            else { _lower++; if (mvp) _lowerMvp++; }
        }

        internal TalentEvidence Evidence(int age) => new(age, _lower, _upper, _lowerMvp, _upperMvp, _opponents.Count);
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
