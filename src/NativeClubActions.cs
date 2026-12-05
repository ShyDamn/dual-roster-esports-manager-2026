using DualRoster.MapRotation;
using DualRoster.Shared;
using DualRoster.SponsorObligations;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

internal static class NativeClubActions
{
    internal const string MapAction = "DualRosterMapTrainingActions";
    internal const string SponsorAction = "DualRosterSponsorActions";

    internal static void Add(TopMenu? menu, string id, string caption, Action action)
    {
        if (menu == null || menu._topbuttons == null) return;
        var existing = menu.transform.Find(id);
        if (existing != null)
        {
            existing.GetComponentInChildren<TMP_Text>().text = caption;
            return;
        }
        var template = menu._topbuttons.ToArray().FirstOrDefault(button => button != null &&
            button.GetComponentInChildren<TMP_Text>(true)?.font != null);
        if (template == null) return;

        var button = NativeUi.StyledButton(template, menu.transform, caption, action, 40);
        button.name = id;
        var layout = button.GetComponent<LayoutElement>();
        layout.ignoreLayout = true;
        var bounds = button.GetComponent<RectTransform>();
        bounds.anchorMin = bounds.anchorMax = bounds.pivot = new Vector2(1, 1);
        bounds.anchoredPosition = new Vector2(-16, 0);
        bounds.sizeDelta = new Vector2(260, 40);
    }
}

[HarmonyPatch(typeof(TrainingWindow), nameof(TrainingWindow.Renew))]
internal static class NativeMapTrainingActionsPatch
{
    private static void Postfix(TrainingWindow __instance) => NativeClubActions.Add(__instance._topMenu,
        NativeClubActions.MapAction, UiText.T("Ротация и буткемп", "Map rotation and bootcamp"),
        () => MapRotationPanel.Show(__instance.transform));
}

[HarmonyPatch(typeof(SponsorsWindow), nameof(SponsorsWindow.Renew))]
internal static class NativeSponsorActionsPatch
{
    private static void Postfix(SponsorsWindow __instance) => NativeClubActions.Add(__instance._topMenu,
        NativeClubActions.SponsorAction, UiText.T("Обязательства", "Sponsor obligations"),
        () => SponsorObligationsPanel.Show(__instance.transform));
}
