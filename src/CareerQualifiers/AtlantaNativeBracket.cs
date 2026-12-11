using HarmonyLib;
using NativeBuckets = Il2CppSystem.Collections.Generic.List<StageBucket>;
using NativeStages = Il2CppSystem.Collections.Generic.List<Stage>;
using NativeRecords = Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>;

namespace DualRoster.CareerQualifiers;

internal static class AtlantaNativeBracket
{
    // GroupIndex is saved with each bucket. The two ranges identify this graph after a career reload.
    private const int OpenBucket = 202602070;
    private const int ClosedBucket = 202602100;

    [ThreadStatic] internal static DataMatch? CurrentResult;

    internal static void Install(DataTournament tournament)
    {
        var plan = AtlantaQualifierFormat.Plan(AtlantaQualifierFormat.GetRole(tournament));
        if (plan == null || tournament.State != TournamentState.Upcoming || tournament.Participants?.Count > 0 ||
            tournament.MatchIdList?.Count > 0 || tournament.Stages is { Count: 1 } existing && Plan(existing[0]) == plan) return;

        Stage stage = plan == AtlantaBracketPlan.Open
            ? new PlayOffStage(StageType.Playoff) { PartCount = AtlantaQualifierFormat.FieldSize }
            : new DoubleEliminationPlayOffStage(StageType.Playoff) { PartCount = AtlantaQualifierFormat.FieldSize };
        var signature = plan == AtlantaBracketPlan.Open ? OpenBucket : ClosedBucket;
        for (var wave = 0; wave < plan.Waves.Length; wave++)
        {
            var (day, hour) = plan.Waves[wave];
            var buckets = new NativeBuckets();
            var time = new Il2CppSystem.DateTime(new DateTime(2026, 2, day, hour, 0, 0).Ticks);
            foreach (var game in plan.Games.Where(game => game.Wave == wave))
                buckets.Add(CreateBucket(game, time, signature));
            stage.SetupRound(wave, buckets);
        }
        var stages = new NativeStages();
        stages.Add(stage);
        tournament.Stages = stages;
        tournament.CurrentStageIndex = 0;
        tournament._initialized = false;
        tournament.ERSFund = 0;
    }

    internal static AtlantaBracketPlan? Plan(Stage? stage)
    {
        if (stage?.Rounds == null || !stage.Rounds.TryGetValue(0, out var opening) || opening is not { Count: > 0 }) return null;
        return opening[0].GroupIndex switch
        {
            OpenBucket => AtlantaBracketPlan.Open,
            ClosedBucket => AtlantaBracketPlan.Closed,
            _ => null
        };
    }

    internal static bool SeatOpeners(Stage stage)
    {
        if (Plan(stage) is not { } plan) return false;
        var entrants = stage.Participants.ToArray().OrderByDescending(team => team.StartSeed).ToArray();
        foreach (var game in plan.Games.Where(match => match.OpeningSeed > 0))
        {
            var pair = Bucket(stage, plan, game).Pairs[0];
            if (pair.HasMatch) continue;
            pair.ClearTeams();
            if (game.OpeningSeed <= entrants.Length) pair.SetTeam(0, entrants[game.OpeningSeed - 1].TeamId);
            var opponent = AtlantaQualifierFormat.FieldSize - game.OpeningSeed;
            if (opponent < entrants.Length) pair.SetTeam(1, entrants[opponent].TeamId);
        }
        return true;
    }

    internal static bool Route(Stage stage, TeamTournamentRecord team, StageBucket source)
    {
        if (stage == null || team == null || source == null || !TryGetGame(source, out var plan, out var game)) return false;
        if (Winner(source) is not { } winner) return true;
        var won = winner == team.TeamId;
        var destination = won ? game.Winner : game.Loser;
        if (destination is not { } next)
        {
            if (won && !team.IsAdvanced)
            {
                team.IsAdvanced = true;
                team.GroupPlacement = 1 + plan.Games.Count(match => match.Id < game.Id && match.Winner == null);
                stage.OnTeamAdvanced?.Invoke(team);
            }
            return true;
        }
        var pair = Bucket(stage, plan, plan.Games[next.Match]).Pairs[0];
        if (!pair.HasMatch) pair.SetTeam(next.Slot, team.TeamId);
        return true;
    }

    internal static string[] Earned(Stage stage)
    {
        if (Plan(stage) is not { } plan) return Array.Empty<string>();
        return plan.Games.Where(game => game.Winner == null)
            .Select(game => Bucket(stage, plan, game)).Where(bucket => bucket.Pairs[0].HasMatch)
            .Select(Winner).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
    }

    internal static NativeRecords? Ranking(Stage stage)
    {
        if (Plan(stage) == null) return null;
        var advanced = Earned(stage);
        var records = new NativeRecords();
        foreach (var team in stage.Participants.ToArray().OrderBy(team => Priority(advanced, team.TeamId))
                     .ThenByDescending(team => team.Wins).ThenByDescending(team => team.StartSeed)) records.Add(team);
        return records;
    }

    private static int Priority(string[] advanced, string id)
    {
        var index = Array.IndexOf(advanced, id);
        return index < 0 ? int.MaxValue : index;
    }

    private static string? Winner(StageBucket bucket)
    {
        var pair = bucket.Pairs[0];
        if (pair.HasMatch)
        {
            var result = CurrentResult?.Id == pair.MatchId ? CurrentResult : MatchStorage.Get(pair.MatchId);
            return result?.IsMatchOver == true ? result.WinnerId : null;
        }
        if (pair.HasTeam1 == pair.HasTeam2) return null;
        return pair.HasTeam1 ? pair.Team1Id : pair.Team2Id;
    }

