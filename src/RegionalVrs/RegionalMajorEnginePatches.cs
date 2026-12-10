using HarmonyLib;
using DualRoster.CareerInvitations;

namespace DualRoster.RegionalVrs;

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList))]
internal static class RegionalMajorFillPatch
{
    private static bool Prefix(TournamentEngine __instance, DataTournament tournament)
    {
        try { return !NativeRegionalMajor.Begin(__instance, tournament); }
        catch (Exception exception)
        {
            Plugin.Logger.LogWarning($"Regional Major invitations were not created: {exception.Message}");
            return true;
        }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible))]
internal static class RegionalMajorInvitePatch
{
    private static bool Prefix(DataTournament tournament, DataTeam team, ref bool __result) =>
        RegionalMajorEligibility.AllowNative(tournament, team, ref __result);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament))]
internal static class RegionalMajorEligibilityPatch
{
    private static bool Prefix(DataTournament tournament, DataTeam team, ref bool __result) =>
        RegionalMajorEligibility.AllowNative(tournament, team, ref __result);
}

internal static class RegionalMajorEligibility
{
    internal static bool AllowNative(DataTournament tournament, DataTeam team, ref bool result)
    {
        try
        {
            if (EarlyInvites.Eligibility(tournament, team) is { } early)
            {
                result = early;
                return false;
            }
            if (NativeRegionalMajor.Invited(tournament, team) is not { } invited) return true;
            result = invited;
            return false;
        }
        catch (Exception exception)
        {
            Plugin.Logger.LogWarning($"Regional Major eligibility unavailable: {exception.Message}");
            return true;
        }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.InitializeQualification))]
internal static class RegionalMajorClosePatch
{
    private static void Prefix(DataTournament tournament)
    {
        try { NativeRegionalMajor.CloseRegistration(tournament); }
        catch (Exception exception) { Plugin.Logger.LogWarning($"Regional Major reserve selection was not applied: {exception.Message}"); }
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.Finish))]
internal static class RegionalMajorOutcomePatch
{
    private static void Prefix(DataTournament __instance)
    {
        try { NativeRegionalMajor.RecordOutcome(__instance); }
        catch (Exception exception) { Plugin.Logger.LogWarning($"Regional Major outcome was not recorded: {exception.Message}"); }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.NextDay))]
internal static class RegionalVrsMonthPatch
{
    private static void Postfix()
    {
        try { NativeRegionalMajor.RecordMonth(); }
        catch (Exception exception) { Plugin.Logger.LogWarning($"Regional VRS monthly snapshot was not recorded: {exception.Message}"); }
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.MajorSeed))]
internal static class RegionalMajorSeedScope
{
    [ThreadStatic]
    internal static IReadOnlyDictionary<string, int>? Stages;

    private static void Prefix(DataTournament __instance, out IReadOnlyDictionary<string, int>? __state)
    {
        __state = Stages;
        try { Stages = NativeRegionalMajor.SeedStages(__instance); }
        catch (Exception exception)
        {
            Stages = null;
            Plugin.Logger.LogWarning($"Regional Major seeding was not applied: {exception.Message}");
        }
    }

    private static void Finalizer(IReadOnlyDictionary<string, int>? __state) => Stages = __state;
}

[HarmonyPatch]
internal static class RegionalMajorSeedSortPatch
{
    private static System.Reflection.MethodBase TargetMethod() =>
        AccessTools.Method(AccessTools.Inner(typeof(DataTournament), "<>c"), "<MajorSeed>b__71_0",
            new[] { typeof(TeamTournamentRecord), typeof(TeamTournamentRecord) })
        ?? throw new MissingMethodException("The validated native Major seed comparator is unavailable.");

    private static bool Prefix(TeamTournamentRecord x, TeamTournamentRecord y, ref int __result)
    {
        if (RegionalMajorSeedScope.Stages is not { } stages || x == null || y == null) return true;
        var first = stages.GetValueOrDefault(x.TeamId);
        var second = stages.GetValueOrDefault(y.TeamId);
        if (first == second) return true;
        __result = second.CompareTo(first);
        return false;
    }
}
