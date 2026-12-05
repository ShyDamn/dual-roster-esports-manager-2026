using DualRoster.AcademyPathway;
using DualRoster.ClubManagement;
using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

/// <summary>Places club-owned actions on native squad and player-scouting screens.</summary>
internal static class NativeAcademyScreens
{
    private const string AcademyStripName = "DualRosterNativeAcademyActions";
    private const string ScoutReportButtonName = "DualRosterNativeYouthReportButton";

    internal static void BindAcademy(SquadWindow window)
    {
        if (window == null) return;
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        var academyLabel = window._academyName;
        var academyRoster = window._academySquadViews;
        var academySectionVisible = academyLabel != null && academyLabel.gameObject.activeInHierarchy &&
            academyRoster != null && academyRoster.gameObject.activeInHierarchy;
        var pageTeamMatches = StringComparer.Ordinal.Equals(window._team?.Id, window.PageTeamId);
        var isMainPage = StringComparer.Ordinal.Equals(window.PageTeamId, main?.Id);
        var isAcademyPage = StringComparer.Ordinal.Equals(window.PageTeamId, academy?.Id);
        var contextVisible = isAcademyPage || (isMainPage && academySectionVisible);
        var allowed = pageTeamMatches &&
            contextVisible && NativeAcademyAccessPolicy.CanManageAcademy(window.PageTeamId, main?.Id, academy?.Id);
        var existing = window.GetComponentsInChildren<Transform>(true)
            .FirstOrDefault(node => node != null && node.name == AcademyStripName)?.gameObject;
        var moreInfoButton = window._moreInfoButtonText?.GetComponentInParent<Button>();
        var nativeButton = isMainPage ? academyLabel?.GetComponentInParent<Button>() ?? moreInfoButton : moreInfoButton;
        var host = isMainPage ? academyLabel?.transform.parent ?? moreInfoButton?.transform.parent : moreInfoButton?.transform.parent;
        if (!allowed || host == null)
        {
            if (existing != null) existing.SetActive(false);
            return;
        }

        if (existing != null)
        {
            if (existing.transform.parent != host) existing.transform.SetParent(host, false);
            PlaceStrip(existing, host, nativeButton?.GetComponent<RectTransform>());
            existing.SetActive(true);
            return;
        }

        var strip = NativeUi.Rect(AcademyStripName, host);
        PlaceStrip(strip, host, nativeButton?.GetComponent<RectTransform>());
        var row = strip.AddComponent<HorizontalLayoutGroup>();
        row.spacing = 8;
        row.childControlWidth = row.childControlHeight = true;
        row.childForceExpandWidth = row.childForceExpandHeight = false;
        var sample = nativeButton;
        AddAction(strip.transform, sample, "DualRosterNativeAcademyOperationsButton",
            UiText.T("Настроить академию", "Manage academy"),
            () => ClubOperationsPanel.Show(window.transform, window._team), 228);
        AddAction(strip.transform, sample, "DualRosterNativeAcademyPathwayButton",
            UiText.T("Развивать академию", "Develop academy"),
            () => AcademyPathwayPanel.Show(window.transform, window._team), 210);

        Plugin.Logger.LogInfo($"Native academy actions mounted for owned academy `{academy?.Id ?? "unknown"}` at `{host.name}`.");
    }

    internal static void BindYouthReport(ScoutingWindow window, bool visible)
    {
        if (window == null || window._playersButton == null) return;
        var playerView = window._playerScouting;
        var playerTeamId = GlobalValues.DataTeam?.Id;
        var allowed = visible && playerView != null && playerView.gameObject.activeSelf &&
            NativeAcademyAccessPolicy.CanOpenYouthReport(true, playerTeamId);
        var host = window.transform;
        var existing = host.Find(ScoutReportButtonName);
        if (!allowed || playerView == null)
        {
            existing?.gameObject.SetActive(false);
            return;
        }
        if (existing != null)
        {
            existing.gameObject.SetActive(true);
            return;
        }

        var button = NativeUi.StyledButton(window._playersButton, host,
            UiText.T("Прогресс молодёжи", "Youth progress"),
            () => DevelopmentPanel.Show(playerView.transform), 38);
        button.name = ScoutReportButtonName;
        button.GetComponent<LayoutElement>().ignoreLayout = true;
        var bounds = button.GetComponent<RectTransform>();
        bounds.anchorMin = bounds.anchorMax = bounds.pivot = Vector2.zero;
        bounds.anchoredPosition = new Vector2(14, 15);
        bounds.sizeDelta = new Vector2(220, 38);
        Plugin.Logger.LogInfo("Youth progress button mounted in the native player scouting footer.");
    }

