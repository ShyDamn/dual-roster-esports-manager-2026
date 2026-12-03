#if DUALROSTER_TESTING
using System.Text.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

internal sealed class CareerJourneyCapture
{
    private sealed record View(string FileName, string? Caption, string? CanvasName);
    private sealed record Snapshot(string Image, int Frame);

    private const float ViewSeconds = 3;
    private const float FrameInterval = 1 / 6f;
    private const string Hub = "DualRosterSeasonPanel";
    private static readonly View[] ClubViews =
    {
        new("home-ranking", null, null),
        new("club-hub", null, Hub),
        new("academy", "Академия и составы", "DualRosterClubOperations"),
        new("pro-league", "Путь в Pro League", "DualRosterOpenCups"),
        new("bounty", "Кубок Bounty", "DualRosterBountyCup"),
        new("maps-and-bootcamp", "Ротация карт и буткемп", "DualRosterMapRotation"),
        new("sponsors", "Обязательства перед спонсорами", "DualRosterSponsorObligations"),
        new("forecast", "Прогноз на 90 дней", "DualRosterFinanceReport"),
        new("scout-report", "Отчёт скаута", "DualRosterScoutingReport"),
        new("player-portrait", null, null)
    };
    private static readonly View[] TournamentViews =
    {
        new("tournament-group", null, null),
        new("tournament-playoff", null, null),
        new("match-details", null, null)
    };

    private readonly string _capture;
    private readonly string _frames;
    private readonly List<Snapshot> _screens = new();
    private readonly View[] _views;
    private readonly bool _tournament;
    private TournamentDemoScreens? _tournamentScreens;
    private float _nextFrame, _viewStarted;
    private int _frame, _view;
    private bool _started, _waitForFiles;

    internal CareerJourneyCapture(bool tournament)
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked test career.");
        var output = Environment.GetEnvironmentVariable("DUALROSTER_CAPTURE_ROOT");
        if (string.IsNullOrWhiteSpace(output)) throw new InvalidOperationException("A capture directory is required.");
        _capture = Path.GetFullPath(output);
        _frames = Path.Combine(_capture, "frames");
        Directory.CreateDirectory(_frames);
        _tournament = tournament;
        _views = tournament ? TournamentViews : ClubViews;
    }

    internal bool Update()
    {
        var now = Time.unscaledTime;
        if (!_started)
        {
            if (!ClubManagement.ClubMenuChecks.HasHomeRanking()) return false;
            _started = true;
            _viewStarted = now;
            Shared.UiText.LanguageProvider = () => "ru";
            if (_tournament)
            {
                _tournamentScreens = new TournamentDemoScreens();
                _tournamentScreens.OpenGroup();
            }
        }

        if (_waitForFiles) return Finish();
        if (now >= _nextFrame)
        {
            _nextFrame = now + FrameInterval;
            ScreenCapture.CaptureScreenshot(Path.Combine(_frames, $"frame-{++_frame:D5}.png"));
        }
        var active = _views[_view];
        if (now - _viewStarted >= 1 && _screens.Count == _view)
        {
            if (active.CanvasName != null) _ = FindCanvas(active.CanvasName);
            CaptureStill(active.FileName);
        }
        if (now - _viewStarted < ViewSeconds) return false;
        var next = _view + 1;
        if (next == _views.Length)
        {
            _waitForFiles = true;
            return false;
        }
        if (_tournamentScreens != null)
        {
            if (next == 1) _tournamentScreens.OpenPlayoff();
            else _tournamentScreens.OpenMatch();
        }
        else ShowNext(active, _views[next]);
        _view = next;
        _viewStarted = now;
        return false;
    }

    private void CaptureStill(string file)
    {
        var name = file + ".png";
        _screens.Add(new Snapshot(name, _frame));
        Plugin.Logger.LogInfo($"CAREER CAPTURE VIEW: {file} frame={_frame}");
    }

    private bool Finish()
    {
        if (!File.Exists(Path.Combine(_frames, $"frame-{_frame:D5}.png"))) return false;
        foreach (var still in _screens)
            File.Copy(Path.Combine(_frames, $"frame-{still.Frame:D5}.png"), Path.Combine(_capture, still.Image));
        File.WriteAllText(Path.Combine(_capture, "frames.json"), JsonSerializer.Serialize(new
        {
            frameRate = 6, frames = _frame, screenshots = _screens
        }));
        if (_tournament) Plugin.Logger.LogInfo("NATIVE TOURNAMENT UI CHECKS PASSED");
        return true;
    }

    private static void ShowNext(View active, View next)
    {
        if (active.CanvasName is { } current && current != Hub) Click(FindCanvas(current), "Закрыть");
        if (next.CanvasName == null)
        {
            var navigation = MainWindows.Instance ?? throw new InvalidOperationException("The career navigator is missing.");
            navigation.ClickPlayer("dnok");
            return;
        }
        if (active.CanvasName != Hub)
        {
            var entry = GameObject.Find(ClubManagement.CareerClubMenu.Name)?.GetComponent<Button>();
            if (entry == null) throw new InvalidOperationException("The Dual Roster sidebar button is missing.");
            entry.onClick.Invoke();
        }
        if (next.Caption is { } label) Click(FindCanvas(Hub), label);
    }

    private static Transform FindCanvas(string name) => UnityEngine.Object.FindObjectsOfType<Canvas>()
        .FirstOrDefault(canvas => canvas != null && canvas.name == name)?.transform ??
        throw new InvalidOperationException($"Panel {name} was not displayed.");

    private static void Click(Transform root, string caption)
    {
        var control = root.GetComponentsInChildren<TMP_Text>().FirstOrDefault(text => text.text == caption)?.GetComponentInParent<Button>();
        if (control == null) throw new InvalidOperationException($"The visible action {caption} is missing in {root.name}.");
        control.onClick.Invoke();
    }
}
#endif
