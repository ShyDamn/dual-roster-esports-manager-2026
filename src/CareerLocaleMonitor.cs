using BepInEx;
using DualRoster.Shared;
using UnityEngine;

namespace DualRoster;

public sealed class CareerLocaleMonitor : MonoBehaviour
{
    public CareerLocaleMonitor(IntPtr pointer) : base(pointer) { }

    private bool _isRussian;
    private bool _initialized;
    private float _nextCheck;

    public void Update()
    {
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + .5f;
        var russian = UiText.IsRussian;
        if (_initialized && _isRussian == russian) return;
        _isRussian = russian;
        _initialized = true;

        PublishLanguage(russian);
        StickerDashboard.RefreshLabels();
        var invitation = Invitations.CurrentView;
        if (invitation != null && invitation.gameObject.activeInHierarchy) invitation.Refresh();
    }

    private static void PublishLanguage(bool russian)
    {
        try
        {
            var folder = Path.Combine(Paths.GameRootPath, "DualRoster");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "language.txt"), russian ? "ru" : "en");
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"Launcher language preference not saved: {error.Message}"); }
    }
}
