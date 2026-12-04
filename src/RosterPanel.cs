using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DualRoster.Shared;
using DualRoster.RosterRules;

namespace DualRoster;

public sealed class RosterPanel : MonoBehaviour
{
    public RosterPanel(IntPtr pointer) : base(pointer) { }
    internal static TournamentOverview? Current;
    private static RosterPanel? _instance;
    private GameObject? _canvas;
    private TextMeshProUGUI _mainStatus = null!, _academyStatus = null!, _mainCaption = null!, _academyCaption = null!;
    private Button _mainButton = null!, _academyButton = null!;
    private TextMeshProUGUI _header = null!, _warning = null!;
    private Button _mainRules = null!, _academyRules = null!;
    private TMP_Text _mainRulesCaption = null!, _academyRulesCaption = null!;
#if DUALROSTER_TESTING
    private bool _tested;
    private bool _testLoading;
    private float _testDiagnosticAt;
    private float _testViewReadyAt;
#endif
    private float _nextRefresh;

    public void Awake() => _instance = this;

    internal static bool Bind(TournamentOverview view)
    {
        if (_instance == null) return false;
        try
        {
            Current = view;
            _instance.EnsurePanel(view);
            _instance.Refresh();
            return true;
        }
        catch (Exception e)
        {
            _instance._canvas?.SetActive(false);
            Plugin.Logger.LogError($"Panel creation failed; vanilla controls retained: {e}");
            return false;
        }
    }

    public void Update()
    {
        ClubManagement.CareerClubMenu.Ensure();
#if DUALROSTER_TESTING
        if (Plugin.TestMode && !_testLoading)
        {
            var menu = UnityEngine.Object.FindObjectOfType<MainMenuInitializer>();
            if (Time.unscaledTime >= _testDiagnosticAt)
            {
                _testDiagnosticAt = Time.unscaledTime + 10;
                Plugin.Logger.LogInfo($"TEST startup: menu={(menu != null)}, bootstrapped={menu?.IsBootstrapped}, importing={ImportQueue.IsReimporting}, handover={WorldHandover.InProgress}, time={Time.unscaledTime}");
            }
            if (menu != null && menu.IsBootstrapped && !ImportQueue.IsReimporting && !WorldHandover.InProgress)
            {
                _testLoading = true;
                var testTeam = Environment.GetEnvironmentVariable("DUALROSTER_CREATE_TEST_CAREER");
                if (!string.IsNullOrEmpty(testTeam))
                {
                    try { FreshCareerChecks.Create(menu, testTeam); }
                    catch (Exception error)
                    {
                        Plugin.Logger.LogError($"FRESH CAREER SETUP FAILED: {error}");
                        Application.Quit(1);
                    }
                }
                else
                {
                    var isolatedSlot = Environment.GetEnvironmentVariable("DUALROSTER_TEST_SLOT");
                    menu.LoadSave(int.TryParse(isolatedSlot, out var slot) && slot > 0 ? isolatedSlot : "86719");
                }
            }
        }
#endif
        if (_canvas != null && Time.unscaledTime >= _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + .25f;
            try { Refresh(); }
            catch (Exception e) { _canvas.SetActive(false); Plugin.Logger.LogError(e); }
        }
#if DUALROSTER_TESTING
        if (Plugin.TestMode && !_tested && GlobalValues.DataTeam != null && TournamentEngine.Instance != null)
        {
            if (Environment.GetEnvironmentVariable("DUALROSTER_CLUB_MENU_CHECKS") == "1" &&
                !ClubManagement.ClubMenuChecks.HasHomeRanking()) return;
            if (Environment.GetEnvironmentVariable("DUALROSTER_ADVANCED_CAREER_CHECKS") is "new-portrait" or "academy-db" or "local-kit-preview")
            {
                if (!ClubManagement.ClubMenuChecks.HasHomeRanking()) return;
                if (_testViewReadyAt == 0) _testViewReadyAt = Time.unscaledTime + 1.5f;
                if (Time.unscaledTime < _testViewReadyAt) return;
            }
            _tested = true;
            try { RuntimeChecks.Run(); }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"RUNTIME CHECK FAILED: {e}");
                Application.Quit(1);
                return;
            }
            if (Environment.GetEnvironmentVariable("DUALROSTER_TEST_QUIT") == "1") Application.Quit();
        }
