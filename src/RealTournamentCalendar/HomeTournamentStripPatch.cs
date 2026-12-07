using HarmonyLib;
using NativeSchedule = Il2CppSystem.Collections.Generic.List<DataTournament>;

namespace DualRoster.RealTournamentCalendar;

[HarmonyPatch(typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.SetupTourneys))]
internal static class HomeTournamentStripPatch
{
    private static void Prefix(HomeWindow_rd2 __instance, out NativeSchedule? __state)
    {
        __state = null;
        if (__instance.nextTourneys is not { } original || GlobalValues.DataTeam is not { } club) return;
        var academy = club.GetAcademyTeam();
        var events = original.ToArray();
        var playing = events.Where(tournament => tournament != null && IsPlayingFor(tournament, club, academy))
            .OrderByDescending(tournament => tournament.State == TournamentState.InProgress).ToArray();
        if (playing.Length == 0) return;

        // The native strip has two active card positions. Keep the owned events
        // ahead of the other active entries, without reordering upcoming events.
        var playingIds = playing.Select(tournament => tournament.Id).ToHashSet(StringComparer.Ordinal);
        var ordered = new NativeSchedule();
        foreach (var tournament in playing) ordered.Add(tournament);
        foreach (var tournament in events)
            if (tournament != null && !playingIds.Contains(tournament.Id)) ordered.Add(tournament);

        __instance.nextTourneys = ordered;
        __state = original;
    }

    private static bool IsPlayingFor(DataTournament tournament, DataTeam club, DataTeam? academy) =>
        tournament.State is TournamentState.Qualification or TournamentState.InProgress &&
        (tournament.IsActiveParticipant(club.Id) || academy != null && tournament.IsActiveParticipant(academy.Id));

    private static Exception? Finalizer(HomeWindow_rd2 __instance, NativeSchedule? __state, Exception? __exception)
    {
        if (__state != null) __instance.nextTourneys = __state;
        return __exception;
    }
}
