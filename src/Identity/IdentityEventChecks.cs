#if DUALROSTER_TESTING
using DualRoster.Shared;
using HarmonyLib;
using TMPro;

namespace DualRoster.Identity;

internal static class IdentityEventChecks
{
    internal static void Run(UnityEngine.Transform parent)
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Identity event checks require a marked test career.");
        var first = DataTeams.Get("Siprit");
        var second = DataTeams.Get("Valtari");
        FeatureChecks.Check(first != null && second != null, "the native fixture has two known teams");
        var panel = NativeUi.Rect("DualRosterIdentityEventFixture", parent);
        var font = NativeUi.Font() ?? throw new InvalidOperationException("The fixture needs a native font.");
        var home = NativeUi.Label(panel.transform, first.Name, font);
        var away = NativeUi.Label(panel.transform, second.Name, font);
        var match = new DataMatch(first, second, null, TypeMatch.TRAINING, SeriesType.Bo3, GlobalValues.CurrentDate);

        IdentityEventTeams.Match(match, home, away);
        FeatureChecks.Check(home.text == "Team Spirit" && away.text == "Team Vitality",
            "a native match provides both original team labels in home-away order");
        FeatureChecks.Check(first.Name == "Team Siprit" && second.Id == "Valtari" && match.Team1Id == "Siprit" && match.Team2Id == "Valtari",
            "display rendering preserves the native team and match identities");

        var transfer = new ContractOffer { TeamOutput = second.Id, TeamInput = first.Id };
        IdentityEventTeams.Transfer(transfer, home, away);
        FeatureChecks.Check(home.text == "Team Vitality" && away.text == "Team Spirit",
            "a native transfer displays the selling and receiving clubs in their own order");
        var previous = home.text;
        IdentityEventTeams.Label("dual-roster-unmapped-fixture", home);
        FeatureChecks.Check(home.text == previous, "an unknown team ID preserves the native label");
        UnityEngine.Object.Destroy(panel);

        CheckPatch(typeof(ScheduleRowMini), nameof(ScheduleRowMini.Init));
        CheckPatch(typeof(WinLossPopup), nameof(WinLossPopup.Init));
        CheckPatch(typeof(VersusAnimate), nameof(VersusAnimate.Init));
        CheckPatch(typeof(TopMenuSimulation), nameof(TopMenuSimulation.Init));
        CheckPatch(typeof(TransferRow), nameof(TransferRow.Init));
        CheckPatch(typeof(TransferRowMini), nameof(TransferRowMini.Init));
        CheckPatch(typeof(SponsoredTeamPrefab), nameof(SponsoredTeamPrefab.Init));
        Plugin.Logger.LogInfo("IDENTITY EVENT CHECKS PASSED");
    }

    private static void CheckPatch(Type view, string method)
    {
        var native = AccessTools.Method(view, method);
        FeatureChecks.Check(native != null && Harmony.GetPatchInfo(native)?.Owners.Contains(Plugin.Id) == true,
            $"the native {view.Name}.{method} rendering path is patched");
    }
}
#endif
