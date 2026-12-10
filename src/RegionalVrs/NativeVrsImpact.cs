using DualRoster.Shared;
using HarmonyLib;
using UnityEngine;

namespace DualRoster.RegionalVrs;

[HarmonyPatch(typeof(VrsModel), nameof(VrsModel.SingleMatch))]
internal static class ApplyRankedVrsImpact
{
#if DUALROSTER_TESTING
    internal static int MatchUpdates { get; private set; }
#endif

    private static bool Prefix(ref double __0, ref double __1, double __2)
    {
#if DUALROSTER_TESTING
        MatchUpdates++;
#endif
        HeadToHeadVrs.Apply(ref __0, ref __1, __2);
        return false;
    }
}

[HarmonyPatch(typeof(VrsModel), nameof(VrsModel.WinnerDelta))]
internal static class PreviewRankedVrsImpact
{
    private static bool Prefix(double __0, double __1, double __2, ref double __result)
    {
        __result = HeadToHeadVrs.WinnerDelta(__0, __1, __2);
        return false;
    }
}

[HarmonyPatch(typeof(MatchERSDetails), nameof(MatchERSDetails.FillInfoCard))]
internal static class VrsImpactExplanation
{
    private static void Postfix(Transform __0, EmailCardKit __1)
    {
        var upset = Math.Round(HeadToHeadVrs.WinnerDelta(1300, 1950, 1));
        var expected = Math.Round(HeadToHeadVrs.WinnerDelta(1950, 1300, 1));
        MatchERSDetails.InfoParagraph(__1, __0, UiText.T(
            $"Матч с сильным соперником стоит больше. При полном весе серии победа состава с 1300 над составом с 1950 даёт около +{upset} VRS, фаворит теряет столько же. В обратном случае выигрыш фаворита — около +{expected}. Вес серии задаёт турнир. Место зависит и от результатов остальных команд.",
            $"A stronger opponent is worth more. At full series weight, a 1300 roster beating a 1950 roster gains about +{upset} VRS and the favorite loses the same amount. A win by the favorite is worth about +{expected}. The event determines the weight. Other teams' results also affect your position."));
    }
}
