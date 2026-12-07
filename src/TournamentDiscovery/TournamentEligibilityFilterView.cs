using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.TournamentDiscovery;

internal sealed class TournamentEligibilityFilterView
{
    internal const string ContainerName = "DualRosterTournamentEligibilityFilters";

    private static readonly (TournamentEligibilityFilter Filter, string Russian, string English)[] Options =
    {
        (TournamentEligibilityFilter.All, "Все турниры", "All events"),
        (TournamentEligibilityFilter.MainAvailable, "Доступно основе", "Main roster eligible"),
        (TournamentEligibilityFilter.AcademyAvailable, "Доступно академии", "Academy eligible"),
        (TournamentEligibilityFilter.EitherRosterAvailable, "Подходит любой", "Either roster eligible"),
        (TournamentEligibilityFilter.EnteredOrParticipating, "Заявка / участие", "Entered / playing"),
        (TournamentEligibilityFilter.NoRosterAvailable, "Нет допуска", "Neither eligible")
    };

    private static TournamentEligibilityFilterView? _current;
    private static TournamentEligibilityFilter _selected = TournamentEligibilityFilter.All;

    private readonly Tournaments _page;
    private readonly GameObject _strip;
    private readonly Dictionary<TournamentEligibilityFilter, Button> _buttons = new();

    private TournamentEligibilityFilterView(Tournaments page)
    {
        _page = page;
        var font = page._monthTxt?.font ?? NativeUi.Font()
            ?? throw new InvalidOperationException("The native tournament font is unavailable.");

        _strip = NativeUi.Row(page.transform, ContainerName, 36);
        _strip.GetComponent<LayoutElement>().ignoreLayout = true;
        var row = _strip.GetComponent<HorizontalLayoutGroup>();
        row.spacing = 6;
        row.childForceExpandWidth = false;
        row.childControlWidth = true;

        var heading = NativeUi.Label(_strip.transform, UiText.T("Допуск", "Entry"), font, 16, 36);
        var headingLayout = heading.GetComponent<LayoutElement>();
        headingLayout.minWidth = headingLayout.preferredWidth = 68;
        headingLayout.flexibleWidth = 0;

        foreach (var option in Options)
            _buttons.Add(option.Filter, CreateButton(option, font));

        var rect = _strip.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-20, -104);
        rect.sizeDelta = new Vector2(1018, 38);
        Refresh();
    }

    internal static void Ensure(Tournaments page)
    {
        if (_current is null || _current._page != page || _current._strip == null)
            _current = new TournamentEligibilityFilterView(page);
        else
            _current.Refresh();
    }

    internal static TournamentEligibilityFilter CurrentFilter => _selected;

    internal static void Select(Tournaments page, TournamentEligibilityFilter filter)
    {
        _selected = filter;
        if (_current?._page == page) _current.Refresh();
        page.Renew();
    }

    private Button CreateButton((TournamentEligibilityFilter Filter, string Russian, string English) option,
        TMP_FontAsset font)
    {
        var button = NativeUi.Button(_strip.transform, "", font,
            () => Select(_page, option.Filter), height: 34);
        button.name = "TournamentEntryFilter" + option.Filter;
        var layout = button.GetComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = 148;
        layout.flexibleWidth = 0;

        var label = button.GetComponentInChildren<TMP_Text>();
        label.fontSizeMin = 11;
        label.fontSizeMax = 15;
        label.enableWordWrapping = false;
        return button;
    }

    private void Refresh()
    {
        foreach (var option in Options)
        {
            if (!_buttons.TryGetValue(option.Filter, out var button) || button == null) continue;
            var selected = option.Filter == _selected;
            button.GetComponentInChildren<TMP_Text>().text =
                (selected ? "✓ " : "") + UiText.T(option.Russian, option.English);
            button.targetGraphic.color = selected ? new Color(.05f, .39f, .36f, 1) : new Color(.16f, .20f, .27f, 1);
        }
    }
}

[HarmonyPatch(typeof(Tournaments), nameof(Tournaments.Renew))]
internal static class TournamentEligibilityFilterViewPatch
{
    private static void Postfix(Tournaments __instance)
    {
        try { TournamentEligibilityFilterView.Ensure(__instance); }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"Tournament eligibility filters could not be shown: {error.Message}");
        }
    }
}
