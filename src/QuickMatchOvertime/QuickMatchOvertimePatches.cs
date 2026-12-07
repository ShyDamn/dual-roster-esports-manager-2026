using HarmonyLib;
using RoundWinners = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.QuickMatchOvertime;

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.FastSimulation))]
internal static class QuickMatchOvertimeScope
{
    [ThreadStatic] private static bool _active;
    internal static bool Active => _active;

    private static void Prefix(out bool __state)
    {
        __state = _active;
        _active = true;
    }

    private static void Finalizer(bool __state) => _active = __state;
}

[HarmonyPatch(typeof(MatchAIGenerator), nameof(MatchAIGenerator.RunSingleOvertime))]
internal static class QuickMatchOvertimePatch
{
    private static bool Prefix(MatchAIGenerator.MatchState __0, RoundWinners __1, string __2, string __3,
        bool __4, float __5, MapType __6, Side __7)
    {
        if (!QuickMatchOvertimeScope.Active || __1.Count != OvertimeRounds.RegulationRounds) return true;

        // This call uses the same native bias, side, and RNG as regulation.
        // Use a high round limit to omit the stock preselected-winner shortcut.
        var overtime = OvertimeRounds.TryPlay(__4, (round, scoreA, scoreB) =>
        {
            var side = MatchAIGenerator.SideInRound(__7, round);
            var shift = MatchOddsConfig.SideRoundShift(__6, side);
            return MatchAIGenerator.PickRoundWinner(__4, __2, __3, scoreA, scoreB, __5, int.MaxValue, shift) == __2;
        });
        if (overtime == null) return true;

        // GenerateMapStats feeds this same list into PlayRounds to account for
        // the sides, economy, tactics, and player records before any save.
        foreach (var aWon in overtime.Rounds) __1.Add(aWon ? __2 : __3);
        __0.OtScoreA = overtime.FinalPeriodA;
        __0.OtScoreB = overtime.FinalPeriodB;
        return false;
    }
}
