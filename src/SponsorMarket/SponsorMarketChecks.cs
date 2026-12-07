#if DUALROSTER_TESTING
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.SponsorMarket;

internal static class SponsorMarketChecks
{
    internal static void Run()
    {
        var lot = DataSponsors.Get("375");
        var tymbark = DataSponsors.Get("312");
        FeatureChecks.Check(lot?.Name == "LOT Polish Airlines" && lot.Country == "Poland",
            "historical LOT sponsor keeps its ID and uses its official name and country");
        FeatureChecks.Check(tymbark?.Name == "Tymbark" && tymbark.Country == "Poland",
            "Tymbark is Polish in the native search data");
        FeatureChecks.Check(DataSponsors.Get("30")?.Name == "SteelSeries" && DataSponsors.Get("31")?.Name == "CORSAIR",
            "native sponsor names are restored in the loaded career");
        FeatureChecks.Check(DataSponsors.Get("194")?.Name == "GG.BET", "the GG.BET sponsor name now matches its logo");

        var menu = MainWindows.Instance;
        menu.SwitchWindows("sponsors");
        var market = menu._sponsors.Cast<SponsorsWindow>()._overview._sponsors;
        var panel = market._filters ?? throw new InvalidOperationException("Native sponsor filters are unavailable.");
        FeatureChecks.Check(!panel._sheet.activeInHierarchy, "the native sponsor filter sheet starts closed");
        panel._openBtn.onClick.Invoke();
        FeatureChecks.Check(panel._sheet.activeInHierarchy, "the native Filters button opens the sponsor sheet");
        var row = panel._sheet.GetComponentsInChildren<UnityEngine.RectTransform>(true).Single(control =>
            control.name == SponsorCountryFilter.ControlName);
        var picker = row.GetComponentInChildren<TMP_Dropdown>(true);
        var sheet = panel._sheet.GetComponent<RectTransform>();
        LayoutRebuilder.ForceRebuildLayoutImmediate(sheet);
        Canvas.ForceUpdateCanvases();
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(sheet, row);
        FeatureChecks.Check(row.gameObject.activeInHierarchy && bounds.size.y > 0 &&
                bounds.min.y >= sheet.rect.yMin - 1f && bounds.max.y <= sheet.rect.yMax + 1f,
            $"the country row is visible inside the native sheet ({bounds.min.y:F1}–{bounds.max.y:F1})");
        var poland = Enumerable.Range(0, picker.options.Count).Single(index =>
            picker.options[index].text is "Poland" or "Польша");
        picker.value = poland;
        FeatureChecks.Check(picker.gameObject.activeInHierarchy && CountrySpellings.SameCountry(SponsorCountryFilter.Country(panel.Values), "Poland"),
            "the stock sponsor filter sheet can select Poland");
        FeatureChecks.Check(!panel.Values.IsEmpty && panel.Values.PanelCount >= 1, "the native filter count reflects country selection");
        var results = market._sponosrs;
        var count = results?.Count ?? 0;
        FeatureChecks.Check(count > 0 && Enumerable.Range(0, count).All(index =>
                CountrySpellings.SameCountry(results![index].Country, "Poland")),
            "the native sponsor list displays only Polish sponsors");
        FeatureChecks.Check(!SponsorFilter.Matches(DataSponsors.Get("83"), panel.Values, new Il2CppStringArray(0)),
            "a foreign sponsor cannot pass the Poland filter");
        Plugin.Logger.LogInfo($"NATIVE POLISH SPONSORS: {string.Join(", ", Enumerable.Range(0, count).Select(index => results![index].Name))}");
        panel._openBtn.onClick.Invoke();
        panel._openBtn.onClick.Invoke();
        FeatureChecks.Check(row.gameObject.activeInHierarchy &&
                panel._sheet.GetComponentsInChildren<RectTransform>(true).Count(control => control.name == SponsorCountryFilter.ControlName) == 1 &&
                picker.value == poland, "reopening the native sheet keeps one country row and preserves the selected country");
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DUALROSTER_UI_SCREENSHOT")))
            UiPreviewChecks.Begin(() => VerifyReset(panel));
        else
            VerifyReset(panel);
    }

    private static void VerifyReset(SponsorFiltersPanel panel)
    {
        panel._resetBtn.onClick.Invoke();
        FeatureChecks.Check(SponsorCountryFilter.Country(panel.Values).Length == 0, "native reset clears the country filter");
        Plugin.Logger.LogInfo("SPONSOR MARKET NATIVE CHECKS PASSED");
    }
}
#endif
