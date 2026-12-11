using System.Reflection;
using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.TournamentFormats;

[HarmonyPatch]
internal static class TournamentRouteOverviewPatch
{
    internal const string PanelName = "DualRosterTournamentRoute";

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(TournamentOverview), nameof(TournamentOverview.Init));
        yield return AccessTools.Method(typeof(TournamentOverview), nameof(TournamentOverview.Renew));
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TournamentOverview __instance)
    {
        try { Render(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Tournament route could not be shown: {error.Message}"); }
    }

    private static void Render(TournamentOverview view)
    {
        var existing = view.transform.Find(PanelName);
        if (existing != null) existing.gameObject.SetActive(false);
        if (view._tournament is not { } tournament || GlobalValues.DataTeam is not { } club ||
            view._name?.font is not { } font || view.transform.TryCast<RectTransform>() is not { } host) return;

        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date.Ticks;
        var route = new TournamentRoute(tournament, club, club.GetAcademyTeam(), today);
        var league = tournament.GetStage(0);
        if (league == null || !EditionFormat.IsRoundRobin(league)) league = null;
        if (!route.ShowInOverview && league == null) return;

        var content = new List<string>();
        if (league != null) AddLeagueTable(content, league);
        if (route.ShowInOverview) content.Add(UiText.T("Маршрут в турнире", "Tournament route"));
        if (route.Atlanta != null) content.Add(route.Atlanta.Title);
        if (route.Atlanta?.Places is { } places) content.Add(places);
        if (route.ShowInOverview)
            foreach (var roster in route.Rosters()) TournamentRoutePanel.AddRoster(content, roster);
        var lines = string.Join("\n", content);

        var panel = new TournamentRoutePanel(host, PanelName, existing, font);
        panel.SetText(lines);
        panel.BindNext(route.Atlanta?.Next, route.Atlanta?.NextLabel, font);

        Canvas.ForceUpdateCanvases();
        var blockers = NativeBounds(view, host, panel.Root).ToArray();
        var top = view._dates == null ? host.rect.yMax - 24 : RelativeBounds(host, view._dates.rectTransform).yMax;
        foreach (var width in new[] { 420f, 375f, 330f, 280f, 240f })
        {
            var left = host.rect.xMax - width - 24;
            if (left < host.rect.center.x) continue;
            var height = panel.Measure(width);
            if (!TryPlace(host.rect, blockers, left, top, width, height, out var position)) continue;
            panel.Place(position, width, height);
            return;
        }
    }

    private static void AddLeagueTable(List<string> content, Stage league)
    {
        content.Add(UiText.T("Круговой этап · победы–поражения", "Round robin · wins–losses"));
        var rank = 0;
        foreach (var record in league.GetFinalRanking())
        {
            if (record.Team?.Name is not { Length: > 0 } name) continue;
            content.Add($"{++rank}. {name} · {record.Wins}–{record.Loses}");
        }
    }

    private static bool TryPlace(Rect view, IReadOnlyCollection<Rect> blockers, float left, float top, float width,
        float height, out Vector2 position)
    {
        const float gap = 12;
        var right = left + width;
        var horizontal = blockers.Where(rect => rect.xMax + gap > left && rect.xMin - gap < right).ToArray();
        var rows = horizontal.Where(rect => rect.yMin < top).Select(rect => rect.yMin - gap)
            .Append(top).Distinct().OrderByDescending(value => value);
        foreach (var y in rows)
        {
            var bottom = y - height;
            if (bottom < view.yMin + 24 || horizontal.Any(rect => rect.yMax + gap > bottom && rect.yMin - gap < y)) continue;
            position = new Vector2(left - view.xMin, y - view.yMax);
            return true;
        }
        position = default;
        return false;
    }

    private static IEnumerable<Rect> NativeBounds(TournamentOverview view, RectTransform host, RectTransform panel)
    {
        foreach (var label in view.GetComponentsInChildren<TMP_Text>(false))
        {
            if (label == null || !label.enabled || label.transform.IsChildOf(panel) || string.IsNullOrWhiteSpace(label.text)) continue;
            yield return RelativeBounds(host, label.rectTransform);
        }
        foreach (var button in view.GetComponentsInChildren<Button>(false))
        {
            if (button != null && button.enabled && !button.transform.IsChildOf(panel))
                yield return RelativeBounds(host, button.GetComponent<RectTransform>());
        }
        if (view.tourneyParticipants == null) yield break;
        foreach (var badge in view.tourneyParticipants)
        {
            if (badge != null && badge.gameObject.activeInHierarchy && badge.transform.TryCast<RectTransform>() is { } bounds)
                yield return RelativeBounds(host, bounds);
        }
    }

    private static Rect RelativeBounds(RectTransform host, RectTransform element)
    {
        var rect = element.rect;
        var min = host.InverseTransformPoint(element.TransformPoint(new Vector3(rect.xMin, rect.yMin, 0)));
        var max = host.InverseTransformPoint(element.TransformPoint(new Vector3(rect.xMax, rect.yMax, 0)));
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }
}

[HarmonyPatch(typeof(TournamentWindow), nameof(TournamentWindow.ShowGroupStage), new[] { typeof(int) })]
internal static class RoundRobinOverviewTabPatch
{
    private static bool Prefix(TournamentWindow __instance, int __0)
    {
        if (__instance._tournament?.GetStage(__0) is not { } stage || !EditionFormat.IsRoundRobin(stage)) return true;
        __instance.ShowOverview();
        return false;
    }
}

[HarmonyPatch(typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.SetupMatches))]
internal static class TournamentRouteHomePatch
{
    internal const string PanelName = "DualRosterTodayTournamentRoute";

