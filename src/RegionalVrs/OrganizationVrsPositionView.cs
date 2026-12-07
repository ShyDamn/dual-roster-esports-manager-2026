using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.RegionalVrs;

[HarmonyPatch(typeof(OrganizationWindow), nameof(OrganizationWindow.Renew))]
internal static class OrganizationVrsPositionView
{
    internal const string LabelName = "DualRosterVrsPosition";
    private const int LabelWidth = 260;
    private const int LabelHeight = 20;
    private const float LabelGap = 2f;

    private static void Postfix(OrganizationWindow __instance)
    {
        try { Renew(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Could not show current team VRS standings: {error.Message}"); }
    }

    internal static TMP_Text? Label(OrganizationWindow view) =>
        view.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(transform => transform.name == LabelName)?.GetComponentInChildren<TMP_Text>(true);

    internal static void Renew(OrganizationWindow view)
    {
        var label = Label(view);
        var source = view._countryText != null ? view._countryText.transform : view._nameText?.transform;
        if (source == null) return;
        if (label == null)
        {
            if (view._nameText?.font is not { } font) return;
            label = Create(source, font);
        }

        label.text = BuildText(view._team);
        PlaceBelowCountry(source, label.transform.parent.GetComponent<RectTransform>());
    }

    internal static string BuildText(DataTeam? team)
    {
        if (team is not { IsDisbanded: false }) return UiText.T("VRS · нет активной команды", "VRS · no active team");
        var position = RegionalVrsPosition.Find(team.Id, NativeRegionalMajor.CurrentRosterTable());
        if (position is not { } value)
            return team.MainSquad is { Count: 5 }
                ? UiText.T("VRS · регион не определён", "VRS · region unavailable")
                : UiText.T("VRS · нужны пять игроков", "VRS · five players required");

        var region = RegionName(value.Region);
        return UiText.T($"VRS · Мир №{value.WorldRank} · {region} №{value.RegionalRank}",
            $"VRS · World #{value.WorldRank} · {region} #{value.RegionalRank}");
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

        var text = NativeUi.Label(background.transform, UiText.T("Рейтинг VRS", "VRS standing"), font, 15, LabelHeight);
        NativeUi.Stretch(text.gameObject, 7, 0, 7, 0);
        text.enableWordWrapping = false;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSizeMin = 10;
        text.raycastTarget = false;
        return text;
    }

    private static void PlaceBelowCountry(Transform source, RectTransform background)
    {
        if (background.parent != source) background.SetParent(source, false);
        background.anchorMin = background.anchorMax = new Vector2(0, 0);
        background.pivot = new Vector2(0, 1);
        background.anchoredPosition = new Vector2(0, -LabelGap);
        background.localRotation = Quaternion.identity;
    }

    private static string RegionName(VrsRegion region) => region switch
    {
        VrsRegion.Europe => UiText.T("Европа", "Europe"),
        VrsRegion.Americas => UiText.T("Америка", "Americas"),
        _ => UiText.T("Азия", "Asia")
    };
}