    private static StageBucket Bucket(Stage stage, AtlantaBracketPlan plan, AtlantaBracketGame game)
    {
        var signature = plan == AtlantaBracketPlan.Open ? OpenBucket : ClosedBucket;
        foreach (var bucket in stage.Rounds[game.Wave])
            if (bucket.GroupIndex == signature + game.Id) return bucket;
        throw new InvalidOperationException("Atlanta bracket bucket is missing.");
    }

    private static bool TryGetGame(StageBucket bucket, out AtlantaBracketPlan plan, out AtlantaBracketGame game)
    {
        var closedIndex = bucket.GroupIndex - ClosedBucket;
        var openIndex = bucket.GroupIndex - OpenBucket;
        if ((uint)closedIndex < AtlantaBracketPlan.Closed.Games.Length)
        {
            plan = AtlantaBracketPlan.Closed;
            game = plan.Games[closedIndex];
            return true;
        }
        if ((uint)openIndex < AtlantaBracketPlan.Open.Games.Length)
        {
            plan = AtlantaBracketPlan.Open;
            game = plan.Games[openIndex];
            return true;
        }
        plan = null!;
        game = null!;
        return false;
    }

    private static StageBucket CreateBucket(AtlantaBracketGame game, Il2CppSystem.DateTime time, int signature)
    {
        var (wins, losses, matchType) = game.Round switch
        {
            AtlantaRound.OpenRoundOf16 => (0, 0, TypeMatch.QUARTER),
            AtlantaRound.OpenDecider => (1, 0, TypeMatch.FINAL),
            AtlantaRound.UpperRoundOf16 => (0, 0, TypeMatch.UB_QUARTER),
            AtlantaRound.UpperQuarter => (1, 0, TypeMatch.UB_QUARTER),
            AtlantaRound.UpperSemi => (2, 0, TypeMatch.UB_SEMI_FINAL),
            AtlantaRound.UpperDecider => (3, 0, TypeMatch.UB_FINAL),
            AtlantaRound.LowerRoundOne => (0, 1, TypeMatch.LB_ROUND_1),
            AtlantaRound.LowerRoundTwo => (1, 1, TypeMatch.LB_QUARTER),
            AtlantaRound.LowerRoundThree => (2, 1, TypeMatch.LB_QUARTER),
            AtlantaRound.LowerRoundFour => (3, 1, TypeMatch.LB_SEMI_FINAL),
            AtlantaRound.LowerSemi => (4, 1, TypeMatch.LB_SEMI_FINAL),
            _ => (5, 1, TypeMatch.LB_FINAL)
        };
        return new StageBucket(wins, losses, game.BestOf == 1 ? SeriesType.Bo1 : SeriesType.Bo3,
            matchType, 1, time, signature + game.Id);
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.Setup))]
internal static class AtlantaNativeSetupPatch
{
    private static void Postfix(DataTournament __instance) => AtlantaNativeBracket.Install(__instance);
}

[HarmonyPatch]
internal static class AtlantaNativeOpeningPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(PlayOffStage), nameof(PlayOffStage.SetupFirsBucket));
        yield return AccessTools.Method(typeof(DoubleEliminationPlayOffStage), nameof(DoubleEliminationPlayOffStage.SetupFirsBucket));
    }
    private static bool Prefix(Stage __instance) => !AtlantaNativeBracket.SeatOpeners(__instance);
}

[HarmonyPatch]
internal static class AtlantaNativeRoundPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(PlayOffStage), nameof(PlayOffStage.PrepareCurrentRound));
        yield return AccessTools.Method(typeof(DoubleEliminationPlayOffStage), nameof(DoubleEliminationPlayOffStage.PrepareCurrentRound));
    }
    private static bool Prefix(Stage __instance) => AtlantaNativeBracket.Plan(__instance) == null;
}

[HarmonyPatch(typeof(Stage), nameof(Stage.RecordMatch))]
internal static class AtlantaNativeResultPatch
{
    private static void Prefix(DataMatch __0, out DataMatch? __state)
    {
        __state = AtlantaNativeBracket.CurrentResult;
        AtlantaNativeBracket.CurrentResult = __0;
    }
    private static void Finalizer(DataMatch? __state) => AtlantaNativeBracket.CurrentResult = __state;
}

[HarmonyPatch]
internal static class AtlantaNativeRoutingPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(PlayOffStage), nameof(PlayOffStage.TryMoveToNextBucket));
        yield return AccessTools.Method(typeof(DoubleEliminationPlayOffStage), nameof(DoubleEliminationPlayOffStage.TryMoveToNextBucket));
    }
    private static bool Prefix(Stage __instance, TeamTournamentRecord __0, StageBucket __1) =>
        !AtlantaNativeBracket.Route(__instance, __0, __1);
}

[HarmonyPatch]
internal static class AtlantaNativeRankingPatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(Stage), nameof(Stage.GetFinalRanking));
        yield return AccessTools.Method(typeof(DoubleEliminationPlayOffStage), nameof(DoubleEliminationPlayOffStage.GetFinalRanking));
    }
    private static bool Prefix(Stage __instance, ref NativeRecords __result)
    {
        if (AtlantaNativeBracket.Ranking(__instance) is not { } records) return true;
        __result = records;
        return false;
    }
}
