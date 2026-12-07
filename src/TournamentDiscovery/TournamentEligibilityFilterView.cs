using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.TournamentDiscovery;

internal sealed class TournamentEligibilityFilterView
{
    internal const string ContainerName = "DualRosterTournamentEligibilityFilters";
    internal const float HeaderHeight = 52;
    private const float LabelWidth = 74;
    private const float GridRightPadding = 4;
    private const float ColumnGap = 6;
    private const float RowGap = 4;
    private const float ButtonHeight = 22;

    private static readonly (TournamentEligibilityFilter Filter, string Russian, string English)[] Options =
    {
        (TournamentEligibilityFilter.All, "Все", "All"),
        (TournamentEligibilityFilter.MainAvailable, "Основа", "Main"),
        (TournamentEligibilityFilter.AcademyAvailable, "Академия", "Academy"),
        (TournamentEligibilityFilter.EitherRosterAvailable, "Любой состав", "Either roster"),
        (TournamentEligibilityFilter.EnteredOrParticipating, "Заявка", "Entered"),
        (TournamentEligibilityFilter.NoRosterAvailable, "Нет допуска", "No entry")
    };

    private static TournamentEligibilityFilterView? _current;
    private static TournamentEligibilityFilter _selected = TournamentEligibilityFilter.All;

    private readonly Tournaments _page;
    private readonly RectTransform _scrollRoot;
    private readonly Vector2 _baseOffsetMax;
    private readonly GameObject _container;
    private readonly RectTransform _containerRect;
    private readonly RectTransform _gridRect;
    private readonly Dictionary<TournamentEligibilityFilter, Button> _buttons = new();

    private TournamentEligibilityFilterView(Tournaments page, RectTransform scrollRoot)
    {
        _page = page;
        _scrollRoot = scrollRoot;
        _baseOffsetMax = scrollRoot.offsetMax;
        var font = page._monthTxt?.font ?? NativeUi.Font()
            ?? throw new InvalidOperationException("The native tournament font is unavailable.");

        _container = NativeUi.Rect(ContainerName, page.transform);
        _containerRect = _container.GetComponent<RectTransform>();
        _containerRect.anchorMin = _containerRect.anchorMax = _containerRect.pivot = Vector2.one;
        var panel = _container.AddComponent<Image>();
        panel.color = new Color(.035f, .05f, .07f, .62f);
        panel.raycastTarget = false;

        var heading = NativeUi.Label(_container.transform, UiText.T("Допуск", "Entry"), font, 14, HeaderHeight);
        var headingRect = heading.rectTransform;
        headingRect.anchorMin = headingRect.anchorMax = new Vector2(0, 1);
        headingRect.pivot = new Vector2(0, 1);
        headingRect.anchoredPosition = new Vector2(8, 0);
        headingRect.sizeDelta = new Vector2(LabelWidth - 8, HeaderHeight);
        heading.GetComponent<LayoutElement>().ignoreLayout = true;
        heading.enableWordWrapping = false;
        heading.alignment = TextAlignmentOptions.MidlineLeft;
        heading.fontSizeMin = 11;
        heading.fontSizeMax = 14;

        var grid = NativeUi.Rect("TournamentEligibilityButtonGrid", _container.transform);
        _gridRect = grid.GetComponent<RectTransform>();
        _gridRect.anchorMin = Vector2.zero;
        _gridRect.anchorMax = Vector2.one;
        _gridRect.offsetMin = new Vector2(LabelWidth, 2);
        _gridRect.offsetMax = new Vector2(-GridRightPadding, -2);
        var layout = grid.AddComponent<GridLayoutGroup>();
        layout.startCorner = GridLayoutGroup.Corner.UpperLeft;
        layout.startAxis = GridLayoutGroup.Axis.Horizontal;
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 3;
        layout.spacing = new Vector2(ColumnGap, RowGap);
        layout.padding = new RectOffset(0, 0, 0, 0);

        foreach (var option in Options)
            _buttons.Add(option.Filter, CreateButton(option, grid.transform, font));

        ReserveListHeader();
        PositionContainer();
        Refresh();
    }

    internal static void Ensure(Tournaments page)
    {
        var scrollRoot = page.scrollRect?.transform.TryCast<RectTransform>();
        if (scrollRoot == null || scrollRoot.rect.width < 220) return;

        if (_current is null || _current._page != page || _current._container == null || _current._scrollRoot != scrollRoot)
            _current = new TournamentEligibilityFilterView(page, scrollRoot);
        else
        {
            _current.ReserveListHeader();
            _current.PositionContainer();
            _current.Refresh();
        }
    }

    internal static TournamentEligibilityFilter CurrentFilter => _selected;

    internal static void Select(Tournaments page, TournamentEligibilityFilter filter)
    {
        _selected = filter;
        if (_current?._page == page) _current.Refresh();
        page.Renew();
    }

    internal static bool HeaderReservationIsStable(Tournaments page)
    {
        if (_current?._page != page || _current._scrollRoot == null) return false;
        var expected = _current._baseOffsetMax + new Vector2(0, -HeaderHeight);
        return Mathf.Abs(_current._scrollRoot.offsetMax.y - expected.y) < .1f &&
            Mathf.Abs(_current._scrollRoot.offsetMax.x - expected.x) < .1f;
    }

    private Button CreateButton((TournamentEligibilityFilter Filter, string Russian, string English) option,
        Transform grid, TMP_FontAsset font)
    {
        var button = NativeUi.Button(grid, "", font, () => Select(_page, option.Filter), height: ButtonHeight);
        button.name = "TournamentEntryFilter" + option.Filter;
        var label = button.GetComponentInChildren<TMP_Text>();
        label.fontSizeMin = 10;
        label.fontSizeMax = 14;
        label.enableWordWrapping = false;
        label.alignment = TextAlignmentOptions.Center;
        label.margin = new Vector4(2, 0, 2, 0);
        button.targetGraphic.raycastTarget = true;
        return button;
    }

    private void ReserveListHeader()
    {
        if (_scrollRoot == null || _scrollRoot.rect.width < 220) return;
        _scrollRoot.offsetMax = _baseOffsetMax + new Vector2(0, -HeaderHeight);
    }

    private void PositionContainer()
    {
        if (_scrollRoot == null || _scrollRoot.rect.width < 220) return;
        var pageRect = _page.transform.TryCast<RectTransform>();
        if (pageRect == null) return;

        var topRightWorld = _scrollRoot.TransformPoint(new Vector3(_scrollRoot.rect.xMax, _scrollRoot.rect.yMax + HeaderHeight, 0));
        var topRightLocal = pageRect.InverseTransformPoint(topRightWorld);
        _containerRect.sizeDelta = new Vector2(_scrollRoot.rect.width, HeaderHeight);
        _containerRect.anchoredPosition = new Vector2(
            topRightLocal.x - pageRect.rect.xMax,
            topRightLocal.y - pageRect.rect.yMax);

        var availableGridWidth = _scrollRoot.rect.width - LabelWidth - GridRightPadding;
        if (availableGridWidth < 180) return;
        var cellWidth = (availableGridWidth - (ColumnGap * 2)) / 3;
        foreach (var button in _buttons.Values)
            button.GetComponent<LayoutElement>().preferredWidth = cellWidth;
        var gridLayout = _gridRect.GetComponent<GridLayoutGroup>();
        gridLayout.cellSize = new Vector2(cellWidth, ButtonHeight);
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
