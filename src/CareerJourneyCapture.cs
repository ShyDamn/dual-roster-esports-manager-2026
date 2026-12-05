#if DUALROSTER_TESTING
using System.Text.Json;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DualRoster;

internal sealed class CareerJourneyCapture
{
    private sealed record View(string FileName, string? Route = null, string? ActionName = null,
        string? PageName = null, string? SecondAction = null);
    private sealed record Snapshot(string Image, int Frame);

    private const float ViewSeconds = 3;
    private const float FrameInterval = 1 / 6f;
    private static readonly View[] ClubViews =
    {
        new("home-ranking"),
        new("academy", "squad", "DualRosterNativeAcademyOperationsButton", "DualRosterClubOperations"),
        new("academy-recruitment", "squad", "DualRosterNativeAcademyPathwayButton", "DualRosterAcademyPathway"),
        new("tournaments-list", "tournaments", PageName: "DualRosterTournamentExtras"),
        new("pro-league", "tournaments", "DualRosterOpenCupsAction", "DualRosterOpenCups"),
        new("bounty", "tournaments", "DualRosterBountyAction", "DualRosterBountyCup"),
        new("maps-and-bootcamp", "training", NativeClubActions.MapAction, "DualRosterMapRotation"),
        new("sponsors", "sponsors", NativeClubActions.SponsorAction, "DualRosterSponsorObligations"),
        new("forecast", "finances", "NativeFinanceTab", "NativeFinanceForecastView", "NativeFinanceForecastTab"),
        new("scouting-players", "scouting", PageName: "DualRosterNativeYouthReportButton"),
        new("scout-report", "scouting", "DualRosterNativeYouthReportButton", "DualRosterScoutingReport"),
        new("player-portrait")
    };
    private static readonly View[] TournamentViews =
    {
        new("tournament-group"),
        new("tournament-playoff"),
        new("match-details")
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
            if (active.PageName != null) _ = FindPage(active.PageName);
            if (active.FileName == "scouting-players") VerifyScoutingPlacement();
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
        var navigation = MainWindows.Instance ?? throw new InvalidOperationException("The career navigator is missing.");
        if (next.Route == null)
        {
            var player = DataPlayers.Get("donk") ?? DataPlayers.Get("dnok") ?? throw new InvalidOperationException("The test player is missing.");
            navigation.ClickPlayer(player.Id);
            return;
        }
        if (next.Route == active.Route && active.ActionName != null && active.PageName != null)
        {
            Click(FindPage(active.PageName).GetComponentsInChildren<TMP_Text>().FirstOrDefault(text => text.text == "Закрыть")
                ?.GetComponentInParent<Button>(), "Закрыть");
        }
        else navigation.SwitchWindows(next.Route);
        if (next.Route == "squad") UnityEngine.Object.FindObjectOfType<SquadWindow>()?.GoToAcademy();
        if (next.Route == "scouting") navigation._scouting.TryCast<ScoutingWindow>()?.ShowPlayer();
        if (next.ActionName is { } action) Click(FindPage(action).GetComponent<Button>(), action);
        if (next.SecondAction is { } second) Click(FindPage(second).GetComponent<Button>(), second);
    }

    private static GameObject FindPage(string name) => GameObject.Find(name) ??
        throw new InvalidOperationException($"The native page did not display {name}.");

    internal static void VerifyScoutingPlacement()
    {
        var action = FindPage("DualRosterNativeYouthReportButton").GetComponent<RectTransform>();
        var canvas = action.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(camera, action.TransformPoint(action.rect.center))
        };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>()?.transform != action)
            throw new InvalidOperationException("The native scouting footer does not expose the youth progress action to a pointer click.");
    }

    private static void Click(Button? control, string name)
    {
        if (control == null || !control.interactable) throw new InvalidOperationException($"The visible action {name} is unavailable.");
        control.onClick.Invoke();
    }
}
#endif
