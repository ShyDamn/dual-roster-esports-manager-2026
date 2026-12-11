using HarmonyLib;
using NativeRecords = Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>;

namespace DualRoster.TournamentFormats;

internal static class EditionStageRules
{
    internal const int BronzeGroup = -23;
    internal const int LeagueGroup = -27;

    internal static StageBucket? Bronze(Stage stage)
    {
        if (stage.StageType != StageType.Playoff || stage.Rounds is not { Count: 4 }) return null;
        var bucket = stage.Rounds[2][0];
        return bucket.GroupIndex == BronzeGroup ? bucket : null;
    }

    internal static void EnterLeague(Stage stage, NativeRecords participants)
    {
        stage.RegisterParticipants(participants);
        var clubs = new string?[8];
        for (var index = 0; index < Math.Min(clubs.Length, participants.Count); index++) clubs[index] = participants[index].TeamId;

        for (var round = 0; round < stage.Rounds.Count; round++)
        {
            var bucket = stage.Rounds[round][0];
            for (var pairIndex = 0; pairIndex < clubs.Length / 2; pairIndex++)
            {
                var pair = bucket.Pairs[pairIndex];
                var first = clubs[pairIndex];
                var second = clubs[clubs.Length - pairIndex - 1];
                if (first == null || second == null) continue;
                pair.SetTeam(round % 2, first);
                pair.SetTeam(1 - round % 2, second);
            }
            var last = clubs[^1];
            Array.Copy(clubs, 1, clubs, 2, clubs.Length - 2);
            clubs[1] = last;
        }
    }

    internal static void SeatBronze(Stage stage, DataMatch match)
    {
        if (match.Type != TypeMatch.SEMI_FINAL || Bronze(stage) is not { } bronze ||
            match.LosserId is not { Length: > 0 } loser) return;
        var semifinals = stage.GetStageBucket(1, 0);
        if (semifinals == null) return;
        for (var index = 0; index < semifinals.Pairs.Count; index++)
            if (semifinals.Pairs[index].MatchId == match.Id) bronze.Pairs[0].SetTeam(index, loser);
    }

    internal static void RankBronze(Stage stage, NativeRecords ranking)
    {
        if (Bronze(stage) is not { } bronze || !bronze.Pairs[0].HasMatch ||
            MatchStorage.Get(bronze.Pairs[0].MatchId) is not { IsMatchOver: true } result ||
            stage.GetStageBucket(2, 0) is not { } title || !title.Pairs[0].HasMatch ||
            MatchStorage.Get(title.Pairs[0].MatchId) is not { IsMatchOver: true } final ||
            !stage.TryGetParticipant(final.WinnerId, out var first) || !stage.TryGetParticipant(final.LosserId, out var second) ||
            !stage.TryGetParticipant(result.WinnerId, out var third) || !stage.TryGetParticipant(result.LosserId, out var fourth)) return;
        var podium = new[] { first, second, third, fourth };
        var placed = podium.Select(entry => entry.TeamId).ToHashSet(StringComparer.Ordinal);
        var rest = ranking.ToArray().Where(entry => !placed.Contains(entry.TeamId)).ToArray();
        ranking.Clear();
        foreach (var entry in podium) ranking.Add(entry);
        foreach (var entry in rest) ranking.Add(entry);
    }
}

[HarmonyPatch(typeof(DoubleEliminationGroupStage), nameof(DoubleEliminationGroupStage.ShouldAdvance))]
internal static class EditionPlayInAdvancePatch
{
    private static bool Prefix(DoubleEliminationGroupStage __instance, TeamTournamentRecord __0, ref bool __result)
    {
        if (!EditionFormat.IsKrakow(__instance)) return true;
        __result = __0.Wins == 2;
        return false;
    }
}

[HarmonyPatch(typeof(DoubleEliminationGroupStage), nameof(DoubleEliminationGroupStage.AddAdvancedParticipant))]
internal static class EditionGroupsAdvancePatch
{
    private static bool Prefix(DoubleEliminationGroupStage __instance, TeamTournamentRecord __0)
    {
        if (!EditionFormat.IsKrakowGroups(__instance)) return true;
        if (!__instance.HasParticipant(__0.TeamId)) __instance.RegisterParticipant(__0);
        return false;
    }
}

[HarmonyPatch(typeof(Stage), nameof(Stage.ShouldAdvance))]
internal static class EditionLeagueAdvancePatch
{
    private static bool Prefix(Stage __instance, StageBucket __1, ref bool __result)
    {
        if (__1.GroupIndex != EditionStageRules.LeagueGroup && __1.GroupIndex != EditionStageRules.BronzeGroup) return true;
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(Stage), nameof(Stage.ShouldEliminate))]
internal static class EditionLeagueEliminatePatch
{
    private static bool Prefix(Stage __instance, StageBucket __1, ref bool __result)
    {
        if (__1.GroupIndex != EditionStageRules.LeagueGroup &&
            (__1.TypeMatch != TypeMatch.SEMI_FINAL || EditionStageRules.Bronze(__instance) == null)) return true;
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(PlayOffStage), nameof(PlayOffStage.TryMoveToNextBucket))]
internal static class EditionSpecialBucketMovePatch
{
    private static bool Prefix(StageBucket __1, TeamTournamentRecord __0, PlayOffStage __instance) =>
        __1.GroupIndex != EditionStageRules.LeagueGroup && __1.GroupIndex != EditionStageRules.BronzeGroup &&
        (__1.TypeMatch != TypeMatch.SEMI_FINAL || __0.Loses == 0 || EditionStageRules.Bronze(__instance) == null);
}

[HarmonyPatch(typeof(PlayOffStage), nameof(PlayOffStage.PrepareCurrentRound))]
internal static class EditionLeaguePrepareRoundPatch
{
    private static bool Prefix(PlayOffStage __instance) => !EditionFormat.IsRoundRobin(__instance);
}

[HarmonyPatch(typeof(Stage), nameof(Stage.RecordMatch))]
internal static class EditionBronzeSeatPatch
{
    private static void Postfix(Stage __instance, DataMatch __0) => EditionStageRules.SeatBronze(__instance, __0);
}

[HarmonyPatch(typeof(Stage), nameof(Stage.GetFinalRanking))]
internal static class EditionBronzeRankingPatch
{
    private static void Postfix(Stage __instance, NativeRecords __result) => EditionStageRules.RankBronze(__instance, __result);
}
