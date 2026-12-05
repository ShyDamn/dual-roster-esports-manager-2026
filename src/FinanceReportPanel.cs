using DualRoster.ClubManagement;
using DualRoster.Shared;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

public sealed class FinanceReportPanel : MonoBehaviour
{
    public FinanceReportPanel(IntPtr pointer) : base(pointer) { }

    private const string RootName = "NativeFinancePage";
    private static FinanceReportPanel? _instance;
    private static readonly Dictionary<IntPtr, (GameObject Segment, TMP_Text Label)> Tabs = new();
    private GameObject? _root;
    private GameObject? _body;
    private FinancesStickersSection? _section;
    private TMP_FontAsset _font = null!;
    private NativeFinancePageState? _state;
    private bool _language;
    private bool _localeInitialized;
    private float _next;
    private string _stamp = "";
    private static string TabLabel => UiText.T("Сводка", "Overview");

    public void Awake() => _instance = this;

    internal static void Bind(FinancesStickersSection section)
    {
        if (section._strip == null || section._strip.transform.Find("NativeFinanceTab") != null) return;
        var button = section.Segment(TabLabel,
            (UnityEngine.Events.UnityAction)(Action)(() => Show(section)), out var label);
        button.name = "NativeFinanceTab";
        label.enableAutoSizing = true;
        label.fontSizeMin = 14;
        label.fontSizeMax = 21;
        label.enableWordWrapping = true;
        Tabs[section.Pointer] = (button, label);
    }

    internal static void Show(FinancesStickersSection section)
    {
        if (_instance == null) return;
        _instance._section = section;
        _instance._state = NewState();
        _instance.Open();
    }

    internal static void CloseFor(FinancesStickersSection section)
    {
        var panel = _instance;
        if (panel != null && panel._section == section) panel.Close();
    }

#if DUALROSTER_TESTING
    internal static void PreviewForecast()
    {
        if (_instance == null || _instance._root == null) return;
        _instance._state?.SelectPage(NativeFinancePage.Forecast);
        _instance.Render();
    }
#endif

