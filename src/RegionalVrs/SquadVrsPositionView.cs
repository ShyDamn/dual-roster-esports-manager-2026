using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.RegionalVrs;

[HarmonyPatch(typeof(SquadWindow), nameof(SquadWindow.Renew))]
internal static class SquadVrsPositionView
{
    internal const string LabelName = "DualRosterSquadVrsPosition";
    private const int LabelWidth = 238;
    private const int LabelHeight = 20;
    private const float LabelGap = 4f;

    private static void Postfix(SquadWindow __instance)
    {
        try { Renew(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Could not show current squad VRS standings: {error.Message}"); }
    }

    internal static TMP_Text? Label(SquadWindow view) =>
        view.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(transform => transform.name == LabelName)?.GetComponentInChildren<TMP_Text>(true);

    internal static void Renew(SquadWindow view)
    {
        var button = view._moreInfoButtonText?.GetComponentInParent<Button>();
        if (button == null || view._teamName?.font is not { } font) return;

        var label = Label(view);
        var source = view._teamName.transform;
        if (label == null) label = Create(source, font);
        label.text = OrganizationVrsPositionView.BuildText(view._team);
        PlaceBesideTeamName(source, label.transform.parent.GetComponent<RectTransform>());
    }

    private static TMP_Text Create(Transform host, TMP_FontAsset font)
    {
        var background = NativeUi.Rect(LabelName, host);
        var image = background.AddComponent<Image>();
        image.color = new Color(.04f, .055f, .075f, .8f);
        image.raycastTarget = false;
        var layout = background.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;
        var rect = background.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(LabelWidth, LabelHeight);

        var text = NativeUi.Label(background.transform, UiText.T("Рейтинг VRS", "VRS standing"), font, 14, LabelHeight);
        NativeUi.Stretch(text.gameObject, 6, 0, 6, 0);
        text.enableWordWrapping = false;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSizeMin = 10;
        text.raycastTarget = false;
        return text;
    }

    private static void PlaceBesideTeamName(Transform source, RectTransform background)
    {
        if (background.parent != source) background.SetParent(source, false);
        background.anchorMin = background.anchorMax = new Vector2(1, 1);
        background.pivot = new Vector2(0, 1);
        background.anchoredPosition = new Vector2(LabelGap, 0);
        background.localRotation = Quaternion.identity;
    }
}
