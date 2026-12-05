using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DualRoster.Development;
using DualRoster.Shared;

namespace DualRoster;

/// <summary>Native UGUI youth report. Mount with AddComponent and open from the player scouting page.</summary>
public sealed class DevelopmentPanel : MonoBehaviour
{
    public DevelopmentPanel(IntPtr pointer) : base(pointer) { }
    private static DevelopmentPanel? _instance;
    private GameObject? _root, _body;
    private TMP_FontAsset? _font;
    private float _next;
    private int _lastSnapshotMonth = int.MinValue;
    private int _renderedMonth = int.MinValue;
    private bool _renderedLanguage;

    public void Awake() => _instance = this;

    public static void Show()
    {
        try
        {
            var scouting = Resources.FindObjectsOfTypeAll<ScoutingWindow>()
                .FirstOrDefault(window => window != null && window._playerScouting != null &&
                    window._playerScouting.gameObject.activeInHierarchy);
            if (scouting?._playerScouting != null) Show(scouting._playerScouting.transform);
        }
        catch (Exception e) { Plugin.Logger.LogError($"Scouting panel could not open: {e}"); }
    }

    public static void Show(Transform parent)
    {
        try { _instance?.Open(parent); }
        catch (Exception e) { Plugin.Logger.LogError($"Scouting panel could not open: {e}"); }
    }

    public void Update()
    {
        if (Time.unscaledTime < _next) return;
        _next = Time.unscaledTime + 1;
        try
        {
            var main = GlobalValues.DataTeam;
            if (main != null)
            {
                var date = DevelopmentDiagnostics.CurrentGameDate;
                var month = date.Year * 12 + date.Month;
                if (_lastSnapshotMonth != month)
                {
                    ProgressJournal.RecordMonthly(date, DevelopmentDiagnostics.CaptureWorld());
                    _lastSnapshotMonth = month;
                }
                if (_root != null && _root.activeInHierarchy && (_renderedMonth != month || _renderedLanguage != UiText.IsRussian))
                    Render();
            }
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Scouting panel refresh failed: {e.Message}"); }
    }

    private void Open(Transform parent)
    {
        if (GlobalValues.DataTeam == null || parent == null || !parent.gameObject.activeInHierarchy) return;
        if (_root != null && _root.transform.parent != parent)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
            _body = null;
            _font = null;
        }
        if (_root == null)
        {
            _root = NativeUi.InPage(parent, "DualRosterScoutingReport", out var font);
            _font = font;
        }
        _root.SetActive(true);
        Render();
    }

    private void Close()
    {
        if (_root != null) UnityEngine.Object.Destroy(_root);
        _root = null;
        _body = null;
        _font = null;
    }

    private void Render()
    {
        if (_root == null || _font == null) return;
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        var report = ScoutingReport.Build(main, academy);
        var today = DevelopmentDiagnostics.CurrentGameDate;
        _renderedMonth = today.Year * 12 + today.Month;
        _renderedLanguage = UiText.IsRussian;
        if (_body != null) { _body.SetActive(false); UnityEngine.Object.Destroy(_body); }
        _body = NativeUi.Column(_root.transform, "ScoutingBody", 0, 12);
        NativeUi.Stretch(_body, 70, 52, 70, 52);

        var heading = NativeUi.Row(_body.transform, "Heading", 52);
        heading.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        NativeUi.Label(heading.transform, UiText.T("Отчёт скаута · молодые игроки", "Scouting report · young players"), _font, 29, 52);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, Close);
        close.GetComponent<LayoutElement>().preferredWidth = 180;
        close.GetComponent<LayoutElement>().flexibleWidth = 0;

