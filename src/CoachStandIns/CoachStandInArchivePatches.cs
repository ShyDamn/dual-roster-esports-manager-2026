using HarmonyLib;

namespace DualRoster.CoachStandIns;

[HarmonyPatch(typeof(MatchPlayerStatRow), nameof(MatchPlayerStatRow.Init))]
internal static class CoachArchivedMatchRow
{
    private static void Prefix(string __0, out IDisposable? __state) =>
        __state = CoachStandInService.WithArchivedPlayers(new[] { __0 });
    private static void Finalizer(IDisposable? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(MatchPlayerStatRow), nameof(MatchPlayerStatRow.GetContextUser))]
internal static class CoachArchivedMatchContext
{
    private static bool Prefix(MatchPlayerStatRow __instance, ref DataUser? __result)
    {
        if (CoachStandInService.ArchivedIdentity(__instance._playerId) == null) return true;
        __result = CoachStandInService.ArchivedCoach(__instance._playerId);
        return false;
    }
}

[HarmonyPatch(typeof(MatchPlayerStatRow), nameof(MatchPlayerStatRow.OpenPlayerProfile))]
internal static class CoachArchivedMatchProfile
{
    private static bool Prefix(MatchPlayerStatRow __instance)
    {
        if (CoachStandInService.ArchivedIdentity(__instance._playerId) == null) return true;
        if (CoachStandInService.ArchivedCoach(__instance._playerId) is { } coach)
        {
            var link = LinkFormatter.GetLinkId(coach);
            if (__instance._onLinkClicked != null) __instance._onLinkClicked.Invoke(link);
            else LinkHelper.HandleLink(link);
        }
        return false;
    }
}

[HarmonyPatch(typeof(PopupMatchDetailsSetup), nameof(PopupMatchDetailsSetup.ShowMatchMvp))]
internal static class CoachArchivedMatchMvp
{
    private static void Prefix(PopupMatchDetailsSetup __instance, out IDisposable? __state) =>
        __state = __instance._match?.MVPId is { Length: > 0 } id ? CoachStandInService.WithArchivedPlayers(new[] { id }) : null;
    private static void Finalizer(IDisposable? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(PopupMatchDetailsSetup), nameof(PopupMatchDetailsSetup.OpenProfile))]
internal static class CoachArchivedMvpLink
{
    private static bool Prefix(ref string __0)
    {
        if (string.IsNullOrEmpty(__0)) return true;
        var id = __0.StartsWith("player:", StringComparison.Ordinal) ? __0[7..] : __0;
        if (CoachStandInService.ArchivedIdentity(id) == null) return true;
        if (CoachStandInService.ArchivedCoach(id) is not { } coach) return false;
        __0 = LinkFormatter.GetLinkId(coach);
        return true;
    }
}

[HarmonyPatch(typeof(MatchSquadRow), nameof(MatchSquadRow.Init))]
internal static class CoachPlayingPreviewPhoto
{
    private static void Postfix(MatchSquadRow __instance, DataPlayer __0)
    {
        if (__instance._photo != null && CoachStandInService.ArchivedCoach(__0?.Id) is { } coach)
        {
            __instance._photo.Init(coach.Id, ImageLoaderType.STAFF);
            __instance._photo.DetectFaceAndMove();
        }
    }
}

[HarmonyPatch(typeof(TournamentStatsCollector), nameof(TournamentStatsCollector.CollectPlayers))]
internal static class CoachTournamentArchive
{
    private static void Prefix(DataTournament __0, out CoachPlayersScope? __state) =>
        __state = __0 == null ? null : CoachPlayersScope.ForTournamentArchive(__0.Id);
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(TournamentPlayersStatsView), nameof(TournamentPlayersStatsView.ShowPlayer))]
internal static class CoachTournamentArchivePhoto
{
    private static void Postfix(TournamentPlayersStatsView __instance, TournamentPlayerStatContext __0)
    {
        if (__instance._avatar != null && CoachStandInService.ArchivedCoach(__0?.PlayerId) is { } coach)
            __instance._avatar.Init(coach.Id, ImageLoaderType.STAFF);
    }
}

[HarmonyPatch(typeof(TournamentPlayersStatsView), nameof(TournamentPlayersStatsView.GoToPlayerStatistic))]
internal static class CoachTournamentArchiveLink
{
    private static bool Prefix(TournamentPlayersStatsView __instance)
    {
        var id = __instance._selectedPlayer?.Id;
        if (id == null || CoachStandInService.ArchivedIdentity(id) == null) return true;
        if (CoachStandInService.ArchivedCoach(id) is { } coach) LinkHelper.HandleLink(LinkFormatter.GetLinkId(coach));
        return false;
    }
}
