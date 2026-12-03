using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace DualRoster.MapRotation;

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CreateNewMapPool))]
internal static class ScheduledMapPoolPatch
{
    private static bool Prefix()
    {
        MapRotationService.ApplyDue();
        return !MapRotationService.HoldsNativeRotation();
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents))]
internal static class MapCalendarPatch
{
    private static void Prefix() => MapRotationService.ApplyDue();
}

[HarmonyPatch(typeof(MatchVetoBuilder), nameof(MatchVetoBuilder.Build))]
internal static class EventMapPoolPatch
{
    private static void Prefix(DataMatch __0, out Il2CppStructArray<MapType>? __state) =>
        __state = Begin(__0);

    internal static Il2CppStructArray<MapType>? Begin(DataMatch match)
    {
        var plan = MapRotationService.State()?.Rotation;
        if (plan == null || match == null || string.IsNullOrEmpty(match.TournamentId) ||
            DataTournaments.Get(match.TournamentId) is not { } tournament ||
            !plan.UsesPreviousPool(new DateTime(tournament.DateStart.Ticks), MapRotationService.Today) ||
            !MapRotationService.ActivePool.SequenceEqual(plan.After)) return null;
        var previous = GlobalValues.MapPool;
        GlobalValues.MapPool = MapRotationService.ToNative(plan.Before);
        return previous;
    }

    internal static Exception? Finalizer(Exception? __exception, Il2CppStructArray<MapType>? __state)
    {
        if (__state != null) GlobalValues.MapPool = __state;
        return __exception;
    }
}

[HarmonyPatch(typeof(MatchOddsCalculator), nameof(MatchOddsCalculator.BuildPlan),
    typeof(DataMatch), typeof(Il2CppSystem.Collections.Generic.IReadOnlyList<MapType>))]
internal static class EventMapOddsPatch
{
    private static void Prefix(DataMatch __0, out Il2CppStructArray<MapType>? __state) => __state = EventMapPoolPatch.Begin(__0);

    private static Exception? Finalizer(Exception? __exception, Il2CppStructArray<MapType>? __state) =>
        EventMapPoolPatch.Finalizer(__exception, __state);
}

[HarmonyPatch(typeof(MapTrainingEngine), nameof(MapTrainingEngine.NextDay))]
internal static class MainMapTrainingScopePatch
{
    [ThreadStatic] internal static string? CampTeamId;

    private static void Prefix()
    {
        var main = GlobalValues.DataTeam;
        CampTeamId = main != null && MapRotationService.CanTrainToday(main) ? main.Id : null;
    }

    private static Exception? Finalizer(Exception? __exception)
    {
        CampTeamId = null;
        if (__exception != null || GlobalValues.DataTeam is not { } main) return __exception;
        MapRotationService.TrainToday(main);
        if (main.GetAcademyTeam() is { } academy) MapRotationService.TrainToday(academy);
        return null;
    }
}

[HarmonyPatch(typeof(MapTrainingEngine), nameof(MapTrainingEngine.GetEffectiveTrainingMaps))]
internal static class CampTrainingMapPatch
{
    private static void Postfix(DataTeam __0, ref Il2CppSystem.Collections.Generic.List<MapType> __result)
    {
        if (MainMapTrainingScopePatch.CampTeamId is { } id && __0?.Id == id)
            __result = new Il2CppSystem.Collections.Generic.List<MapType>();
    }
}
