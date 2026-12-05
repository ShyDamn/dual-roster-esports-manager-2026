using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.RegionalVrs;

/// <summary>Filters the existing home ranking rows and preserves their native club navigation.</summary>
internal sealed class RegionalRankingDisplay
{
    internal const string FilterName = "DualRosterVrsRegions";
    private static RegionalRankingDisplay? _visible;

    private readonly HomeWindow_rd2 _home;
    private readonly GameObject _strip;
    private readonly TMP_Text? _heading;
    private readonly string? _globalTitle;
    private readonly Dictionary<VrsRegion, Button> _tabs = new();
    private readonly Dictionary<GameObject, bool> _stageLabels = new();
    private readonly Button _global;
    private VrsRegion? _region;

    private RegionalRankingDisplay(HomeWindow_rd2 home, Transform host, TMP_FontAsset font)
    {
        _home = home;
        _heading = host.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(text => text.text.Contains("ERS", StringComparison.OrdinalIgnoreCase));
        _globalTitle = _heading?.text;
        _strip = NativeUi.Row(host, FilterName, 25);
        _strip.GetComponent<LayoutElement>().ignoreLayout = true;
        _strip.GetComponent<HorizontalLayoutGroup>().spacing = 3;
        var rect = _strip.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
        rect.anchoredPosition = new Vector2(-7, 0);
        rect.sizeDelta = new Vector2(245, 25);

        _global = CreateTab("all", UiText.T("Мир", "Global"), font, null);
        foreach (var region in VrsRegions.All)
            _tabs.Add(region, CreateTab(region.ToString(), Name(region), font, region));
    }

    internal static void Renew(HomeWindow_rd2 home)
    {
        if (home.ranksScrollRect?.transform.parent is not { } host ||
            home.ranks is not { Length: > 0 } rows || rows[0]?.nameTxt?.font is not { } font) return;
        if (_visible == null || _visible._home != home || _visible._strip == null)
            _visible = new RegionalRankingDisplay(home, host, font);
        _visible.PaintTabs();
        if (_visible._region is { } region) _visible.Render(region);
    }

    private Button CreateTab(string id, string title, TMP_FontAsset font, VrsRegion? region)
    {
        var button = NativeUi.Button(_strip.transform, title, font, () => Select(region), height: 25);
        button.name = "VrsRegion" + id;
        var label = button.GetComponentInChildren<TMP_Text>();
        NativeUi.Stretch(label.gameObject, 4, 2, 4, 2);
        label.fontSizeMin = 10;
        label.fontSizeMax = 14;
        label.enableWordWrapping = false;
        return button;
    }

    private void Select(VrsRegion? region)
    {
        _region = region;
        if (region is { } selected) Render(selected);
        else RestoreGlobal();
        PaintTabs();
    }

    private void PaintTabs()
    {
        Paint(_global, _region == null, UiText.T("Мир", "Global"));
        foreach (var (region, button) in _tabs) Paint(button, region == _region, Name(region));
    }

    private static void Paint(Button button, bool selected, string caption)
    {
        button.targetGraphic.color = selected ? new Color(.05f, .39f, .36f, 1) : new Color(.16f, .20f, .27f, 1);
        button.GetComponentInChildren<TMP_Text>().text = caption;
    }

    private void Render(VrsRegion region)
    {
        HideStageLabels();
        if (_heading != null) _heading.text = UiText.T("Рейтинг VRS", "VRS standings") + " · " + Name(region);
        var byRegion = NativeRegionalMajor.CurrentRosterTable().Where(team => team.Region == region).ToArray();
        var displayed = 0;
        var ours = GlobalValues.DataTeam?.Id;
        foreach (var row in Rows())
        {
            var team = displayed < byRegion.Length ? DataTeams.Get(byRegion[displayed].Id) : null;
            row.gameObject.SetActive(team != null);
            if (team == null) continue;
            var rank = ++displayed;
            row.Setup(team.Id, rank, rank, team.Name, team.ERS, ours == team.Id, _home.hightLightColor);
        }
        _home.ranksScrollRect.verticalNormalizedPosition = 1f;
    }

    private IEnumerable<HomeRankObj> Rows()
    {
        foreach (var row in _home.ranks)
            if (row != null) yield return row;
        if (_home.additionalRanks == null) yield break;
        foreach (var row in _home.additionalRanks)
            if (row != null) yield return row;
    }

    private void HideStageLabels()
    {
        var content = _home.ranksScrollRect.content;
        if (content == null) return;
        foreach (var label in content.GetComponentsInChildren<TMP_Text>(true))
            if (label.text.StartsWith("STAGE ", StringComparison.OrdinalIgnoreCase) || label.text.StartsWith("ЭТАП ", StringComparison.OrdinalIgnoreCase))
                Hide(label.gameObject);
        Hide(_home.additionalRanksSeparator);
        Hide(_home.additionalRanksSeparatorDots);
    }

    private void Hide(GameObject? obj)
    {
        if (obj == null) return;
        _stageLabels.TryAdd(obj, obj.activeSelf);
        obj.SetActive(false);
    }

    private void RestoreGlobal()
    {
        if (_heading != null && _globalTitle != null) _heading.text = _globalTitle;
        foreach (var (label, active) in _stageLabels)
            if (label != null) label.SetActive(active);
        _stageLabels.Clear();
        _home.SetupRanks();
    }

    private static string Name(VrsRegion region) => region switch
    {
        VrsRegion.Europe => UiText.T("Европа", "Europe"),
        VrsRegion.Americas => UiText.T("Америка", "Americas"),
        _ => UiText.T("Азия", "Asia")
    };
}

[HarmonyPatch(typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.SetupRanks))]
internal static class NativeRegionalRankingPatch
{
    private static void Postfix(HomeWindow_rd2 __instance)
    {
        try { RegionalRankingDisplay.Renew(__instance); }
        catch (Exception exception) { Plugin.Logger.LogWarning($"Regional VRS controls unavailable: {exception.Message}"); }
    }
}
