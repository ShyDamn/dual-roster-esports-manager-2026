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
    private const int LabelWidth = 248;
    private const int LabelHeight = 28;

    private static void Postfix(OrganizationWindow __instance)
    {
        try { Renew(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Could not show current team VRS standings: {error.Message}"); }
    }

    internal static TMP_Text? Label(OrganizationWindow view) =>
        view.transform.Find(LabelName)?.GetComponentInChildren<TMP_Text>(true);

    internal static void Renew(OrganizationWindow view)
    {
        var label = Label(view);
        if (label == null)
        {
            if (view._nameText?.font is not { } font) return;
            label = Create(view, font);
        }

        label.text = BuildText(view._team);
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

    private static TMP_Text Create(OrganizationWindow view, TMP_FontAsset font)
    {
        var background = NativeUi.Rect(LabelName, view.transform);
        var image = background.AddComponent<Image>();
        image.color = new Color(.04f, .055f, .075f, .8f);
        image.raycastTarget = false;
        var layout = background.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;
        var rect = background.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
        rect.anchoredPosition = new Vector2(-20, -52);
        rect.sizeDelta = new Vector2(LabelWidth, LabelHeight);

        var text = NativeUi.Label(background.transform,
            UiText.T("Рейтинг VRS", "VRS standing"), font, 16, LabelHeight);
        NativeUi.Stretch(text.gameObject, 7, 1, 7, 1);
        text.enableWordWrapping = false;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSizeMin = 12;
        text.raycastTarget = false;
        return text;
    }

    private static string RegionName(VrsRegion region) => region switch
    {
        VrsRegion.Europe => UiText.T("Европа", "Europe"),
        VrsRegion.Americas => UiText.T("Америка", "Americas"),
        _ => UiText.T("Азия", "Asia")
    };
}