    private static void Postfix(HomeWindow_rd2 __instance)
    {
        try { Render(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"Today's tournament matches could not be shown: {error.Message}"); }
    }

    private static void Render(HomeWindow_rd2 view)
    {
        if (view.todayMatchesHolder is not { } holder) return;
        var content = view.centerScrollRect?.content;
        var host = ColumnFor(holder, content, out var sibling);
        if (host == null)
        {
            SetCardTimes(view);
            return;
        }

        var existing = host.Find(PanelName);
        if (existing != null) existing.gameObject.SetActive(false);
        if (GlobalValues.DataTeam is not { } main ||
            view.todayMatchesTitle?.GetComponentInChildren<TMP_Text>(true)?.font is not { } font) return;
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date.Ticks;
        var academy = main.GetAcademyTeam();
        var lines = BuildLines(main, academy, today);
        if (lines.Length == 0) return;

        var panel = new TournamentRoutePanel(host, PanelName, existing, font);
        panel.SetText(lines);
        var layout = host.GetComponent<VerticalLayoutGroup>();
        var width = host.rect.width - layout.padding.horizontal;
        if (width <= TournamentRoutePanel.Padding * 2)
        {
            SetCardTimes(view);
            return;
        }

        var title = view.todayMatchesTitle?.transform;
        if (title != null && title.parent == host) sibling = title;
        panel.PlaceInColumn(host, sibling, width);
    }

    private static RectTransform? ColumnFor(RectTransform holder, RectTransform? content, out Transform sibling)
    {
        sibling = holder;
        for (var parent = holder.parent; parent != null; parent = parent.parent)
        {
            if (parent.GetComponent<VerticalLayoutGroup>() is { enabled: true }) return parent.TryCast<RectTransform>();
            if (parent == content) break;
            sibling = parent;
        }
        return null;
    }

    private static string BuildLines(DataTeam main, DataTeam? academy, long today)
    {
        var date = new Il2CppSystem.DateTime(today);
        var matches = MatchStorage.GetByDateRange(date, date.AddDays(1), null).ToArray()
            .Where(match => match != null && !string.IsNullOrEmpty(match.TournamentId) && TournamentRoute.IsToday(match, today) &&
                (TournamentRoute.HasTeam(match, main.Id) || academy != null && TournamentRoute.HasTeam(match, academy.Id)))
            .GroupBy(match => match.TournamentId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var tournaments = new Dictionary<string, DataTournament>(StringComparer.Ordinal);
        foreach (var (id, _) in matches)
            if (DataTournaments.Get(id) is { } tournament) tournaments[id] = tournament;
        var active = DataTournaments.ActiveTournaments;
        var count = active?.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTournament>>().Count ?? 0;
        for (var index = 0; index < count; index++)
        {
            var tournament = active![index];
            if (tournament is { State: TournamentState.Qualification or TournamentState.InProgress } &&
                (tournament.IsActiveParticipant(main.Id) || academy != null && tournament.IsActiveParticipant(academy.Id)))
                tournaments[tournament.Id] = tournament;
        }
        var routes = tournaments.Values.Select(tournament => new TournamentRoute(tournament, main, academy, today,
                matches.TryGetValue(tournament.Id, out var own) ? own : Array.Empty<DataMatch>()))
            .OrderBy(route => route.Rosters().Min(roster => roster.NextMinute)).ThenBy(route => route.Tournament.DateStart.Ticks);
        var lines = new List<string>();
        foreach (var route in routes)
        {
            var rosters = route.Rosters().Where(roster => roster.HasEntry).ToArray();
            if (rosters.Length == 0) continue;
            lines.Add(route.Tournament.Name);
            foreach (var roster in rosters) TournamentRoutePanel.AddRoster(lines, roster);
        }
        return string.Join("\n", lines);
    }

    private static void SetCardTimes(HomeWindow_rd2 view)
    {
        if (view.todayMatches == null) return;
        foreach (var card in view.todayMatches)
        {
            if (card?.dateTxt is not { } label || string.IsNullOrEmpty(card.matchId) ||
                MatchStorage.Get(card.matchId) is not { } match || !TournamentMatchDay.TryDescribe(match, out var minutes)) continue;
            var time = TournamentRoute.Clock(minutes);
            if (!label.text.EndsWith(time, StringComparison.Ordinal)) card.SetDate($"{label.text} · {time}");
        }
    }
}

internal sealed class TournamentRoutePanel
{
    internal const float Padding = 12;
    private const float ButtonHeight = 38;
    private const float ButtonGap = 8;
    private const string NextButtonName = "NextEvent";
    private readonly TextMeshProUGUI _text;
    private Button? _button;
    internal RectTransform Root { get; }

