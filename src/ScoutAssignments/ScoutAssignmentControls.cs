using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.ScoutAssignments;

internal static class ScoutAssignmentControls
{
    private const string Footer = "DualRosterScoutGoal";
    private const string SaveButton = "DualRosterSaveScoutGoal";
    private const string ClearButton = "DualRosterClearScoutGoal";
    private const string Summary = "ScoutGoalSummary";

    internal static void Refresh(ScoutingWindow page)
    {
        try { RefreshFooter(page); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Could not display the scouting assignment: {error.Message}"); }
    }

    private static void RefreshFooter(ScoutingWindow page)
    {
        var existing = page.transform.Find(Footer);
        var players = page._playerScouting;
        var filters = players?._filters;
        if (players == null || !players.gameObject.activeSelf || filters?.Nation == null || filters.Age == null)
        {
            if (existing != null) existing.gameObject.SetActive(false);
            return;
        }

        var footer = existing == null ? CreateFooter(page, filters) : existing;
        if (footer == null) return;
        footer.gameObject.SetActive(true);
        UpdateSummary(footer, filters, CareerScoutAssignments.Current());
    }

    private static Transform? CreateFooter(ScoutingWindow page, ScoutingFilters filters)
    {
        var font = page._playersButton?.GetComponentInChildren<TMP_Text>(true)?.font;
        if (font == null) return null;
        var footer = NativeUi.Row(page.transform, Footer, 38);
        var bounds = footer.GetComponent<RectTransform>();
        bounds.anchorMin = bounds.anchorMax = bounds.pivot = Vector2.zero;
        bounds.anchoredPosition = new Vector2(14, 15);
        bounds.sizeDelta = new Vector2(540, 38);
        footer.GetComponent<LayoutElement>().ignoreLayout = true;
        var row = footer.GetComponent<HorizontalLayoutGroup>();
        row.spacing = 8;
        row.childForceExpandWidth = false;

        var summary = NativeUi.Label(footer.transform, "", font, 17, 38);
        summary.name = Summary;
        SetWidth(summary.GetComponent<LayoutElement>(), 236);

        var save = NativeUi.Button(footer.transform, "", font,
            () => SaveFilters(footer.transform, filters), height: 38);
        save.name = SaveButton;
        SetWidth(save.GetComponent<LayoutElement>(), 198);

        var clear = NativeUi.Button(footer.transform, "", font,
            () => Save(footer.transform, filters, ScoutAssignment.Unrestricted), height: 38);
        clear.name = ClearButton;
        SetWidth(clear.GetComponent<LayoutElement>(), 90);
        return footer.transform;
    }

    private static void SetWidth(LayoutElement layout, float width)
    {
        layout.minWidth = layout.preferredWidth = width;
        layout.flexibleWidth = 0;
    }

    private static void SaveFilters(Transform footer, ScoutingFilters filters)
    {
        var country = filters.Nation.IsAny ? null : filters.Nation.Selected;
        if (ScoutAssignment.TryCreate(country, filters.Age.Min, filters.Age.Max, out var assignment))
            Save(footer, filters, assignment);
        else
            SummaryText(footer).text = UiText.T("Проверь границы возраста", "Check the age range");
    }

    private static void Save(Transform footer, ScoutingFilters filters, ScoutAssignment assignment)
    {
        if (CareerScoutAssignments.Save(assignment))
            UpdateSummary(footer, filters, assignment);
        else
            SummaryText(footer).text = UiText.T("Цель не сохранена", "Assignment was not saved");
    }

    private static void UpdateSummary(Transform footer, ScoutingFilters filters, ScoutAssignment assignment)
    {
        var country = assignment.HasCountry ? CountryLabel(filters.Nation, assignment.Country!) : null;
        var age = AgeLabel(assignment);
        var terms = new[] { country, age }.Where(value => !string.IsNullOrEmpty(value));
        var value = assignment.IsRestricted ? string.Join(" · ", terms) : UiText.T("все игроки", "any player");
        SummaryText(footer).text = UiText.T($"Цель скаута · {value}", $"Scout goal · {value}");
        var save = footer.Find(SaveButton);
        save.GetComponentInChildren<TMP_Text>().text = UiText.T("Цель из фильтров", "Set goal from filters");
        var clear = footer.Find(ClearButton);
        clear.GetComponentInChildren<TMP_Text>().text = UiText.T("Сброс", "Clear");
        clear.GetComponent<Button>().interactable = assignment.IsRestricted;
    }

    private static TMP_Text SummaryText(Transform footer) => footer.Find(Summary).GetComponent<TMP_Text>();

    private static string? AgeLabel(ScoutAssignment assignment)
    {
        var minimum = assignment.MinimumAge;
        var maximum = assignment.MaximumAge;
        if (minimum > 0 && maximum > 0) return $"{minimum}–{maximum}";
        if (minimum > 0) return $"≥{minimum}";
        return maximum > 0 ? $"≤{maximum}" : null;
    }

    private static string CountryLabel(CountrySelector selector, string country)
    {
        var keys = selector._keyOptions;
        var values = selector._dropdown?.options;
        if (keys == null || values == null) return country;
        for (var index = 0; index < Math.Min(keys.Count, values.Count); index++)
            if (CountrySpellings.SameCountry(keys[index], country))
                return values[index].text;
        return country;
    }
}

[HarmonyPatch(typeof(ScoutingWindow), nameof(ScoutingWindow.ShowPlayer))]
internal static class PlayerScoutAssignmentControlsPatch
{
    private static void Postfix(ScoutingWindow __instance) => ScoutAssignmentControls.Refresh(__instance);
}

[HarmonyPatch(typeof(ScoutingWindow), nameof(ScoutingWindow.ShowStaffs))]
internal static class StaffScoutAssignmentControlsPatch
{
    private static void Postfix(ScoutingWindow __instance) => ScoutAssignmentControls.Refresh(__instance);
}

[HarmonyPatch(typeof(ScoutingWindow), nameof(ScoutingWindow.Renew))]
internal static class ScoutAssignmentControlsRefreshPatch
{
    private static void Postfix(ScoutingWindow __instance) => ScoutAssignmentControls.Refresh(__instance);
}
