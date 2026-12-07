using HarmonyLib;
using NativeMaps = Il2CppSystem.Collections.Generic.IReadOnlyList<MapType>;

namespace DualRoster.CoachStandIns;

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.FastSimulation))]
internal static class CoachQuickMatchContext
{
    [ThreadStatic] private static CoachMatchPlan? _active;

    internal static CoachMatchPlan? For(DataMatch match) => _active?.MatchId == match.Id ? _active : null;

    private static void Prefix(out CoachMatchPlan? __state)
    {
        __state = _active;
        _active = CoachMatchPlan.For(GlobalValues.CurrentMatch);
    }

    private static void Finalizer(CoachMatchPlan? __state) => _active = __state;
}

[HarmonyPatch(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.Init))]
internal static class CoachMatchPreview
{
    private static void Prefix(out CoachPlayersScope? __state) =>
        __state = CoachMatchPlan.For(GlobalValues.CurrentMatch) is { } plan ? CoachPlayersScope.ForMatch(plan) : null;
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.FillSquadColumn))]
internal static class CoachMatchPreviewPlayers
{
    private static void Prefix(PopupStartDebugMatch __instance, out CoachPlayersScope? __state) =>
        __state = CoachMatchPlan.For(__instance._currentMatch) is { } plan ? CoachPlayersScope.ForMatch(plan) : null;
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(MatchOddsCalculator), nameof(MatchOddsCalculator.BuildPlan), new[] { typeof(DataMatch), typeof(NativeMaps) })]
internal static class CoachMatchOdds
{
    private static void Prefix(DataMatch __0, out CoachPlayersScope? __state) =>
        __state = CoachQuickMatchContext.For(__0) is { } plan ? CoachPlayersScope.ForMatch(plan) : null;
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.TryResolveForfeit))]
internal static class CoachMatchForfeit
{
    private static void Prefix(DataMatch __0, out CoachPlayersScope? __state) =>
        __state = CoachQuickMatchContext.For(__0) is { } plan ? CoachPlayersScope.ForMatch(plan) : null;
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.GenerateSeriesMaps))]
internal static class CoachMatchMaps
{
    private static void Prefix(DataMatch __0, out CoachPlayersScope? __state) =>
        __state = CoachQuickMatchContext.For(__0) is { } plan ? CoachPlayersScope.ForMatch(plan) : null;
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.RecordMatchResults))]
internal static class CoachMatchStatistics
{
    private static void Prefix(DataMatch __0, out CoachPlayersScope? __state) =>
        __state = CoachQuickMatchContext.For(__0) is { } plan ? CoachPlayersScope.ForMatch(plan) : null;

    private static void Postfix(DataMatch __0) => CoachQuickMatchContext.For(__0)?.RegisterAppearance(__0);
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.RecordResults))]
internal static class CoachTournamentStatistics
{
    private static void Prefix(DataMatch __0, out CoachPlayersScope? __state) =>
        __state = CoachQuickMatchContext.For(__0) is { } plan ? CoachPlayersScope.ForMatch(plan, exposeSquad: false) : null;
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(DataStandings), nameof(DataStandings.RecordMatch))]
internal static class CoachMatchVrs
{
    private static void Prefix(DataMatch __0, out CoachPlayersScope? __state) =>
        __state = CoachQuickMatchContext.For(__0) is { } plan ? CoachPlayersScope.ForMatch(plan) : null;
    private static void Finalizer(CoachPlayersScope? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(PhysicalStatus), nameof(PhysicalStatus.SetStatus))]
internal static class CoachStandInRecovery
{
    private static void Postfix(PhysicalStatus __instance, PhysicalStatusType __0)
    {
        if (__0 == PhysicalStatusType.Active) CoachMatchPlan.PlayerRecovered(__instance);
    }
}
