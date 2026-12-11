#if DUALROSTER_TESTING
using UnityEngine;

namespace DualRoster;

public sealed class UiPreviewChecks : MonoBehaviour
{
    public UiPreviewChecks(IntPtr pointer) : base(pointer) { }
    private static float _start;
    private static CareerJourneyCapture? _journey;
    private static Action? _beforeCapture;
    private static Action? _afterCapture;
    private static float _verifyAfter;
    private bool _captured;
    internal static void Begin(Action? afterCapture = null, Action? beforeCapture = null, float verifyAfter = 6)
    {
        _beforeCapture = beforeCapture;
        _afterCapture = afterCapture;
        _verifyAfter = verifyAfter;
        _start = Time.unscaledTime;
    }
    internal static void BeginJourney(bool tournament) => _journey = new CareerJourneyCapture(tournament);
    public void Update()
    {
        if (_journey is { } journey)
        {
            try
            {
                if (!journey.Update()) return;
                Plugin.Logger.LogInfo("CAREER JOURNEY CAPTURE PASSED");
                Application.Quit();
            }
            catch (Exception error)
            {
                Plugin.Logger.LogError($"CAREER JOURNEY CAPTURE FAILED: {error}");
                Application.Quit(1);
            }
            _journey = null;
            return;
        }
        if (_start == 0) return;
        var path = Environment.GetEnvironmentVariable("DUALROSTER_UI_SCREENSHOT");
        if (string.IsNullOrEmpty(path)) return;
        if (_beforeCapture is { } prepare && Time.unscaledTime > _start + 2.5f)
        {
            _beforeCapture = null;
            try { prepare(); }
            catch (Exception error)
            {
                _start = 0;
                Plugin.Logger.LogError($"UI CAPTURE PREPARATION FAILED: {error}");
                Application.Quit(1);
            }
            return;
        }
        if (!_captured && Time.unscaledTime > _start + 3)
        {
            _captured = true; ScreenCapture.CaptureScreenshot(path);
        }
        if (_captured && Time.unscaledTime > _start + _verifyAfter)
        {
            _start = 0;
            try
            {
                _afterCapture?.Invoke();
                if (!File.Exists(path)) throw new FileNotFoundException("The native screenshot is missing.", path);
                Plugin.Logger.LogInfo("UI CAPTURE PASSED: " + path);
                Application.Quit();
            }
            catch (Exception error)
            {
                Plugin.Logger.LogError($"UI CAPTURE FAILED: {error}");
                Application.Quit(1);
            }
        }
    }
}
#endif