    [HideFromIl2Cpp]
    private static NativeFinancePageState NewState()
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var initialCircuitYear = today.Month <= 3 ? today.Year - 1 : today.Year;
        return new NativeFinancePageState(today.Year, initialCircuitYear);
    }

    private void Open()
    {
        if (_section == null || _section._strip == null) return;
        if (_root != null && _root.transform.parent != _section.transform)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
            _body = null;
        }
        if (_root == null)
        {
            _root = NativeUi.InPage(_section.transform, RootName, out _font);
            var strip = _section._strip.GetComponent<RectTransform>();
            NativeUi.Stretch(_root, top: strip.rect.height + Mathf.Abs(strip.anchoredPosition.y) + 8);
        }
        _root.SetActive(true);
        PaintSelected(_section, true);
        Render();
    }

    private void Close()
    {
        _root?.SetActive(false);
        if (_section != null) PaintSelected(_section, false);
        _section = null;
        _state = null;
    }

    private static void PaintSelected(FinancesStickersSection section, bool overviewSelected)
    {
        if (!Tabs.TryGetValue(section.Pointer, out var tab) || tab.Segment == null) return;
        FinancesStickersSection.Paint(tab.Segment, tab.Label, overviewSelected);
        if (section._reportsSegment != null && section._reportsLabel != null)
            FinancesStickersSection.Paint(section._reportsSegment, section._reportsLabel, !overviewSelected && !section._onStickers);
        if (section._stickersSegment != null && section._stickersLabel != null)
            FinancesStickersSection.Paint(section._stickersSegment, section._stickersLabel, !overviewSelected && section._onStickers);
    }

    public void Update()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + .5f;

        var language = UiText.IsRussian;
        if (!_localeInitialized || language != _language)
        {
            _localeInitialized = true;
            _language = language;
            try
            {
                var folder = System.IO.Path.Combine(BepInEx.Paths.GameRootPath, "DualRoster");
                System.IO.Directory.CreateDirectory(folder);
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "language.txt"), language ? "ru" : "en");
            }
            catch (Exception e) { Plugin.Logger.LogWarning($"Launcher language preference not saved: {e.Message}"); }

            foreach (var tab in Tabs.Values.ToArray())
                if (tab.Label != null) tab.Label.text = TabLabel;
            StickerDashboard.RefreshLabels();
            var invitationView = Invitations.CurrentView;
            if (invitationView != null && invitationView.gameObject.activeInHierarchy) invitationView.Refresh();
        }

        if (_root == null || !_root.activeSelf) return;
        if (GlobalValues.DataTeam == null || _section == null || _section._strip == null || !_section._strip.activeInHierarchy)
        {
            Close();
            return;
        }

        var stamp = BuildStamp(language);
        if (_stamp != stamp)
        {
            _stamp = stamp;
            Render();
        }
    }

    private string BuildStamp(bool language) =>
        $"{language}|{GlobalValues.CurrentDate.Ticks}|{GlobalValues.DataTeam?.Id}|{DataFinances.Club?.TotalBudget}|{DataFinances.Club?.Transactions?.Count}|{DataFinances.Academy?.TotalBudget}|{DataFinances.Academy?.Transactions?.Count}|{_state?.Page}|{_state?.Scope}|{_state?.MonthOnly}|{_state?.CircuitYear}";

    private void Render()
    {
        if (_root == null || _state == null || _section == null) return;
        if (_body != null)
        {
            _body.SetActive(false);
            UnityEngine.Object.Destroy(_body);
        }
        _body = NativeUi.Column(_root.transform, "NativeFinanceBody", 0, 10);
        NativeUi.Stretch(_body, 24, 24, 24, 16);

        RenderHeading();
        RenderPageTabs();
        if (_state.Page is NativeFinancePage.Reports or NativeFinancePage.Forecast) RenderScopeTabs();

        switch (_state.Page)
        {
            case NativeFinancePage.Reports:
                NativeFinanceReportsView.Render(_body.transform, _font, _state.Scope, _state.MonthOnly, SelectMonthOnly);
                break;
            case NativeFinancePage.Forecast:
                RenderForecast();
                break;
            case NativeFinancePage.Circuit:
                NativeFinanceCircuitView.Render(_body.transform, _font, _state.CircuitYear, SelectCircuitYear);
                break;
            case NativeFinancePage.Travel:
                RenderTravel();
                break;
        }
        _stamp = BuildStamp(UiText.IsRussian);
    }

    private void RenderHeading()
    {
        var heading = NativeUi.Row(_body!.transform, "NativeFinanceHeading", 48);
        NativeUi.Label(heading.transform, UiText.T("Финансы клуба", "Club finances"), _font, 28);
    }

    private void RenderPageTabs()
    {
        var tabs = NativeUi.Row(_body!.transform, "NativeFinanceTabs", 46);
        AddPageTab(tabs.transform, NativeFinancePage.Reports, UiText.T("Операции", "Reports"));
        AddPageTab(tabs.transform, NativeFinancePage.Forecast, UiText.T("Прогноз", "Forecast"));
        AddPageTab(tabs.transform, NativeFinancePage.Circuit, UiText.T("Годовая выплата", "Annual incentive"));
        AddPageTab(tabs.transform, NativeFinancePage.Travel, UiText.T("Поездки на LAN", "LAN travel"));
    }

    [HideFromIl2Cpp]
    private void AddPageTab(Transform parent, NativeFinancePage page, string label)
    {
        var button = NativeUi.Button(parent, label, _font, () => SelectPage(page), _state!.Page == page);
        button.name = page switch
        {
            NativeFinancePage.Reports => "NativeFinanceReportsTab",
            NativeFinancePage.Forecast => "NativeFinanceForecastTab",
            NativeFinancePage.Circuit => "NativeFinanceCircuitTab",
            NativeFinancePage.Travel => "NativeFinanceTravelTab",
            _ => throw new ArgumentOutOfRangeException(nameof(page))
        };
    }

    private void RenderScopeTabs()
    {
        var tabs = NativeUi.Row(_body!.transform, "NativeFinanceBudgetRoutes", 42);
        foreach (var scope in new[] { ReportScope.Club, ReportScope.Main, ReportScope.Academy })
        {
            var capturedScope = scope;
            var label = scope switch
            {
                ReportScope.Club => UiText.T("Весь клуб", "Whole club"),
                ReportScope.Main => UiText.Main,
                ReportScope.Academy => UiText.Academy,
                _ => throw new ArgumentOutOfRangeException(nameof(scope))
            };
            var button = NativeUi.Button(tabs.transform, label, _font,
                () => SelectScope(capturedScope), _state!.Scope == scope);
            button.name = scope switch
            {
                ReportScope.Club => "NativeFinanceClubBudget",
                ReportScope.Main => "NativeFinanceMainBudget",
                ReportScope.Academy => "NativeFinanceAcademyBudget",
                _ => throw new ArgumentOutOfRangeException(nameof(scope))
            };
        }
    }

    private void RenderForecast()
    {
        var view = NativeUi.Column(_body!.transform, "NativeFinanceForecastView", 0, 10);
        NativeUi.Label(view.transform, UiText.T("Прогноз бюджета на 90 дней", "90-day budget forecast"), _font, 26, 48);
        ClubBudgetForecast.Render(view.transform, _font, _state!.Scope);
    }

    private void RenderTravel()
    {
        var view = NativeUi.Column(_body!.transform, "NativeFinanceTravelView", 0, 12);
        NativeUi.Label(view.transform, UiText.T("Планирование поездок и LAN", "LAN travel planning"), _font, 26, 48);
        NativeUi.Label(view.transform, UiText.T(
            "Откройте профили организаторов, проверьте ближайшие зарегистрированные LAN-события и сохраните оценки расходов и возмещений в прогнозе бюджета.",
            "Review organizer profiles and upcoming registered LAN events, then save estimated costs and reimbursements for the budget forecast."), _font, 19, 72);
        NativeUi.Button(view.transform, UiText.T("Профили и события LAN", "LAN profiles and events"), _font,
            () => LanTravelProfilePanel.Show(_root!.transform), primary: true, height: 56);
    }

    [HideFromIl2Cpp]
    private void SelectPage(NativeFinancePage page)
    {
        _state!.SelectPage(page);
        Render();
    }

    [HideFromIl2Cpp]
    private void SelectScope(ReportScope scope)
    {
        _state!.SelectScope(scope);
        Render();
    }

    private void SelectMonthOnly(bool monthOnly)
    {
        _state!.SelectMonthOnly(monthOnly);
        Render();
    }

    private void SelectCircuitYear(int year)
    {
        _state!.SelectCircuitYear(year);
        Render();
    }
}

[HarmonyPatch(typeof(FinancesStickersSection), nameof(FinancesStickersSection.BuildStrip))]
internal static class FinanceReportTabPatch
{
    static void Postfix(FinancesStickersSection __instance)
    {
        try { FinanceReportPanel.Bind(__instance); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Native finance tab unavailable: {e.Message}"); }
    }
}

[HarmonyPatch(typeof(FinancesStickersSection), nameof(FinancesStickersSection.ShowReports))]
internal static class NativeFinanceReportsNavigationPatch
{
    private static void Prefix(FinancesStickersSection __instance) => FinanceReportPanel.CloseFor(__instance);
}

[HarmonyPatch(typeof(FinancesStickersSection), nameof(FinancesStickersSection.ShowStickers))]
internal static class NativeFinanceStickersNavigationPatch
{
    private static void Prefix(FinancesStickersSection __instance) => FinanceReportPanel.CloseFor(__instance);
}