    internal TournamentRoutePanel(Transform host, string name, Transform? existing, TMP_FontAsset font)
    {
        if (existing != null)
        {
            Root = existing.GetComponent<RectTransform>();
            _text = existing.Find("Label").GetComponent<TextMeshProUGUI>();
            _button = existing.Find(NextButtonName)?.GetComponent<Button>();
            return;
        }

        var box = NativeUi.Rect(name, host);
        box.SetActive(false);
        var background = box.AddComponent<Image>();
        background.color = new Color(.046f, .063f, .086f, .94f);
        background.raycastTarget = false;
        Root = box.GetComponent<RectTransform>();
        _text = NativeUi.Label(Root, "", font, 17);
        _text.alignment = TextAlignmentOptions.TopLeft;
        _text.enableAutoSizing = false;
        _text.raycastTarget = false;
    }

    internal void SetText(string value) => _text.text = value;

    internal void BindNext(DataTournament? next, string? label, TMP_FontAsset font)
    {
        if (_button != null) _button.gameObject.SetActive(false);
        if (next == null || label == null) return;
        var id = next.Id;
        if (_button == null)
        {
            _button = NativeUi.Button(Root, label, font, OpenDestination, height: ButtonHeight);
            _button.name = NextButtonName;
            var rect = _button.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1, 0);
            rect.pivot = new Vector2(.5f, 0);
            rect.offsetMin = new Vector2(Padding, Padding);
            rect.offsetMax = new Vector2(-Padding, Padding + ButtonHeight);
        }
        else
        {
            _button.GetComponentInChildren<TMP_Text>(true).text = label;
            _button.onClick.RemoveAllListeners();
            _button.onClick.AddListener((UnityEngine.Events.UnityAction)(Action)OpenDestination);
        }
        _button.gameObject.SetActive(true);

        void OpenDestination()
        {
            if (DataTournaments.Get(id) is { } destination) MainWindows.Instance?.SwitchWindows("tournament", destination, false);
        }
    }

    private float ButtonSpace => _button != null && _button.gameObject.activeSelf ? ButtonHeight + ButtonGap : 0;

    internal float Measure(float width)
    {
        var textHeight = _text.GetPreferredValues(_text.text, width - 2 * Padding, float.PositiveInfinity).y;
        return Mathf.Ceil(textHeight) + 2 * Padding + ButtonSpace;
    }

    internal void Place(Vector2 position, float width, float height)
    {
        var layout = Root.GetComponent<LayoutElement>() ?? Root.gameObject.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;
        Root.anchorMin = Root.anchorMax = Root.pivot = new Vector2(0, 1);
        Root.anchoredPosition = position;
        Root.sizeDelta = new Vector2(width, height);
        Show();
    }

    internal void PlaceInColumn(RectTransform host, Transform sibling, float width)
    {
        var index = sibling.GetSiblingIndex();
        if (Root.GetSiblingIndex() < index) index--;
        Root.SetSiblingIndex(index);
        var height = Measure(width);
        NativeUi.Height(Root.gameObject, height);
        var layout = Root.GetComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = width;
        Root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        Root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        Show();
        LayoutRebuilder.MarkLayoutForRebuild(host);
    }

    private void Show()
    {
        NativeUi.Stretch(_text.gameObject, Padding, Padding + ButtonSpace, Padding, Padding);
        Root.gameObject.SetActive(true);
    }

    internal static void AddRoster(List<string> lines, TournamentRosterRoute roster)
    {
        lines.Add($"{roster.Name} · {roster.Status}");
        if (roster.NextSeries != null) lines.Add(roster.NextSeries);
        if (roster.LaterSeries != null) lines.Add(roster.LaterSeries);
    }
}
