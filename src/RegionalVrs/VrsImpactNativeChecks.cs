#if DUALROSTER_TESTING
using DualRoster.CoreBuyout;
using NativeTeams = Il2CppSystem.Collections.Generic.IReadOnlyList<DataTeam>;

namespace DualRoster.RegionalVrs;

internal static class VrsImpactNativeChecks
{
    internal static void Run()
    {
        double winner = 1300, loser = 1950;
        var preview = VrsModel.WinnerDelta(winner, loser, 1);
        VrsModel.SingleMatch(ref winner, ref loser, 1);
        FeatureChecks.Check(preview > 34 && Math.Abs(winner - 1300 - preview) < .0001 &&
            Math.Abs(1950 - loser - preview) < .0001, "the native preview matches the head-to-head settlement");

        var recordedBefore = ApplyRankedVrsImpact.MatchUpdates;
        DataStandings.RecomputeAll(DataTeams.List.Cast<NativeTeams>(), GlobalValues.CurrentDate);
        FeatureChecks.Check(ApplyRankedVrsImpact.MatchUpdates > recordedBefore,
            "the normal global ranking recompute uses the head-to-head patch");

        var seller = DataTeams.ERSTable().ToArray().First(team => team != null && !Rules.IsPlayerTeam(team) &&
            !team.IsAcademy && !team.IsDisbanded && CoreBuyoutForecast.Cores(team).Count > 0 &&
            RosterBuyout.CanBid(team));
        RosterBuyoutWindow.Open(seller);
        FeatureChecks.Check(RosterBuyoutWindow.IsOpen && RosterBuyoutWindow._chosen?.Count == 3,
            "the native buyout window opens on a suggested three-player core");
        var selected = new List<string>();
        foreach (var id in RosterBuyoutWindow._chosen) selected.Add(id);
        FeatureChecks.Check(CoreBuyoutSelection.Retained(selected, CoreBuyoutForecast.Cores(seller)) >= 3,
            "the selected players share the same ranked lineup");
        RosterBuyoutWindow.Close();
        Plugin.Logger.LogInfo($"VRS IMPACT AND CORE BUYOUT CHECKS PASSED: upset={preview:F2}, seller={seller.Name}.");
    }
}
#endif
