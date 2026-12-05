#if DUALROSTER_TESTING
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.ClubManagement;

internal static class ClubMenuChecks
{
    internal static bool HasHomeRanking()
    {
        var home = UnityEngine.Object.FindObjectOfType<HomeWindow_rd2>();
        return home != null && home.sortedTeams is { Count: > 15 } && home.ranks is { Length: > 0 } &&
            home.additionalRanks is { Length: > 0 } && home.ranks[0]?.nameTxt != null;
    }

    internal static void Run()
    {
        NativeFinanceChecks.Run();
        var navigation = UnityEngine.Object.FindObjectOfType<TopMenuLogoAndName>();
        var team = GlobalValues.DataTeam;
        FeatureChecks.Check(navigation != null && team?.Id is "Siprit" or "Spirit", "the new Team Spirit career initialized its native menu");
        FeatureChecks.Check(string.Equals(navigation._team?.text?.Trim(), "Team Spirit", StringComparison.OrdinalIgnoreCase),
            $"the native sidebar displays Team Spirit [actual={navigation._team?.text}]");
        if (team.Id == "Siprit")
        {
            FeatureChecks.Check(Identity.IdentityDataChecks.VerifyHomeRanking(), "the fresh career displays its native home ranking");
            Identity.IdentityEventChecks.Run(navigation.transform);
        }

        var finances = navigation._allLeftButtons.First(button => button.name == "finances");
        FeatureChecks.Check(finances.transform.parent.Find("DualRosterClubMenu") == null,
            "the career sidebar has no separate mod hub");
        finances.onClick.Invoke();
        Click("NativeFinanceTab");
        Click("NativeFinanceForecastTab");
        var forecast = GameObject.Find("NativeFinanceForecastView");
        FeatureChecks.Check(forecast != null && forecast.GetComponentInParent<FinancesStickersSection>() != null &&
            forecast.GetComponent<Canvas>() == null, "the native Finance page draws the 90-day forecast");
        Click("NativeFinanceAcademyBudget");
        FeatureChecks.Check(GameObject.Find("NativeFinanceForecastView") != null, "the forecast renders the selected academy budget");
        var section = forecast.GetComponentInParent<FinancesStickersSection>();
        section.ShowStickers();
        FeatureChecks.Check(GameObject.Find("NativeFinancePage") == null, "native Digital Goods closes the report content");
        Click("NativeFinanceTab");
        Click("NativeFinanceForecastTab");
        if (Environment.GetEnvironmentVariable("DUALROSTER_UI_SCREENSHOT") is { Length: > 0 })
            UiPreviewChecks.Begin(() => FeatureChecks.Check(GameObject.Find("NativeFinanceForecastView") != null,
                "the finance forecast remained open for the screenshot"));
        Plugin.Logger.LogInfo("CLUB MENU CHECKS PASSED");
    }

    private static void Click(string name)
    {
        var button = GameObject.Find(name)?.GetComponent<Button>();
        FeatureChecks.Check(button != null && button.interactable, "the active window contains " + name);
        button.onClick.Invoke();
    }
}
#endif
