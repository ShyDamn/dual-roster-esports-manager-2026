using HarmonyLib;

namespace DualRoster.RegionalVrs;

internal static class MajorAttendance
{
    internal static DateTime FirstMatchDay(DataTournament major, DataTeam team)
    {
        var first = new DateTime(major.DateStart.Ticks).Date;
        var stage = NativeRegionalMajor.EntrySeat(major, team)?.Stage ?? 1;
        var stages = major.Stages;
        if (stage <= 1 || stages == null || stages.Count < stage) return first;
        var firstBucket = stages[stage - 1].GetStageBucket(0, 0);
        if (firstBucket != null && firstBucket.DateTime.Ticks >= major.DateStart.Ticks &&
            firstBucket.DateTime.Ticks <= major.DateEnd.Ticks)
            return new DateTime(firstBucket.DateTime.Ticks).Date;
        for (var index = 0; index < stage - 1; index++)
            first = first.AddDays(stages[index].Duration);
        return first;
    }

    internal static DateTime ArrivalDay(DataTournament major, DataTeam team) =>
        FirstMatchDay(major, team).AddDays(major.IsLan ? -1 : 0);

    internal static DataTournament? ConflictingTournament(DataTournament major, DataTeam team)
    {
        var from = ArrivalDay(major, team);
        var through = new DateTime(major.DateEnd.Ticks).Date;
        var today = GlobalValues.CurrentDate;
        return DataTournaments.GetByDateRange(today, major.DateEnd.AddDays(1), null).ToArray()
            .FirstOrDefault(other => other != null && other.Id != major.Id &&
                other.State is TournamentState.Registration or TournamentState.Qualification or TournamentState.InProgress &&
                other.IsActiveParticipant(team.Id) && Overlaps(other, team, from, through));
    }

    private static bool Overlaps(DataTournament other, DataTeam team, DateTime from, DateTime through)
    {
        if (new DateTime(other.DateEnd.Ticks).Date < from) return false;
        var first = other.Tier == TournamentType.Major ? ArrivalDay(other, team) : new DateTime(other.DateStart.Ticks).Date;
        return first <= through;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.TryRegisterPlayer))]
internal static class MajorRegistrationCalendarPatch
{
    private static bool Prefix(TournamentEngine __instance, DataTournament __0, DataTeam __1, ref TournamentRegistration __result)
    {
        if (__0 is not { Tier: TournamentType.Major } || !Rules.IsPlayerTeam(__1)) return true;
        if (Rules.CannotEnter(__0, __1) == null) __instance.RegisterPlayer(__0, __1);
        __result = Rules.Registered(__0, __1) ? TournamentRegistration.Registered : TournamentRegistration.Refused;
        return false;
    }
}
