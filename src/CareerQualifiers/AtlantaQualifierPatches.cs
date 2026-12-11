using HarmonyLib;
using GameDate = Il2CppSystem.DateTime;

namespace DualRoster.CareerQualifiers;

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.DateStart), MethodType.Getter)]
internal static class AtlantaQualifierStartPatch
{
    private static bool Prefix(DataTournament __instance, ref GameDate __result)
    {
        if (AtlantaQualifierFormat.Plan(AtlantaQualifierFormat.GetRole(__instance)) is not { } plan) return true;
        __result = new GameDate(2026, 2, plan.Waves[0].Day);
        return false;
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.DateRegistration), MethodType.Getter)]
internal static class AtlantaQualifierRegistrationDatePatch
{
    private static bool Prefix(DataTournament __instance, ref GameDate __result)
    {
        if (AtlantaQualifierFormat.Plan(AtlantaQualifierFormat.GetRole(__instance)) == null) return true;
        __result = AtlantaQualifierFormat.InviteDay;
        return false;
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.DateQualification), MethodType.Getter)]
internal static class AtlantaQualifierLockDatePatch
{
    private static bool Prefix(DataTournament __instance, ref GameDate __result)
    {
        var role = AtlantaQualifierFormat.GetRole(__instance);
        if (role is not (AtlantaQualifierRole.Open or AtlantaQualifierRole.Closed)) return true;
        __result = new GameDate(2026, 2, role == AtlantaQualifierRole.Open ? 6 : 9);
        return false;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament))]
internal static class AtlantaQualifierEligibilityPatch
{
    private static bool Prefix(DataTournament __0, DataTeam __1, ref bool __result) => Apply(__0, __1, false, ref __result);

    internal static bool Apply(DataTournament tournament, DataTeam team, bool invitation, ref bool result)
    {
        if (AtlantaQualifierRuntime.Eligibility(tournament, team, invitation) is not { } allowed) return true;
        result = allowed;
        return false;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible))]
internal static class AtlantaQualifierInvitePatch
{
    private static bool Prefix(DataTournament __0, DataTeam __1, ref bool __result) =>
        AtlantaQualifierEligibilityPatch.Apply(__0, __1, true, ref __result);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList))]
internal static class AtlantaQualifierFillPatch
{
    private static bool Prefix(DataTournament __0) => !AtlantaQualifierRuntime.Manages(__0);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.InitializeQualification))]
internal static class AtlantaQualifierClosePatch
{
    private static void Prefix(DataTournament __0) => AtlantaQualifierRuntime.CloseRegistration(__0);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents))]
internal static class AtlantaQualifierNoticePatch
{
    private static void Prefix()
    {
        try { AtlantaQualifierRuntime.CaptureSnapshot(); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Atlanta qualification standings could not be saved: {error.Message}"); }
    }

    private static void Postfix(TournamentEngine __instance)
    {
        var date = GlobalValues.CurrentDate;
        if (date.Year != 2026) return;
        try
        {
            if (date.Month == 2 && date.Day is >= 2 and <= 9)
                AtlantaQualifierRuntime.SendAvailableNotices(__instance, AtlantaQualifierFormat.Find(AtlantaQualifierRole.Closed));
            if (date.Month is 4 or 5)
                AtlantaQualifierRuntime.SendAvailableNotices(__instance, AtlantaQualifierFormat.Find(AtlantaQualifierRole.Lan));
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"Atlanta qualification notice could not be sent: {error.Message}"); }
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.Finish))]
internal static class AtlantaQualifierFinishPatch
{
    private static void Postfix(DataTournament __instance)
    {
        try { AtlantaQualifierRuntime.NotifyNext(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Atlanta qualification notice could not be sent: {error.Message}"); }
    }
}
