using DualRoster.Bounty;
using DualRoster.OpenCups;
using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

internal static class NativeTournamentExtras
{
    private const string ContainerName = "DualRosterTournamentExtras";

    internal static void Attach(Tournaments page)
    {
        if (page == null || page.transform == null || page.transform.Find(ContainerName) != null) return;
        var font = page._monthTxt != null ? page._monthTxt.font : NativeUi.Font();
        if (font == null) return;

        GameObject? container = null;
        try
        {
            container = NativeUi.Row(page.transform, ContainerName, 48);
            var layout = container.GetComponent<LayoutElement>();
            layout.ignoreLayout = true;
            var rect = container.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.one;
            rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-24, -96);
            rect.sizeDelta = new Vector2(500, 48);

            var row = container.GetComponent<HorizontalLayoutGroup>();
            row.spacing = 8;
            var bounty = NativeUi.Button(container.transform,
                UiText.T("BLAST Bounty Cup", "BLAST Bounty Cup"), font,
                () => BountyCupPanel.Show(page.transform), height: 44);
            bounty.gameObject.name = "DualRosterBountyAction";
            SetActionWidth(bounty);
            var openCups = NativeUi.Button(container.transform,
                UiText.T("Open Cups → Pro League", "Open Cups → Pro League"), font,
                () => OpenCupsPanel.Show(page.transform), height: 44);
            openCups.gameObject.name = "DualRosterOpenCupsAction";
            SetActionWidth(openCups);
        }
        catch (Exception exception)
        {
            if (container != null) UnityEngine.Object.Destroy(container);
            Plugin.Logger.LogWarning($"Native tournament actions could not be attached: {exception.Message}");
        }
    }

    private static void SetActionWidth(Button button)
    {
        var layout = button.GetComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = 246;
        layout.flexibleWidth = 1;
    }
}

[HarmonyPatch(typeof(Tournaments), nameof(Tournaments.Renew))]
internal static class NativeTournamentExtrasRenewPatch
{
    [HarmonyPostfix]
    private static void Postfix(Tournaments __instance) => NativeTournamentExtras.Attach(__instance);
}