    private static void AddAction(Transform parent, Button? sample, string name, string title, Action action, float width)
    {
        var button = sample != null
            ? NativeUi.StyledButton(sample, parent, title, action, 42)
            : NativeUi.Button(parent, title, NativeUi.Font()!, action, height: 42);
        var layout = button.GetComponent<LayoutElement>();
        button.name = name;
        layout.preferredWidth = width;
        layout.minWidth = width;
        layout.flexibleWidth = 0;
        button.GetComponentInChildren<TMP_Text>().enableWordWrapping = true;
    }

    private static void PlaceStrip(GameObject strip, Transform host, RectTransform? sample)
    {
        var rect = strip.GetComponent<RectTransform>();
        var layout = strip.GetComponent<LayoutElement>() ?? strip.AddComponent<LayoutElement>();
        layout.preferredWidth = 454;
        layout.minWidth = 454;
        layout.preferredHeight = 48;
        layout.minHeight = 48;
        layout.flexibleWidth = 0;
        layout.flexibleHeight = 0;
        var hostLayout = host.GetComponent<HorizontalLayoutGroup>();
        layout.ignoreLayout = hostLayout == null;
        if (hostLayout != null)
        {
            if (sample != null && sample.transform.parent == host)
                strip.transform.SetSiblingIndex(sample.transform.GetSiblingIndex() + 1);
            return;
        }

        rect.anchorMin = rect.anchorMax = new Vector2(1, .5f);
        rect.pivot = new Vector2(1, .5f);
        rect.sizeDelta = new Vector2(454, 48);
        rect.anchoredPosition = new Vector2(-8, 0);
    }
}

[HarmonyPatch(typeof(SquadWindow), nameof(SquadWindow.Renew))]
internal static class NativeAcademySquadPatch
{
    private static void Postfix(SquadWindow __instance)
    {
        try { NativeAcademyScreens.BindAcademy(__instance); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Native academy actions were not mounted: {e.Message}"); }
    }
}

[HarmonyPatch(typeof(SquadWindow), nameof(SquadWindow.GoToAcademy))]
internal static class NativeAcademyNavigationPatch
{
    private static void Postfix(SquadWindow __instance)
    {
        try { NativeAcademyScreens.BindAcademy(__instance); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Native academy actions did not refresh after opening the academy page: {e.Message}"); }
    }
}

[HarmonyPatch(typeof(ScoutingWindow), nameof(ScoutingWindow.ShowPlayer))]
internal static class NativeYouthScoutingPatch
{
    private static void Postfix(ScoutingWindow __instance)
    {
        try { NativeAcademyScreens.BindYouthReport(__instance, true); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Native youth report button was not mounted: {e.Message}"); }
    }
}

[HarmonyPatch(typeof(ScoutingWindow), nameof(ScoutingWindow.Renew))]
internal static class NativeScoutingRenewPatch
{
    private static void Postfix(ScoutingWindow __instance)
    {
        try { NativeAcademyScreens.BindYouthReport(__instance, __instance._playerScouting?.gameObject.activeSelf == true); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Native youth report button was not refreshed: {e.Message}"); }
    }
}

[HarmonyPatch(typeof(ScoutingWindow), nameof(ScoutingWindow.ShowStaffs))]
internal static class NativeStaffScoutingPatch
{
    private static void Postfix(ScoutingWindow __instance)
    {
        try { NativeAcademyScreens.BindYouthReport(__instance, false); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Native youth report button state was not updated: {e.Message}"); }
    }
}
