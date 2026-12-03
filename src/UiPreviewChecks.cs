#if DUALROSTER_TESTING
using UnityEngine;

namespace DualRoster;

public sealed class UiPreviewChecks : MonoBehaviour
{
    public UiPreviewChecks(IntPtr pointer) : base(pointer) { }
    private static float _start;
    private static CareerJourneyCapture? _journey;
    private bool _captured;
    internal static void Begin() => _start = Time.unscaledTime;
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
        if (!_captured && Time.unscaledTime > _start + 3)
        {
            _captured = true; ScreenCapture.CaptureScreenshot(path);
        }
        if (_captured && Time.unscaledTime > _start + 6)
        {
            _start = 0;
            if (File.Exists(path)) Plugin.Logger.LogInfo("UI CAPTURE PASSED: " + path);
            else Plugin.Logger.LogError("UI CAPTURE FAILED: " + path);
            Application.Quit();
        }
    }
}
#endif