        var status = UiText.T("Мир: активных игроков {0}; до 21 года {1} ({2})",
            "World: {0} active players; under 21: {1} ({2})");
        NativeUi.Label(_body.transform, string.Format(UiText.Culture, status, report.ActivePlayers,
            report.Under21, report.Under21Share.ToString("P1", UiText.Culture)), _font, 22, 42);
        NativeUi.Label(_body.transform,
            UiText.T($"В составах клуба до 24 лет: основа {report.MainTeamProspects}, академия {report.AcademyProspects}.",
                $"Club players under 24: main {report.MainTeamProspects}, academy {report.AcademyProspects}."), _font, 20, 38);
        NativeUi.Label(_body.transform, UiText.T("Возрастные когорты: ", "Age cohorts: ") +
            string.Join(" · ", report.Cohorts.Select(row => $"{row.Label}: {row.Count}")), _font, 20, 40);
        var correction = PopulationBalance.Evaluate();
        var correctionStatus = !PopulationBalance.Enabled
            ? UiText.T("Поправка пула отключена.", "Population correction is off.")
            : correction.Apply
            ? UiText.T($"Сейчас: {correction.Reason}. При следующем штатном цикле шанс wonderkid вырастет на {correction.Increase:P0}, без дополнительных рождений.",
                $"Ready: {correction.Reason}. The next native cycle raises wonderkid chance by {correction.Increase:P0}, without adding births.")
            : UiText.T($"Поправка пула: {correction.Reason}.", $"Population correction: {correction.Reason}.");
        NativeUi.Label(_body.transform, correctionStatus, _font, 18, 54);
        NativeUi.Button(_body.transform,
            PopulationBalance.Enabled
                ? UiText.T("Отключить осторожную поправку пула", "Disable cautious population correction")
                : UiText.T("Включить осторожную поправку пула", "Enable cautious population correction"),
            _font, () => { PopulationBalance.SetEnabled(!PopulationBalance.Enabled); Render(); });
        NativeUi.Label(_body.transform,
            UiText.T("Прогресс сравнивается с замером, сделанным как минимум шесть месяцев назад. История начинается после подключения Dual Roster и хранится отдельно от сохранения игры.",
                "Progress compares against the nearest saved observation at least six months old. History begins after Dual Roster is installed and is stored outside the game save."),
            _font, 18, 58);

        var viewportObject = NativeUi.Rect("ProspectsViewport", _body.transform);
        var layout = viewportObject.AddComponent<LayoutElement>(); layout.minHeight = 140; layout.flexibleHeight = 1;
        var viewport = viewportObject.AddComponent<Image>(); viewport.color = new Color(.10f, .13f, .18f, .9f);
        viewportObject.AddComponent<Mask>().showMaskGraphic = false;
        var scroll = viewportObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.scrollSensitivity = 38;
        var content = NativeUi.Rect("ProspectRows", viewportObject.transform);
        var contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1); contentRect.anchorMax = new Vector2(1, 1); contentRect.pivot = new Vector2(.5f, 1);
        contentRect.offsetMin = Vector2.zero; contentRect.offsetMax = Vector2.zero;
        var column = content.AddComponent<VerticalLayoutGroup>(); column.spacing = 8; column.padding = new RectOffset(14, 14, 12, 12);
        column.childControlWidth = column.childControlHeight = true; column.childForceExpandWidth = true; column.childForceExpandHeight = false;
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewportObject.GetComponent<RectTransform>(); scroll.content = contentRect;

        if (report.Prospects.Count == 0)
            NativeUi.Label(content.transform, UiText.T("В мире пока нет доступных игроков до 24 лет.", "No available players under 24 were found in the world."), _font, 22, 70);
        foreach (var player in report.Prospects)
        {
            var card = NativeUi.Column(content.transform, "Prospect", 12, 3);
            NativeUi.Height(card, 94);
            card.AddComponent<Image>().color = new Color(.15f, .18f, .24f, 1);
            var club = player.IsMainRoster ? UiText.Main : player.IsAcademyRoster ? UiText.Academy : "";
            var label = $"{player.Name} · {player.Age}" + (club.Length == 0 ? "" : $" · {club}");
            NativeUi.Label(card.transform, label, _font, 22, 35);
            var progress = player.ChangeOverSixMonths is float delta
                ? (delta >= 0 ? "+" : "") + delta.ToString("0.0", UiText.Culture)
                : UiText.T("нет 6-мес. истории", "no 6-month history");
            NativeUi.Label(card.transform,
                UiText.T($"Рейтинг {player.Rating:0.0} · потенциал {player.Potential:0.0} · PR {player.PrRating} · изменение {progress}",
                    $"Rating {player.Rating:0.0} · potential {player.Potential:0.0} · PR {player.PrRating} · change {progress}"), _font, 19, 38);
        }
    }
}
