using HarmonyLib;
using DualRoster.Shared;
using NativeTeams = Il2CppSystem.Collections.Generic.List<DataTeam>;
using NativeSeeds = Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>;

namespace DualRoster.NationalWorldCup;

internal static class NationalWorldCupPolicy
{
    internal static bool IsNewFormatEvent(DataTournament? tournament) => tournament != null &&
        (NationalTeamSelection.IsEvent(tournament.CupId, tournament.Name) ||
         NationalTeamSelection.IsEvent(tournament.Id, tournament.Name));

    internal static string? RegistrationRestriction(DataTournament? tournament, DataTeam? team)
    {
        if (IsNewFormatEvent(tournament))
            return team != null && !Rules.Registered(tournament!, team)
                ? UiText.T("В ENC играют сборные. Клуб получает запрос на отпуск вызванных игроков по почте.",
                    "National teams compete at ENC. Clubs receive player release requests in the inbox.")
                : null;
        var duty = NationalTeamsRuntime.ConflictingDuty(tournament, team);
        return duty == null ? null : UiText.T(
            $"Игроки этого состава вызваны на {duty.Name}. Подайте заявку на турнир без пересечения дат.",
            $"Players from this squad are on duty at {duty.Name}. Enter an event with different dates.");
    }

    internal static bool CanRegister(DataTournament? tournament, DataTeam? team) =>
        IsNation(team?.Id) && IsNewFormatEvent(tournament) && Rules.Registered(tournament!, team);

    internal static bool IsNation(string? id) => id?.StartsWith("dr-enc-nation-", StringComparison.Ordinal) == true;
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament))]
internal static class NationalWorldCupParticipationPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(DataTournament tournament, DataTeam team, ref bool __result)
    {
        if (!NationalWorldCupPolicy.IsNewFormatEvent(tournament) && !NationalWorldCupPolicy.IsNation(team?.Id) &&
            NationalTeamsRuntime.ConflictingDuty(tournament, team ?? GlobalValues.DataTeam) == null) return true;
        __result = NationalWorldCupPolicy.CanRegister(tournament, team);
        return false;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible))]
internal static class NationalWorldCupInvitationPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(DataTournament tournament, DataTeam team, ref bool __result)
    {
        if (!NationalWorldCupPolicy.IsNewFormatEvent(tournament) && !NationalWorldCupPolicy.IsNation(team?.Id) &&
            NationalTeamsRuntime.ConflictingDuty(tournament, team ?? GlobalValues.DataTeam) == null) return true;
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.TryRegisterPlayer))]
internal static class NationalWorldCupNoOverlapPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(DataTournament tournament, DataTeam team, ref TournamentRegistration __result)
    {
        if (NationalTeamsRuntime.ConflictingDuty(tournament, team ?? GlobalValues.DataTeam) == null) return true;
        __result = TournamentRegistration.Refused;
        return false;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList))]
internal static class NationalWorldCupFillPatch
{
    private static bool Prefix(DataTournament tournament) => !NationalWorldCupPolicy.IsNewFormatEvent(tournament);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredListWithQualifications))]
internal static class NationalWorldCupQualifierFillPatch
{
    private static bool Prefix(DataTournament tournament) => !NationalWorldCupPolicy.IsNewFormatEvent(tournament);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.InitializeQualification))]
internal static class NationalWorldCupQualificationClosePatch
{
    private static bool Prefix(DataTournament tournament)
    {
        if (!NationalWorldCupPolicy.IsNewFormatEvent(tournament) || tournament.State != TournamentState.Qualification) return true;
        NationalTeamsRuntime.CloseRegistration(tournament);
        return false;
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.DefaultSeed))]
internal static class NationalWorldCupSeedPatch
{
    private static void Prefix(DataTournament __instance, NativeSeeds __0)
    {
        if (!NationalWorldCupPolicy.IsNewFormatEvent(__instance) || __0 == null || __instance.Participants == null) return;
        // Native Seed supplies every registration, including the national play-in losers kept for the archive.
        for (var index = __0.Count - 1; index >= 0; index--)
        {
            var id = __0[index]?.TeamId;
            if (!NationalWorldCupPolicy.IsNation(id) || !__instance.Participants.TryGetValue(id!, out var participant) ||
                !participant.IsActive) __0.RemoveAt(index);
        }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.NextDay))]
internal static class NationalWorldCupDayPatch
{
    private static void Prefix() => NationalTeamsRuntime.OnDay();
}

[HarmonyPatch(typeof(TournamentOverview), nameof(TournamentOverview.SetupMainInfo))]
internal static class NationalWorldCupOverviewPatch
{
    private static void Prefix() => NationalTeamsRuntime.RestoreAppearances();
}

[HarmonyPatch(typeof(ImageLoader), nameof(ImageLoader.Init))]
internal static class NationalWorldCupFlagPatch
{
    private static void Postfix(ImageLoader __instance, string id, ImageLoaderType type)
    {
        if (type != ImageLoaderType.TEAM || !NationalWorldCupPolicy.IsNation(id) ||
            DataTeams.Get(id)?.Country is not { Length: > 0 } country ||
            CountriesDatabase.Instance?.Countries is not { } countries) return;
        foreach (var entry in countries)
        {
            if (entry?.Name != country || entry.Flag == null) continue;
            __instance.ApplySprite(entry.Flag);
            return;
        }
    }
}

[HarmonyPatch(typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.Renew))]
internal static class NationalWorldCupHomePatch
{
    private static void Prefix() => NationalTeamsRuntime.RestoreAppearances();
}

[HarmonyPatch(typeof(DataTournaments), nameof(DataTournaments.ResetInternal))]
internal static class NationalWorldCupResetPatch
{
    private static void Prefix() => NationalTeamsRuntime.ResetAppearances();
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.GetAvailableTeams))]
internal static class NationalWorldCupAvailabilityPatch
{
    private static void Postfix(NativeTeams __result)
    {
        if (__result == null) return;
        for (var index = __result.Count - 1; index >= 0; index--)
            if (NationalWorldCupPolicy.IsNation(__result[index]?.Id)) __result.RemoveAt(index);
    }
}

[HarmonyPatch(typeof(DataStandings), nameof(DataStandings.RecordMatch))]
internal static class NationalWorldCupStandingsMatchPatch
{
    private static bool Prefix(DataMatch __0) => __0 == null ||
        !(NationalWorldCupPolicy.IsNation(__0.Team1Id) || NationalWorldCupPolicy.IsNation(__0.Team2Id));
}

[HarmonyPatch(typeof(DataStandings), nameof(DataStandings.RecordEvent))]
internal static class NationalWorldCupStandingsEventPatch
{
    private static bool Prefix(DataTournament __0) => !NationalWorldCupPolicy.IsNewFormatEvent(__0);
}
