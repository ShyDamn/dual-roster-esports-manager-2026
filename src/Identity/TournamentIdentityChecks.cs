#if DUALROSTER_TESTING
using DualRoster.IdentityMessaging;
using TMPro;

namespace DualRoster.Identity;

/// <summary>Opens native tournament views and asserts their final on-screen identity text in marked test runs.</summary>
internal static class TournamentIdentityChecks
{
    internal static void CaptureGroupStage(TournamentWindow window, int stageIndex, string nativeName, string displayName)
    {
        RequireTestMode();
        ArgumentNullException.ThrowIfNull(window);
        window.ShowGroupStage(stageIndex);
        UnityEngine.Component? groupView = window._deGroupstage != null && window._deGroupstage.gameObject.activeInHierarchy
            ? window._deGroupstage
            : window._groupstage;
        if (groupView == null || !groupView.gameObject.activeInHierarchy)
            throw new InvalidOperationException("IDENTITY GROUP CAPTURE FAILED: the selected group view is not active.");
        LogGroupStageProbe(window, groupView);
        AssertIdentity(groupView, nativeName, displayName, "group stage");
        Plugin.Logger.LogInfo("IDENTITY TOURNAMENT GROUP CAPTURE PASSED");
    }

    internal static void CapturePlayoff(TournamentWindow window, string nativeName, string displayName)
    {
        RequireTestMode();
        ArgumentNullException.ThrowIfNull(window);
        window.ShowPlayOff();
        AssertIdentity(window._playoff, nativeName, displayName, "playoff bracket");
        Plugin.Logger.LogInfo("IDENTITY TOURNAMENT PLAYOFF CAPTURE PASSED");
    }

    internal static void CaptureMatchDetails(PopupMatchDetails popup, string matchId, string nativeName, string displayName)
    {
        RequireTestMode();
        ArgumentNullException.ThrowIfNull(popup);
        if (string.IsNullOrWhiteSpace(matchId)) throw new ArgumentException("A native match ID is required.", nameof(matchId));
        if (popup._setup == null || popup._setup._match == null || popup._setup._match.Id != matchId)
            throw new InvalidOperationException("IDENTITY MATCH CAPTURE FAILED: popup does not show the requested native match.");
        AssertIdentity(popup, nativeName, displayName, "match details");
        Plugin.Logger.LogInfo("IDENTITY MATCH DETAILS CAPTURE PASSED");
    }

    private static void RequireTestMode()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked isolated test save.");
    }

    private static void AssertIdentity(UnityEngine.Component? view, string nativeName, string displayName, string label)
    {
        if (view == null || !view.gameObject.activeInHierarchy)
            throw new InvalidOperationException($"IDENTITY {label.ToUpperInvariant()} CAPTURE FAILED: target view is unavailable or hidden.");
        var text = string.Join("\n", view.GetComponentsInChildren<TMP_Text>(true)
            .Where(item => item != null && item.enabled && item.gameObject.activeInHierarchy)
            .Select(item => item.text));
        FeatureChecks.Check(IdentityMessageDisplay.ContainsVisibleName(text, displayName), $"{label} displays {displayName}");
        FeatureChecks.Check(!IdentityMessageDisplay.ContainsVisibleName(text, nativeName), $"{label} hides native alias {nativeName}");
    }

    private static void LogGroupStageProbe(TournamentWindow window, UnityEngine.Component view)
    {
        var stageTypes = new List<string>();
        if (window._groupstage?._currentStage != null)
            stageTypes.Add($"standard={window._groupstage._currentStage.StageType}");
        if (window._deGroupstage?._groupA?._currentStage != null)
            stageTypes.Add($"DE-A={window._deGroupstage._groupA._currentStage.StageType}");
        if (window._deGroupstage?._groupB?._currentStage != null)
            stageTypes.Add($"DE-B={window._deGroupstage._groupB._currentStage.StageType}");

        var labels = view.GetComponentsInChildren<TMP_Text>(true)
            .Where(item => item != null && !string.IsNullOrWhiteSpace(item.text))
            .Take(10)
            .Select(item => $"active={item.gameObject.activeInHierarchy}: {item.text}");
        var pairs = view.GetComponentsInChildren<TournamentGroupSwissMatch>(true)
            .Where(item => item != null)
            .Take(10)
            .Select(item => $"active={item.gameObject.activeInHierarchy}, pair={item.Pair?.MatchId ?? "-"}, match={item._match?.Id ?? "-"}");
        var geometry = view.GetComponentsInChildren<TournamentGroupSwissMatch>(true)
            .Where(item => item != null)
            .Take(3)
            .Select(item => $"row={RectInfo(item.transform)}, team1={RectInfo(item._team1?._logo?.rectTransform)}, team2={RectInfo(item._team2?._logo?.rectTransform)}, time={RectInfo(item._timeMatch?.rectTransform)}, score={RectInfo(item._score?.rectTransform)}, vs={RectInfo(item._vs?.transform)}");
        Plugin.Logger.LogInfo($"IDENTITY GROUP PROBE: view={view.GetType().Name}; stages={string.Join(",", stageTypes)}; labels=[{string.Join(" | ", labels)}]; pairs=[{string.Join(" | ", pairs)}]; geometry=[{string.Join(" | ", geometry)}]");
    }

    private static string RectInfo(UnityEngine.Transform? transform)
    {
        if (transform is not UnityEngine.RectTransform rect) return transform == null ? "-" : $"{transform.name}:non-rect";
        var bounds = rect.rect;
        return $"{transform.name}:{bounds.width:0.#}x{bounds.height:0.#}@{rect.anchoredPosition},a={rect.anchorMin}->{rect.anchorMax},p={rect.pivot}";
    }
}
#endif