#endif
    }

    private void EnsurePanel(TournamentOverview view)
    {
        if (_canvas != null) return;
        _canvas = RectObject("DualRosterCanvas", transform);
        var canvas = _canvas.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = _canvas.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        _canvas.AddComponent<GraphicRaycaster>();
        var panel = RectObject("DualRosterPanel", _canvas.transform);
        var rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 0);
        rect.anchoredPosition = new Vector2(-30, 65);
        rect.sizeDelta = new Vector2(680, 330);
        panel.AddComponent<Image>().color = new Color(.055f, .1f, .135f, .98f);
        _header = Label(panel.transform, "Header", "", 16, -12, 277, 30, view, 21);
        _mainRules = MakeRulesButton(panel.transform, view, 306, 166, false, out _mainRulesCaption);
        _academyRules = MakeRulesButton(panel.transform, view, 482, 182, true, out _academyRulesCaption);
        _mainStatus = Label(panel.transform, "MainStatus", "", 16, -48, 648, 48, view, 20);
        _mainButton = MakeButton(panel.transform, "MainButton", -100, view, false, out _mainCaption);
        _academyStatus = Label(panel.transform, "AcademyStatus", "", 16, -158, 648, 48, view, 20);
        _academyButton = MakeButton(panel.transform, "AcademyButton", -210, view, true, out _academyCaption);
        _warning = Label(panel.transform, "SiblingWarning", "", 16, -266, 648, 48, view, 18);
        _warning.color = new Color(1, .79f, .38f, 1);
        Plugin.Logger.LogInfo("Native registration panel created.");
    }

    private static GameObject RectObject(string name, Transform parent)
    {
        var go = new GameObject(name, new Il2CppSystem.Type[] { Il2CppType.Of<RectTransform>() });
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static TextMeshProUGUI Label(Transform parent, string id, string text, float x, float y,
        float width, float height, TournamentOverview view, float fontSize)
    {
        var go = RectObject(id, parent);
        Place(go.GetComponent<RectTransform>(), x, y, width, height);
        var label = go.AddComponent<TextMeshProUGUI>();
        label.font = view._name.font;
        label.fontSize = fontSize;
        label.enableAutoSizing = true; label.fontSizeMin = 15; label.fontSizeMax = fontSize;
        label.enableWordWrapping = true; label.richText = false;
        label.color = Color.white;
        label.raycastTarget = false;
        label.text = text;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        return label;
    }

    private Button MakeButton(Transform parent, string id, float y, TournamentOverview view,
        bool academy, out TextMeshProUGUI caption)
    {
        var go = RectObject(id, parent);
        Place(go.GetComponent<RectTransform>(), 16, y, 648, 46);
        var image = go.AddComponent<Image>();
        image.color = new Color(.06f, .42f, .47f, 1);
        var button = go.AddComponent<Button>();
        button.targetGraphic = image;
        caption = Label(go.transform, "Caption", "", 12, 0, 624, 46, view, 20);
        caption.alignment = TextAlignmentOptions.Center;
        button.onClick.AddListener((Action)(() => Act(academy)));
        return button;
    }

    private static Button MakeRulesButton(Transform parent, TournamentOverview view, float x, float width, bool academy, out TMP_Text caption)
    {
        var button = NativeUi.Button(parent, "", view._name.font, () =>
        {
            var current = Current;
            var main = GlobalValues.DataTeam;
            var team = academy ? main?.GetAcademyTeam() : main;
            if (current?._tournament != null && team != null) TournamentRosterRulePanel.Open(current, current._tournament, team);
        }, height: 32);
        Place(button.GetComponent<RectTransform>(), x, -11, width, 32);
        caption = button.GetComponentInChildren<TMP_Text>();
        return button;
    }

    private void Refresh()
    {
        var visible = Current != null && Current.gameObject.activeInHierarchy
            && Current._tournament?.State == TournamentState.Registration;
        _canvas!.SetActive(visible);
        if (!visible) return;
        var t = Current!._tournament!;
        _header.text = UiText.T("Заявки составов", "Roster entries");
        _mainRulesCaption.text = UiText.T("Правила основы", "Main roster rules");
        var main = GlobalValues.DataTeam; var academy = main?.GetAcademyTeam();
        _mainRules.interactable = main != null;
        _academyRulesCaption.text = UiText.T("Правила академии", "Academy roster rules");
        _academyRules.gameObject.SetActive(academy != null && !ClubManagement.AcademyEntries.IsSupported(t));
        RefreshRow(t, main, UiText.Main, _mainStatus, _mainCaption, _mainButton);
        RefreshRow(t, academy, UiText.Academy, _academyStatus, _academyCaption, _academyButton);
        _warning.text = SiblingWarning(t, main, academy);
    }

    private static void RefreshRow(DataTournament t, DataTeam? team, string name,
        TextMeshProUGUI status, TextMeshProUGUI caption, Button button)
    {
        var registered = Rules.Registered(t, team);
        var reason = Rules.CannotEnter(t, team);
        status.text = $"{name}: {(registered ? UiText.T("заявка подана", "registered") : reason ?? UiText.T("может участвовать", "eligible"))}";
        caption.text = registered ? UiText.T($"Отменить заявку: {name}", $"Withdraw: {name}") : UiText.T($"Заявить: {name}", $"Register: {name}");
        button.interactable = registered || reason == null;
    }

    internal static string SiblingWarning(DataTournament t, DataTeam? main, DataTeam? academy)
    {
        if (Rules.Registered(t, main) && Rules.CannotEnter(t, academy) == null)
            return UiText.T("Заявлена только основа. Академия тоже может участвовать.", "Only the main team is registered. The academy is also eligible.");
        if (Rules.Registered(t, academy) && Rules.CannotEnter(t, main) == null)
            return UiText.T("Заявлена только академия. Основа тоже может участвовать.", "Only the academy is registered. The main team is also eligible.");
        return "";
    }

    private void Act(bool forAcademy)
    {
        var t = Current?._tournament;
        var team = forAcademy ? GlobalValues.DataTeam?.GetAcademyTeam() : GlobalValues.DataTeam;
        if (t?.State != TournamentState.Registration || team == null) return;
        var registered = Rules.Registered(t, team);
        if (registered)
        {
            TournamentEngine.Instance.UnregisterPlayer(t, team);
            Current?.Renew();
        }
        else if (Rules.CannotEnter(t, team) == null)
            PopupCreator.Instance.RegisterForTournament(t, team, (Action)(() => Current?.Renew()));
        Plugin.Logger.LogInfo($"Registration action: tournament={t.Name}, team={team.Name}, cancel={registered}");
        Refresh();
    }
}
