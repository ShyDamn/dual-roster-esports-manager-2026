using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.IdentityMedia;

[HarmonyPatch(typeof(SettingsWindow), nameof(SettingsWindow.Renew))]
internal static class NativePhotoSettings
{
    internal const string ActionName = "DualRosterOfflinePhotos";

    private static void Postfix(SettingsWindow __instance)
    {
        var root = __instance.transform;
        var existing = root.Find(ActionName);
        if (!WorkshopImageRecovery.CacheAvailable)
        {
            if (existing != null) existing.gameObject.SetActive(false);
            return;
        }
        if (existing != null)
        {
            existing.gameObject.SetActive(true);
            existing.GetComponentInChildren<TMP_Text>().text = Caption();
            return;
        }

        var font = __instance._languageDropdown?.captionText?.font ?? NativeUi.Font();
        if (font == null) return;
        TMP_Text? label = null;
        var button = NativeUi.Button(root, Caption(), font, () =>
        {
            WorkshopImageRecovery.SetEnabled(!WorkshopImageRecovery.Enabled);
            if (label != null) label.text = Caption();
        });
        button.name = ActionName;
        label = button.GetComponentInChildren<TMP_Text>();
        var bounds = button.GetComponent<RectTransform>();
        bounds.anchorMin = bounds.anchorMax = bounds.pivot = Vector2.one;
        bounds.anchoredPosition = new Vector2(-16, -10);
        bounds.sizeDelta = new Vector2(315, 42);
        button.GetComponent<LayoutElement>().ignoreLayout = true;
    }

    private static string Caption() => WorkshopImageRecovery.Enabled
        ? UiText.T("Запасные фото Real images · вкл.", "Real images fallback · On")
        : UiText.T("Запасные фото Real images · выкл.", "Real images fallback · Off");
}
