using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.ClubBranding;

[HarmonyPatch(typeof(OrganizationWindow), nameof(OrganizationWindow.Renew))]
internal static class ClubBrandingView
{
    internal const string OpenButtonName = "DualRosterEditClubBranding";
    internal static ClubBrandingEditor? OpenEditor { get; private set; }

    private static void Postfix(OrganizationWindow __instance)
    {
        try { Bind(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Could not show club branding: {error.Message}"); }
    }

    private static void Bind(OrganizationWindow view)
    {
        var button = view.transform.Find(OpenButtonName);
        var own = CanEdit(view._team);
        if (!own) Close(view);
        if (button != null)
        {
            button.gameObject.SetActive(own);
            return;
        }
        if (!own || view._nameText?.font is not { } font) return;

        var control = NativeUi.Button(view.transform, UiText.T("Название и логотип", "Name and logo"),
            font, () => Toggle(view, font), height: 36);
        control.name = OpenButtonName;
        Pin(control.gameObject, 220, 36, 12);
    }

    private static void Toggle(OrganizationWindow view, TMP_FontAsset font)
    {
        if (OpenEditor is { } current)
        {
            current.Dispose();
            OpenEditor = null;
            if (current.View == view) return;
        }
        if (!CanEdit(view._team)) return;
        OpenEditor = new ClubBrandingEditor(view, font, () => Close(view));
    }

    internal static void Close(OrganizationWindow view)
    {
        if (OpenEditor is not { } current || current.View != view) return;
        OpenEditor = null;
        current.Dispose();
    }

    internal static bool CanEdit(DataTeam? team) => team is { IsDisbanded: false } &&
        GlobalValues.DataTeam?.Id == team.Id && !string.IsNullOrEmpty(SlotController.CurrentSlot);

    internal static void Pin(GameObject target, float width, float height, float top)
    {
        var rect = target.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
        rect.anchoredPosition = new Vector2(-20, -top);
        rect.sizeDelta = new Vector2(width, height);
        var layout = target.GetComponent<LayoutElement>() ?? target.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;
    }
}

[HarmonyPatch(typeof(OrganizationWindow), nameof(OrganizationWindow.OnDisable))]
internal static class ClubBrandingViewExit
{
    private static void Postfix(OrganizationWindow __instance) => ClubBrandingView.Close(__instance);
}
