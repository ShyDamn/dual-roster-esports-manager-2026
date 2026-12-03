#if DUALROSTER_TESTING
using TMPro;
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
        var navigation = UnityEngine.Object.FindObjectOfType<TopMenuLogoAndName>();
        FeatureChecks.Check(navigation != null && GlobalValues.DataTeam?.Id == "Siprit", "the new Team Spirit career initialized its native menu");
        FeatureChecks.Check(string.Equals(navigation._team?.text?.Trim(), "Team Spirit", StringComparison.OrdinalIgnoreCase),
            $"the native sidebar displays Team Spirit [actual={navigation._team?.text}]");
        FeatureChecks.Check(Identity.IdentityDataChecks.VerifyHomeRanking(), "the fresh career displays its native home ranking");
        Identity.IdentityEventChecks.Run(navigation.transform);
        var finances = navigation._allLeftButtons.First(button => button.name == "finances");
        var sidebar = finances.transform.parent;
        var entry = sidebar.Find(CareerClubMenu.Name);
        FeatureChecks.Check(entry != null && entry.gameObject.activeInHierarchy &&
            entry.GetSiblingIndex() == finances.transform.GetSiblingIndex() + 1,
            $"Dual Roster is directly reachable beside native Finances [entry={entry != null}, active={entry?.gameObject.activeInHierarchy}, index={entry?.GetSiblingIndex()}, finance={finances.transform.GetSiblingIndex()}]");
        var bounds = entry!.GetComponent<RectTransform>().rect.size;
        var nativeBounds = finances.GetComponent<RectTransform>().rect.size;
        FeatureChecks.Check(Vector2.Distance(bounds, nativeBounds) < 1, $"the sidebar button fits a native row [{bounds}]");
        var button = entry!.GetComponent<Button>();
        var previousLanguage = Shared.UiText.LanguageProvider;
        Shared.UiText.LanguageProvider = () => "ru";
        try
        {
            button.onClick.Invoke();
            var page = Resources.FindObjectsOfTypeAll<Canvas>().FirstOrDefault(canvas => canvas != null &&
                canvas.name == "DualRosterSeasonPanel" && canvas.gameObject.activeInHierarchy)?.transform;
            FeatureChecks.Check(page != null && page.gameObject.activeInHierarchy, "one career menu click opens the Dual Roster hub");
            Canvas.ForceUpdateCanvases();
            var menuWidth = page.GetComponent<RectTransform>().rect.width;
            FeatureChecks.Check(menuWidth > 320, $"the hub uses a screen-wide canvas [width={menuWidth}]");
            foreach (var label in new[] { "Путь в Pro League", "Кубок Bounty", "Ротация карт и буткемп", "Обязательства перед спонсорами",
                         "Академия и составы", "Набор и трансферы академии", "Прогноз на 90 дней", "Отчёт скаута", "Поездки на LAN", "Годовая выплата клубу" })
                FeatureChecks.Check(FindButton(page, label) != null, "the club hub exposes " + label);
            if (IdentityMedia.WorkshopImageRecovery.CacheAvailable)
                FeatureChecks.Check(FindButton(page, "Фото из Real images офлайн · выкл.") != null ||
                    FindButton(page, "Фото из Real images офлайн · вкл.") != null, "the hub exposes the offline photo switch for the documented installed pack");
            if (Environment.GetEnvironmentVariable("DUALROSTER_UI_SCREENSHOT") is { Length: > 0 })
            {
                UiPreviewChecks.Begin();
                Plugin.Logger.LogInfo("CLUB MENU CHECKS PASSED");
                return;
            }
            FindButton(page, "Прогноз на 90 дней")!.onClick.Invoke();
            var forecast = Resources.FindObjectsOfTypeAll<Canvas>().FirstOrDefault(canvas => canvas != null &&
                canvas.name == "DualRosterFinanceReport" && canvas.gameObject.activeInHierarchy);
            FeatureChecks.Check(forecast != null && FindButton(forecast.transform, "Прогноз на 90 дней") != null && !page.gameObject.activeSelf,
                "the forecast opens from the career hub while the native finances page is closed");
            FindButton(forecast!.transform, "Закрыть")!.onClick.Invoke();
            Identity.IdentityDataChecks.VerifyPlayerProfileHeader();
        }
        finally { Shared.UiText.LanguageProvider = previousLanguage; }
        Plugin.Logger.LogInfo("CLUB MENU CHECKS PASSED");
    }

    private static Button? FindButton(Transform root, string label) => root.GetComponentsInChildren<TextMeshProUGUI>()
        .FirstOrDefault(text => text.text == label)?.GetComponentInParent<Button>();
}
#endif
