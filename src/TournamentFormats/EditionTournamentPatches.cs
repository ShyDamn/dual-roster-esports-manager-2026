using System.Reflection;
using DualRoster.CareerInvitations;
using DualRoster.RegionalVrs;
using HarmonyLib;
using GameDate = Il2CppSystem.DateTime;
using NativeRecords = Il2CppSystem.Collections.Generic.List<TeamTournamentRecord>;
using NativeTeams = Il2CppSystem.Collections.Generic.List<DataTeam>;

namespace DualRoster.TournamentFormats;

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.Setup))]
internal static class EditionTournamentSetupPatch
{
    private static void Postfix(DataTournament __instance)
    {
        try { EditionFormat.ForTournament(__instance)?.Apply(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Tournament format setup failed for {__instance.Id}: {error.Message}"); }
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.ParticipantCountTarget), MethodType.Getter)]
internal static class EditionTournamentFieldSizePatch
{
    private static void Postfix(DataTournament __instance, ref int __result)
    {
        if (EditionFormat.Active(__instance) is { } format) __result = format.FieldSize;
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.DateStart), MethodType.Getter)]
internal static class EditionTournamentDatePatch
{
    private static void Postfix(DataTournament __instance, ref GameDate __result)
    {
        if (EditionFormat.Active(__instance) is { } format) __result = format.Start(__instance);
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.DefaultSeed))]
internal static class EditionTournamentSeedScope
{
    [ThreadStatic]
    internal static DataTournament? Tournament;

    private static void Prefix(DataTournament __instance, out DataTournament? __state)
    {
        __state = Tournament;
        Tournament = EditionFormat.Active(__instance)?.DirectSeeds > 0 ? __instance : null;
    }

    private static void Finalizer(DataTournament? __state) => Tournament = __state;
}

[HarmonyPatch(typeof(Stage), nameof(Stage.AddAllParticipants))]
internal static class EditionTournamentOpeningFieldPatch
{
    private static bool Prefix(Stage __instance, ref NativeRecords __0)
    {
        if (EditionFormat.IsRoundRobin(__instance))
        {
            EditionStageRules.EnterLeague(__instance, __0);
            return false;
        }
        if (EditionTournamentSeedScope.Tournament is not { } tournament ||
            EditionFormat.Active(tournament) is not { } format ||
            tournament.CurrentStageIndex != 0 || __0.Count <= format.DirectSeeds) return true;

        var snapshot = EarlyInvites.FrozenAiOrder(tournament);
        var ordered = __0.ToArray().OrderBy(record => Seed(record, snapshot)).ThenBy(record => record.TeamId, StringComparer.Ordinal).ToArray();
        var direct = new NativeRecords();
        var opening = new NativeRecords();
        for (var index = 0; index < ordered.Length; index++)
        {
            var record = ordered[index];
            record.StartSeed = ordered.Length - index;
            if (index < format.DirectSeeds)
            {
                record.StartSeed += TeamTournamentRecord.InviteSeedBase;
                if (tournament.Participants.TryGetValue(record.TeamId, out var entry)) entry.EntryState = TournamentEntryState.Stage2;
                direct.Add(record);
            }
            else opening.Add(record);
        }

        var next = tournament.Stages[1];
        if (EditionFormat.IsKrakowGroups(next)) next.RegisterParticipants(direct);
        else next.AddStartParticipants(direct);
        __0 = opening;
        return true;
    }

    private static int Seed(TeamTournamentRecord record, IReadOnlyDictionary<string, int>? snapshot)
    {
        if (snapshot?.TryGetValue(record.TeamId, out var seed) == true && seed >= 0) return seed;
        var rank = record.Team == null ? 0 : DataTeams.GetFullSquadERSPlace(record.Team);
        return rank > 0 ? rank : int.MaxValue;
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.MoveToNextStage))]
internal static class EditionTournamentGroupSeedingPatch
{
    private static void Postfix(DataTournament __instance)
    {
        if (__instance.Stages is not { Count: 3 } stages || __instance.CurrentStageIndex != 1 ||
            !EditionFormat.IsKrakow(stages[0]) || !EditionFormat.IsKrakowGroups(stages[1])) return;
        var groups = stages[1];
        groups.SetupFirsBucket();
    }
}

[HarmonyPatch]
internal static class EditionRegionalFieldScope
{
    [ThreadStatic]
    internal static HashSet<string>? EligibleIds;

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredList));
        yield return AccessTools.Method(typeof(TournamentEngine), nameof(TournamentEngine.FillRegisteredListWithQualifications));
        yield return AccessTools.Method(typeof(TournamentEngine), nameof(TournamentEngine.InitializeQualification));
    }

    private static void Prefix(DataTournament __0, out HashSet<string>? __state)
    {
        __state = EligibleIds;
        if (EditionFormat.IsRegional(__0) && EditionFormat.Active(__0) != null)
            EligibleIds ??= NativeRegionalMajor.CurrentRosterTable().Where(team => team.Region == VrsRegion.Europe)
                .Select(team => team.Id).ToHashSet(StringComparer.Ordinal);
        else EligibleIds = null;
    }

    private static void Finalizer(HashSet<string>? __state) => EligibleIds = __state;

    internal static bool InEurope(DataTeam? team) => team?.MainSquad is { Count: 5 } players &&
        VrsRegions.ForLineup(players.ToArray().Select(id => DataPlayers.Get(id)?.Country)) == VrsRegion.Europe;
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.GetAvailableTeams))]
internal static class EditionRegionalAvailableTeamsPatch
{
    private static void Postfix(NativeTeams __result)
    {
        if (EditionRegionalFieldScope.EligibleIds is not { } eligible || __result == null) return;
        for (var index = __result.Count - 1; index >= 0; index--)
            if (!eligible.Contains(__result[index].Id)) __result.RemoveAt(index);
    }
}

[HarmonyPatch]
internal static class EditionRegionalEligibilityPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(TournamentEngine), nameof(TournamentEngine.CanParticipateInTournament));
        yield return AccessTools.Method(typeof(TournamentEngine), nameof(TournamentEngine.IsTeamInviteEligible));
    }

    private static void Postfix(DataTournament __0, DataTeam __1, ref bool __result)
    {
        if (!__result || !EditionFormat.IsRegional(__0)) return;
        var roster = __1 ?? GlobalValues.DataTeam;
        __result = roster != null && (Rules.Registered(__0, roster) || EditionRegionalFieldScope.InEurope(roster));
    }
}
