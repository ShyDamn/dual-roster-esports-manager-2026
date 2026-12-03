using DualRoster.IdentityMessaging;
using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.Identity;

/// <summary>Restores aliases after tournament parent views finish populating their native child rows.</summary>
internal static class TournamentIdentityDisplay
{
    internal static void RewriteChildren(UnityEngine.Component? view)
    {
        if (view == null) return;
        foreach (var label in view.GetComponentsInChildren<TMP_Text>(true))
        {
            if (label == null) continue;
            var current = label.text;
            var replacement = IdentityMessageDisplay.RestoreVisibleNames(current);
            if (!string.Equals(current, replacement, StringComparison.Ordinal)) label.text = replacement;
        }

        foreach (var swissMatch in view.GetComponentsInChildren<TournamentGroupSwissMatch>(true))
            if (swissMatch != null) UpdateSwissMatchTeamNames(swissMatch);
    }

    internal static void RewriteTournamentWindow(TournamentWindow window)
    {
        if (window == null) return;
        RewriteChildren(window._groupstage);
        RewriteChildren(window._deGroupstage);
        RewriteChildren(window._playoff);
    }

    private static void UpdateSwissMatchTeamNames(TournamentGroupSwissMatch match)
    {
        var pair = match.Pair;
        var firstId = FirstNonEmpty(pair?.Team1Id, match._match?.Team1Id);
        var secondId = FirstNonEmpty(pair?.Team2Id, match._match?.Team2Id);
        UpdateSwissTeamName(match._team1?._logo, match._timeMatch, "DualRosterTeamName1", firstId);
        UpdateSwissTeamName(match._team2?._logo, match._timeMatch, "DualRosterTeamName2", secondId);
    }

    private static void UpdateSwissTeamName(Image? logo, TMP_Text? style, string objectName, string? teamId)
    {
        if (logo == null || style == null) return;
        var label = FindOrCreateLabel(logo.rectTransform, style, objectName);
        if (label == null) return;

        var team = string.IsNullOrWhiteSpace(teamId) ? null : DataTeams.Get(teamId);
        var nick = team == null
            ? string.Empty
            : IdentityAliasRuntime.Map.GetTeamNick(team.Id, team.Nick ?? string.Empty, team.Name);
        label.text = nick;
        label.gameObject.SetActive(!string.IsNullOrWhiteSpace(nick));
    }

    private static TMP_Text? FindOrCreateLabel(RectTransform parent, TMP_Text style, string objectName)
    {
        var existing = parent.Find(objectName);
        if (existing != null && existing.GetComponent<TextMeshProUGUI>() is { } cached) return cached;

        var gameObject = NativeUi.Rect(objectName, parent);
        var label = gameObject.AddComponent<TextMeshProUGUI>();
        label.font = style.font;
        label.fontSharedMaterial = style.fontSharedMaterial;
        label.fontSize = 13.5f;
        label.color = style.color;
        label.alignment = TextAlignmentOptions.Center;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;
        label.richText = false;

        var rect = label.rectTransform;
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -1f);
        rect.sizeDelta = new Vector2(Mathf.Max(96f, parent.rect.width * 2f), 18f);
        return label;
    }

    private static string? FirstNonEmpty(string? preferred, string? fallback) =>
        !string.IsNullOrWhiteSpace(preferred) ? preferred : fallback;
}

[HarmonyPatch(typeof(TournamentWindow), nameof(TournamentWindow.ShowGroupStage), new[] { typeof(int) })]
internal static class TournamentGroupStageIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(TournamentWindow __instance)
    {
        TournamentIdentityDisplay.RewriteChildren(__instance._groupstage);
        TournamentIdentityDisplay.RewriteChildren(__instance._deGroupstage);
    }
}

[HarmonyPatch(typeof(TournamentWindow), nameof(TournamentWindow.ShowPlayOff))]
internal static class TournamentPlayoffIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(TournamentWindow __instance) => TournamentIdentityDisplay.RewriteChildren(__instance._playoff);
}

[HarmonyPatch(typeof(TournamentWindow), nameof(TournamentWindow.Renew))]
internal static class TournamentWindowRenewIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(TournamentWindow __instance) => TournamentIdentityDisplay.RewriteTournamentWindow(__instance);
}

[HarmonyPatch(typeof(PopupMatchDetails), nameof(PopupMatchDetails.Init), new[] { typeof(string) })]
internal static class PopupMatchDetailsIdentityPatch
{
    [HarmonyPostfix]
    private static void Postfix(PopupMatchDetails __instance) => TournamentIdentityDisplay.RewriteChildren(__instance);
}
