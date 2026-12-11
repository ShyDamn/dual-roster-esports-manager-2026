#if DUALROSTER_TESTING
using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.TournamentFormats;

internal static class TournamentRouteNativeChecks
{
    internal static void VerifyOpening(DataTournament tournament, int firstMinute, IReadOnlyList<int> laterMinutes)
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "tournament route uses a marked isolated career");
        var club = GlobalValues.DataTeam;
        var academy = club.GetAcademyTeam();
        var route = new TournamentRoute(tournament, club, academy, GlobalValues.CurrentDate.Date.Ticks);
        FeatureChecks.Check(route.Main.HasEntry && route.Main.NextMinute == firstMinute && route.Main.NextSeries != null,
            "the main roster route reads the actual opening series");
        if (academy is { IsDisbanded: false })
            FeatureChecks.Check(route.Academy is { HasEntry: false, NextSeries: null },
                "an unregistered academy never receives the main roster's series");

        var menu = MainWindows.Instance;
        try
        {
            menu.SwitchWindows("tournament", tournament, false);
            var window = menu._currentWindow?.TryCast<TournamentWindow>();
            FeatureChecks.Check(window != null && window._tournament?.Id == tournament.Id,
                "the selected fixture opens in the native tournament window");
            window!.ShowOverview();
            var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
            FeatureChecks.Check(overview != null && overview._tournament.Id == tournament.Id,
                "the fixture is open in the normal native Overview tab");
            Canvas.ForceUpdateCanvases();
            var panel = overview.transform.Find(TournamentRouteOverviewPatch.PanelName);
            CheckPanel(panel, firstMinute, laterMinutes, "Overview");
            var bounds = BoundsOf(overview.transform, panel);
            var nativeText = overview.GetComponentsInChildren<TMP_Text>(false).Where(label =>
                label.enabled && !string.IsNullOrWhiteSpace(label.text) && !label.transform.IsChildOf(panel));
            var nativeButtons = overview.GetComponentsInChildren<Button>(false).Where(button =>
                button.enabled && !button.transform.IsChildOf(panel));
            FeatureChecks.Check(nativeText.All(label => !bounds.Overlaps(BoundsOf(overview.transform, label.transform))) &&
                nativeButtons.All(button => !bounds.Overlaps(BoundsOf(overview.transform, button.transform))),
                "the Overview route occupies its own space alongside native text and buttons");
        }
        finally { menu.SwitchWindows("home"); }

        var home = UnityEngine.Object.FindObjectOfType<HomeWindow_rd2>();
        FeatureChecks.Check(home != null, "the native Home window is visible");
        Canvas.ForceUpdateCanvases();
        var homePanel = home.GetComponentsInChildren<Transform>(false)
            .FirstOrDefault(transform => transform.name == TournamentRouteHomePatch.PanelName);
        CheckPanel(homePanel, firstMinute, laterMinutes, "Home");
        var holder = home.todayMatchesHolder;
        FeatureChecks.Check(!holder.gameObject.activeInHierarchy ||
            !BoundsOf(home.transform, homePanel!).Overlaps(BoundsOf(home.transform, holder)),
            "the Home route has a separate row above native match cards");
    }

    private static void CheckPanel(Transform? panel, int firstMinute, IReadOnlyList<int> laterMinutes, string view)
    {
        FeatureChecks.Check(panel != null && panel.gameObject.activeInHierarchy, $"{view} displays the route in its native window");
        var label = panel.GetComponentInChildren<TMP_Text>();
        FeatureChecks.Check(label != null && label.text.Contains(UiText.Main, StringComparison.Ordinal) &&
            label.text.Contains(Clock(firstMinute), StringComparison.Ordinal), $"{view} shows the opening series for the correct roster");
        var conditional = UiText.T("По итогам серии", "Depending on result");
        var conditionalLine = label.text.Split('\n').FirstOrDefault(line => line.StartsWith(conditional, StringComparison.Ordinal));
        FeatureChecks.Check(laterMinutes.Count == 0 || conditionalLine != null && laterMinutes.All(minute =>
            conditionalLine.Contains(Clock(minute), StringComparison.Ordinal)), $"{view} marks uncreated waves as conditional");
        FeatureChecks.Check(label.rectTransform.rect.height + 1 >= label.preferredHeight,
            $"{view} can display the full route text at {Screen.width}×{Screen.height}, " +
            $"label={label.rectTransform.rect.width:F0}×{label.rectTransform.rect.height:F0}, preferred={label.preferredHeight:F0}");
    }

    private static Rect BoundsOf(Transform root, Transform child)
    {
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root, child);
        return Rect.MinMaxRect(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y);
    }

    private static string Clock(int minute) => FormattableString.Invariant($"{minute / 60:00}:{minute % 60:00}");
}
#endif
