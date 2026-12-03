using HarmonyLib;

namespace DualRoster.SponsorObligations;

[HarmonyPatch(typeof(MapTrainingEngine), nameof(MapTrainingEngine.NextDay))]
internal static class SponsorObligationsDailyPatch
{
    private static void Postfix()
    {
        var main = GlobalValues.DataTeam;
        if (main == null) return;
        var today = SponsorObligationsService.Today;
        SponsorObligationsService.AdvanceDay(main, today);
        var academy = main.GetAcademyTeam();
        if (academy != null && !academy.IsDisbanded)
            SponsorObligationsService.AdvanceDay(academy, today);
    }
}
