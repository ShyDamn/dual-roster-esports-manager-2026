using DualRoster.Shared;
using DualRoster.Identity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.ClubManagement;

internal static class CareerClubMenu
{
    internal const string Name = "DualRosterClubMenu";
    private static Transform? _entry;
    private static TMP_Text? _teamCaption;
    private static string? _captionTeamId, _previousCaption;
    private static float _nextTitleUpdate;

    internal static void Ensure()
    {
        var team = GlobalValues.DataTeam;
        if (team == null) return;
        if (_entry != null)
        {
            if (Time.unscaledTime < _nextTitleUpdate) return;
            _nextTitleUpdate = Time.unscaledTime + .5f;
            UpdateHeader(team);
            return;
        }
        var navigation = UnityEngine.Object.FindObjectOfType<TopMenuLogoAndName>();
        if (navigation != null) Bind(navigation);
    }

    internal static void Bind(TopMenuLogoAndName navigation)
    {
        var team = GlobalValues.DataTeam;
        if (team == null || navigation._allLeftButtons == null) return;
        var finances = navigation._allLeftButtons.FirstOrDefault(button => button != null && button.name == "finances");
        if (finances == null || finances.transform.parent is not { } sidebar) return;
        _teamCaption = navigation._team;
        _captionTeamId = null;
        UpdateHeader(team);
        _entry = sidebar.Find(Name);
        if (_entry != null) return;
        var font = finances.GetComponentInChildren<TMP_Text>()?.font ?? NativeUi.Font();
        if (font == null) return;

        var nativeRow = finances.GetComponent<RectTransform>();
        if (nativeRow.rect.width <= 0 || nativeRow.rect.height <= 0) return;
        var entry = NativeUi.Button(sidebar, "Dual Roster", font, FinanceReportPanel.OpenClubHub, true, nativeRow.rect.height);
        entry.GetComponent<RectTransform>().sizeDelta = nativeRow.rect.size;
        var caption = entry.GetComponentInChildren<TMP_Text>();
        caption.enableWordWrapping = false;
        entry.name = Name;
        entry.transform.SetSiblingIndex(finances.transform.GetSiblingIndex() + 1);
        _entry = entry.transform;
    }

    private static void UpdateHeader(DataTeam team)
    {
        if (_teamCaption == null) return;
        var current = _teamCaption.text;
        if (_captionTeamId == team.Id && _previousCaption == current) return;
        var alias = IdentityAliasRuntime.TeamDisplayName(team);
        if (alias.Length > 0 && current != alias) _teamCaption.text = alias;
        _captionTeamId = team.Id;
        _previousCaption = _teamCaption.text;
    }
}
