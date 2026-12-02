using HarmonyLib;
using DualRoster.Shared;
using Il2CppList = Il2CppSystem.Collections.Generic.List<DataMatch>;

namespace DualRoster.RosterRules;

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ProcessAIMatches))]
internal static class TournamentRosterAIBatchPatch
{
    private static void Prefix(MatchesEngine __instance, Il2CppList __0)
    {
        if (__0 == null) return;
        var count = __0.Count;
        for (var i = 0; i < count; i++)
        {
            var match = __0[i];
            if (match == null || match.IsMatchOver || MatchesEngine.IsOurMatch(match)) continue;
            if (DataTournaments.Get(match.TournamentId) is not { } tournament || PlayerTeam(match) is not { } team ||
                TournamentRosterRuleService.GetSubmission(tournament, team) is not { Locked: true }) continue;

            // The native batch inlines the single-match simulation. Reuse that verified
            // synchronous path so the temporary registered lineup is restored per match.
            __instance.ProccesAIMatch(match, true);
        }
    }

    internal static DataTeam? PlayerTeam(DataMatch match)
    {
        var main = GlobalValues.DataTeam;
        if (main == null) return null;
        if (match.Team1Id == main.Id || match.Team2Id == main.Id) return main;
        var academy = main.GetAcademyTeam();
        return academy != null && (match.Team1Id == academy.Id || match.Team2Id == academy.Id) ? academy : null;
    }
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ProccesAIMatch))]
internal static class TournamentRosterSingleAIPatch
{
    private static void Prefix(DataMatch __0,
        out TemporarySquadScope<Il2CppSystem.Collections.Generic.List<string>>? __state)
    {
        __state = null;
        if (__0 == null || __0.IsMatchOver || MatchesEngine.IsOurMatch(__0) ||
            DataTournaments.Get(__0.TournamentId) is not { } tournament ||
            TournamentRosterAIBatchPatch.PlayerTeam(__0) is not { } team ||
            TournamentRosterRuleService.GetSubmission(tournament, team) is not { Locked: true }) return;

        if (!TournamentRosterRuleService.TryBuildLockedAiLineup(tournament, team,
                out var lineup, out var willForfeit, out var reason)) return;
        __state = TournamentRosterRuleService.BeginAiSimulationScope(__0, team, lineup);
        if (__state == null) return;

        var live = TournamentRosterRuleService.MainSquadIds(team);
        var usesSub = TournamentRosterRuleService.GetSubmission(tournament, team)?.EmergencySubstitutePlayerId is { } sub &&
            lineup.Contains(sub, StringComparer.Ordinal);
        if (willForfeit || usesSub || !live.SequenceEqual(lineup, StringComparer.Ordinal))
        {
            var title = UiText.T("Зафиксированная заявка применяется к симуляции", "Locked roster applied to simulation");
            var detail = willForfeit
                ? reason ?? UiText.T("Пятёрку нельзя выставить; нативный движок разрешит техническое поражение.", "The lineup cannot field five; the native engine will resolve the forfeit.")
                : usesSub
                    ? UiText.T("Используется заранее заявленный экстренный запасной.", "The predeclared emergency substitute is being used.")
                    : UiText.T("В этой AI симуляции используется сохранённая турнирная пятёрка.", "This AI simulation uses the saved tournament five.");
            try { PopupCreator.Instance?.ShowNotification(title, detail); }
            catch (Exception e) { Plugin.Logger.LogWarning($"Roster simulation notice failed: {e.Message}"); }
        }
    }

    private static Exception? Finalizer(Exception? __exception,
        TemporarySquadScope<Il2CppSystem.Collections.Generic.List<string>>? __state)
    {
        try { __state?.Dispose(); }
        catch (Exception restoreError)
        {
            Plugin.Logger.LogError($"Temporary tournament roster could not be restored: {restoreError}");
            return __exception ?? restoreError;
        }
        return __exception;
    }
}
