#if DUALROSTER_TESTING
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using DualRoster.RealTournamentCalendar;
using DualRoster.Shared;

namespace DualRoster.TournamentDiscovery;

internal static class NativeTournamentDiscoveryChecks
{
    internal static void RunMarch()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "March invitation evidence uses an isolated career");
        var year = new Il2CppSystem.DateTime(2027, 1, 1);
        var events = DataTournaments.GetByDateRange(year, year.AddYears(1), null).ToArray();
        var club = GlobalValues.DataTeam;
        FeatureChecks.Check(club?.Id == "Phantom", "March invitation evidence belongs to Phantom Esports");
        var names = new[] { "BLAST Premier Open Singapore 2027", "PGL Łódź 2027" };
        CheckMarchEvent(events.Single(tournament => tournament.Name == names[0]), club!, direct: 12, qualifier: 4);
        var lodz = events.Single(tournament => tournament.Name == names[1]);
        CheckMarchEvent(lodz, club!, direct: 14, qualifier: 2);
        FeatureChecks.Check(lodz.State == TournamentState.Finished && lodz.PrizeFund == 3_200_000 &&
            !RealTournamentSchedule.RepairUnstarted(lodz, GlobalValues.CurrentDate),
            "the completed Lodz prize history is preserved");
        FeatureChecks.Check(RealTournamentCatalog.ForYear(2027).Single(edition => edition.Name == lodz.Name).PrizeFund == 1_000_000,
            "the official Lodz prize excludes the separate invitation bonus in future schedules");
        Plugin.Logger.LogInfo("MARCH INVITATION EVIDENCE NATIVE CHECKS PASSED");
    }

    private static void CheckMarchEvent(DataTournament tournament, DataTeam club, int direct, int qualifier)
    {
        var evidence = TournamentDiscoveryInfo.InvitationEvidence(tournament, club);
        FeatureChecks.Check(evidence != null && evidence.Contains(UiText.T("24.02.2027", "2027-02-24"), StringComparison.Ordinal) &&
            evidence.Contains(UiText.T("Мировой VRS №27", "Global VRS #27"), StringComparison.Ordinal) &&
            evidence.Contains(UiText.T("Игровой порог топ-24", "In-game top 24 cutoff"), StringComparison.Ordinal),
            "the real March event reports its saved February date, #27 standing and the #24 cutoff");
        FeatureChecks.Check(TournamentDiscoveryInfo.OrganizerPlaces(tournament) is { } facts &&
            facts.Contains(UiText.T($"прямые приглашения {direct}", $"{direct} direct invites"), StringComparison.Ordinal) &&
            facts.Contains(UiText.T($"места через отбор {qualifier}", $"{qualifier} qualifier places"), StringComparison.Ordinal),
            "published organizer places are distinguished from the game's admission rules");
        FeatureChecks.Check(!TournamentDiscoveryInfo.RosterStatus(tournament, club).CanApply,
            "a later improvement does not produce a new entry for a tournament with a frozen invitation decision");
        Plugin.Logger.LogInfo($"PHANTOM INVITATION EVIDENCE: {tournament.Name}. {evidence}.");
    }

    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "tournament discovery uses an isolated career");
        var year = new Il2CppSystem.DateTime(2026, 1, 1);
        var upcoming = DataTournaments.GetByDateRange(year, year.AddYears(1), null).ToArray();
        var cup = upcoming.Single(tournament => tournament.CupId == "dr-calendar-2026-ecl52-europe-cup-09");
        var masters = upcoming.Single(tournament => tournament.Name == "PGL Masters Bucharest 2026");
        var major = upcoming.Single(tournament => tournament.Name == "PGL Major Singapore 2026");
        var club = GlobalValues.DataTeam;
        CheckModel(cup, masters, major, club);
        MainWindows.Instance.SwitchWindows("tournaments");
        UiPreviewChecks.Begin(() => Plugin.Logger.LogInfo("TOURNAMENT DISCOVERY NATIVE CHECKS PASSED"), () => CheckViews(cup));
    }

    internal static void RunLayout()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "the tournament layout check uses an isolated career");
        var navigation = MainWindows.Instance;
        navigation.SwitchWindows("tournaments");
        navigation.StartCoroutine(VerifyEligibilityLayout(navigation).WrapToIl2Cpp());
    }

    private static IEnumerator VerifyEligibilityLayout(MainWindows navigation)
    {
        yield return new WaitForSecondsRealtime(.5f);
        yield return null;
        yield return new WaitForEndOfFrame();
        if (!CheckStep(() => CheckEligibilityLayout(CurrentTournamentList(navigation), "initial"))) yield break;

        var list = CurrentTournamentList(navigation);
        list.Renew();
        yield return null;
        yield return new WaitForEndOfFrame();
        if (!CheckStep(() => CheckEligibilityLayout(CurrentTournamentList(navigation), "after refresh"))) yield break;
        if (!CheckStep(() => CheckSelectorInteraction(CurrentTournamentList(navigation)))) yield break;

        for (var reopen = 1; reopen <= 2; reopen++)
        {
            navigation.SwitchWindows("home");
            navigation.SwitchWindows("tournaments");
            yield return new WaitForSecondsRealtime(.5f);
            yield return null;
            yield return new WaitForEndOfFrame();
            var phase = $"reopen {reopen}";
            if (!CheckStep(() => CheckEligibilityLayout(CurrentTournamentList(navigation), phase))) yield break;
        }

        Plugin.Logger.LogInfo("TOURNAMENT ELIGIBILITY LAYOUT CHECKS PASSED");
        Application.Quit();
    }

    private static Tournaments CurrentTournamentList(MainWindows navigation)
    {
        var list = navigation._currentWindow?.TryCast<Tournaments>();
        if (list == null || !list.gameObject.activeInHierarchy)
            throw new InvalidOperationException("The native tournament list is not active.");
        TournamentEligibilityFilterView.Ensure(list);
        Canvas.ForceUpdateCanvases();
        return list;
    }

    private static bool CheckStep(Action check)
    {
        try
        {
            check();
            return true;
        }
        catch (Exception error)
        {
            Plugin.Logger.LogError($"TOURNAMENT ELIGIBILITY LAYOUT CHECK FAILED: {error}");
            Application.Quit(1);
            return false;
        }
    }

    private static void CheckEligibilityLayout(Tournaments page, string phase)
    {
        Canvas.ForceUpdateCanvases();
        var controls = page.transform.Find(TournamentEligibilityFilterView.ContainerName);
        var heading = controls?.Find("Label")?.GetComponent<TMP_Text>();
        var grid = controls?.Find("TournamentEligibilityButtonGrid")?.GetComponent<RectTransform>();
        var scroll = page.scrollRect
            ?? throw new InvalidOperationException("The native tournament ScrollRect is unavailable.");
        var viewport = scroll.viewport;
        var buttons = Enum.GetValues<TournamentEligibilityFilter>()
            .Select(filter => grid?.Find("TournamentEntryFilter" + filter)?.GetComponent<Button>())
            .ToArray();
        FeatureChecks.Check(controls != null && heading != null && grid != null && viewport != null && buttons.All(button => button != null),
            $"the native six-button access selector and list viewport exist during {phase}");
        FeatureChecks.Check(TournamentEligibilityFilterView.HeaderReservationIsStable(page),
            $"the {TournamentEligibilityFilterView.HeaderHeight:F0}-unit tournament header reservation remains stable during {phase}");

        var headerBounds = ScreenBounds(controls!.GetComponent<RectTransform>());
        FeatureChecks.Check(FitsScreen(headerBounds), $"the two-row access selector fits the screen during {phase}");
        FeatureChecks.Check(!headerBounds.Overlaps(ScreenBounds(viewport!)),
            $"the access buttons stay outside the scrolling tournament list during {phase}");
        CheckClearOf(headerBounds, page._monthTxt.rectTransform, "month label", phase);
        CheckClearOf(headerBounds, page.calendar_leftBt.transform.TryCast<RectTransform>(), "left month arrow", phase);
        CheckClearOf(headerBounds, page.calendar_rightBt.transform.TryCast<RectTransform>(), "right month arrow", phase);
        CheckClearOf(headerBounds, page.ongoingRt, "ongoing tournaments header", phase);
        CheckClearOf(headerBounds, page.nextRt, "upcoming tournaments header", phase);
        foreach (var button in buttons.Cast<Button>())
        {
            var bounds = ScreenBounds(button.GetComponent<RectTransform>());
            FeatureChecks.Check(FitsScreen(bounds) && headerBounds.Overlaps(bounds),
                $"the {button.name} filter button fits inside the reserved header during {phase}");
            FeatureChecks.Check(IsWithin(PointerHit(button, ScreenCenter(bounds)), button.transform),
                $"a pointer reaches the {button.name} filter button during {phase}");
        }

        var eventSystem = EventSystem.current
            ?? throw new InvalidOperationException("The native UI has no EventSystem for pointer routing.");
        var rightArrowRect = page.calendar_rightBt.transform.TryCast<RectTransform>()
            ?? throw new InvalidOperationException("The native month arrow has no RectTransform.");
        var arrowHit = RaycastTarget(ScreenCenter(ScreenBounds(rightArrowRect)), eventSystem);
        FeatureChecks.Check(IsWithin(arrowHit, page.calendar_rightBt.transform),
            $"the native month arrow remains the pointer target with the menu closed during {phase}");

        var root = scroll.transform.TryCast<RectTransform>()
            ?? throw new InvalidOperationException("The native tournament list root has no RectTransform.");
        Plugin.Logger.LogInfo($"TOURNAMENT FILTER LAYOUT {phase}: screen={Screen.width}x{Screen.height}, " +
            $"header={Format(headerBounds)}, viewport={Format(ScreenBounds(viewport!))}, " +
            $"scroll-root={Format(ScreenBounds(root))}, month={Format(ScreenBounds(page._monthTxt.rectTransform))}.");
    }

    private static void CheckSelectorInteraction(Tournaments page)
    {
        var grid = page.transform.Find(TournamentEligibilityFilterView.ContainerName)!
            .Find("TournamentEligibilityButtonGrid")!;
        var allEvents = page._calendarTournaments.ToArray();
        foreach (var filter in Enum.GetValues<TournamentEligibilityFilter>())
        {
            var button = grid.Find("TournamentEntryFilter" + filter)!.GetComponent<Button>();
            var bounds = ScreenBounds(button.GetComponent<RectTransform>());
            FeatureChecks.Check(IsWithin(PointerHit(button, ScreenCenter(bounds)), button.transform),
                $"the {filter} filter is reachable at its visible button");
            button.onClick.Invoke();
            FeatureChecks.Check(TournamentEligibilityFilterView.CurrentFilter == filter,
                $"clicking the {filter} button selects that access mode");
            var expected = allEvents.Where(tournament => DiscoverableCalendarPatch.IncludeByEligibilityFilter(tournament, filter))
                .Select(tournament => tournament.Id).ToHashSet(StringComparer.Ordinal);
            var actual = page._calendarTournaments.ToArray().Select(tournament => tournament.Id)
                .ToHashSet(StringComparer.Ordinal);
            FeatureChecks.Check(actual.SetEquals(expected),
                $"the native tournament list changes to the {filter} access mode");
        }
        TournamentEligibilityFilterView.Select(page, TournamentEligibilityFilter.All);
    }

    private static void CheckClearOf(Rect selectorBounds, RectTransform? nativeControl, string label, string phase)
    {
        if (nativeControl == null || !nativeControl.gameObject.activeInHierarchy ||
            nativeControl.rect.width <= 1 || nativeControl.rect.height <= 1) return;
        FeatureChecks.Check(!selectorBounds.Overlaps(ScreenBounds(nativeControl)),
            $"the collapsed access selector clears the {label} during {phase}");
    }

    private static Rect ScreenBounds(RectTransform rect)
    {
        var bounds = rect.rect;
        var camera = ScreenCamera(rect);
        var localCorners = new[]
        {
            new Vector3(bounds.xMin, bounds.yMin, 0), new Vector3(bounds.xMin, bounds.yMax, 0),
            new Vector3(bounds.xMax, bounds.yMax, 0), new Vector3(bounds.xMax, bounds.yMin, 0)
        };
        var min = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(localCorners[0]));
        var max = min;
        for (var i = 1; i < localCorners.Length; i++)
        {
            var point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(localCorners[i]));
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private static Camera? ScreenCamera(RectTransform rect)
    {
        var canvas = rect.GetComponentInParent<Canvas>();
        if (canvas == null) return null;
        var root = canvas.rootCanvas;
        return root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
    }

    private static bool FitsScreen(Rect rect) => rect.xMin >= -1 && rect.yMin >= -1 &&
        rect.xMax <= Screen.width + 1 && rect.yMax <= Screen.height + 1;

    private static Vector2 ScreenCenter(Rect rect) => rect.center;

    private static Transform? PointerHit(Button button, Vector2 point)
    {
        var eventSystem = EventSystem.current;
        if (!button.interactable || !button.gameObject.activeInHierarchy || eventSystem == null) return null;
        var eventData = new PointerEventData(eventSystem) { position = point };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        eventSystem.RaycastAll(eventData, hits);
        var hit = hits.Count > 0 ? hits[0].gameObject?.transform : null;
        var canvas = button.GetComponentInParent<Canvas>()?.rootCanvas;
        var rect = button.GetComponent<RectTransform>();
        var inside = rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, point,
            canvas?.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas?.worldCamera);
        var groupState = string.Join(",", button.GetComponentsInParent<CanvasGroup>(true)
            .Select(group => $"{group.name}:alpha={group.alpha:F2}/blocks={group.blocksRaycasts}/interactable={group.interactable}"));
        var hitStack = string.Join(" | ", Enumerable.Range(0, hits.Count).Take(12).Select(index =>
        {
            var result = hits[index];
            var hitCanvas = result.gameObject?.GetComponentInParent<Canvas>();
            return $"{result.gameObject?.name ?? "<null>"}[order={result.sortingOrder},layer={result.sortingLayer},depth={result.depth},module={result.module?.GetType().Name ?? "<null>"},canvas={hitCanvas?.name ?? "<null>"}:{hitCanvas?.sortingOrder}/{hitCanvas?.overrideSorting}]";
        }));
        var canvasStack = string.Join(" | ", button.GetComponentsInParent<Canvas>(true).Select(item =>
            $"{item.name}[order={item.sortingOrder},layer={item.sortingLayerID},override={item.overrideSorting},root={item.rootCanvas.name},raycaster={item.GetComponent<GraphicRaycaster>()?.enabled}]"));
        Plugin.Logger.LogInfo($"TOURNAMENT FILTER POINTER: target={button.name}, hit={hit?.name ?? "<none>"}, " +
            $"point=({point.x:F1},{point.y:F1}), inside={inside}, canvas={canvas?.renderMode}, " +
            $"camera={canvas?.worldCamera?.name ?? "<null>"}, groups={groupState}; hit_stack={hitStack}; canvas_stack={canvasStack}.");
        return hit;
    }

    private static Transform? RaycastTarget(Vector2 point, EventSystem eventSystem)
    {
        var eventData = new PointerEventData(eventSystem) { position = point };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        eventSystem.RaycastAll(eventData, hits);
        return hits.Count > 0 ? hits[0].gameObject?.transform : null;
    }

    private static bool IsWithin(Transform? hit, Transform target) => hit != null &&
        (hit == target || hit.IsChildOf(target));

    private static string Format(Rect rect) =>
        $"[{rect.xMin:F1},{rect.xMax:F1}]x[{rect.yMin:F1},{rect.yMax:F1}]";

    private static void CheckModel(DataTournament cup, DataTournament masters, DataTournament major, DataTeam club)
    {
        FeatureChecks.Check(TournamentDiscoveryInfo.AccessOf(cup) == DiscoveryAccess.EuropeOpen &&
            TournamentDiscoveryInfo.AccessOf(masters) == DiscoveryAccess.WorldInvites &&
            TournamentDiscoveryInfo.AccessOf(major) == DiscoveryAccess.RegionalInvites,
            "the native events distinguish open Europe, worldwide invitations, and regional Major invitations");
        FeatureChecks.Check(TournamentDiscoveryInfo.RosterStatus(masters, club).CanApply == false &&
            masters.State != TournamentState.Registration,
            "the calendar gives the future PGL opening date without claiming a valid current application");
        FeatureChecks.Check(TournamentDiscoveryInfo.RosterStatus(cup, club).CanApply ==
            (cup.State == TournamentState.Registration && Rules.CannotEnter(cup, club) == null),
            "the real ECL entry badge reflects the saved career's native signup condition");
    }

    private static void CheckViews(DataTournament cup)
    {
        var navigation = MainWindows.Instance;
        var list = navigation._currentWindow?.TryCast<Tournaments>();
        FeatureChecks.Check(list != null && list.gameObject.activeInHierarchy, "the native Tournaments page owns the current view");
        CheckEligibilityFilters(list!);
        FeatureChecks.Check(list!._calendarTournaments.ToArray().Any(tournament => tournament.Id == cup.Id),
            "the native calendar includes the European open cup without requiring a direct invite");
        CheckNativeRow(list, cup);
        navigation.SwitchWindows("tournament", cup, false);
        var window = navigation._currentWindow?.TryCast<TournamentWindow>();
        FeatureChecks.Check(window != null && window._tournament?.Id == cup.Id, "the marked event opens in the native tournament window");
        window!.ShowOverview();
        var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
        FeatureChecks.Check(overview != null && overview._dates.text.Contains(
                TournamentDiscoveryInfo.AccessLabel(DiscoveryAccess.EuropeOpen, false), StringComparison.Ordinal) &&
            overview._dates.text.Contains(UiText.Main, StringComparison.Ordinal),
            "the native overview includes the entry method and main roster's own status");
        navigation.SwitchWindows("tournaments");
    }

    private static void CheckEligibilityFilters(Tournaments list)
    {
        TournamentEligibilityFilterView.Select(list, TournamentEligibilityFilter.All);
        var allEvents = list._calendarTournaments.ToArray();
        var controls = list.transform.Find(TournamentEligibilityFilterView.ContainerName);
        var grid = controls?.Find("TournamentEligibilityButtonGrid");
        FeatureChecks.Check(grid != null && grid.Find("TournamentEntryFilterMainAvailable") != null &&
            grid.Find("TournamentEntryFilterAcademyAvailable") != null,
            "the native tournament list exposes separate main and academy access filters");

        foreach (var filter in Enum.GetValues<TournamentEligibilityFilter>())
        {
            TournamentEligibilityFilterView.Select(list, filter);
            var actual = list._calendarTournaments.ToArray().Select(tournament => tournament.Id).ToHashSet(StringComparer.Ordinal);
            var expected = allEvents.Where(tournament => DiscoverableCalendarPatch.IncludeByEligibilityFilter(tournament, filter))
                .Select(tournament => tournament.Id).ToHashSet(StringComparer.Ordinal);
            FeatureChecks.Check(actual.SetEquals(expected), $"the native tournament list applies the {filter} eligibility filter");
        }
        TournamentEligibilityFilterView.Select(list, TournamentEligibilityFilter.All);
    }

    private static void CheckNativeRow(Tournaments list, DataTournament cup)
    {
        var rows = list.GetComponentsInChildren<TournamentsRow>(false)
            .Where(row => row._tournament != null && row._dates != null).ToArray();
        FeatureChecks.Check(rows.Length > 0, "the current tournament list has populated native rows");
        var first = rows[0];
        var firstLabel = TournamentDiscoveryInfo.AccessLabel(TournamentDiscoveryInfo.AccessOf(first._tournament), true);
        FeatureChecks.Check(first._dates.text.Contains(firstLabel, StringComparison.Ordinal),
            "the existing native rows are decorated during their normal binding");
        var row = rows.FirstOrDefault(candidate => candidate._tournament.Id == cup.Id) ?? first;
        var previous = row._tournament;
        var needsBinding = previous.Id != cup.Id;
        if (needsBinding) row.Init(cup, row.color);
        try
        {
            var expected = TournamentDiscoveryInfo.AccessLabel(DiscoveryAccess.EuropeOpen, true);
            Plugin.Logger.LogInfo($"TOURNAMENT DISCOVERY ROW: {row._dates.text}, width={row._dates.rectTransform.rect.width:F1}, " +
                $"text width={row._dates.preferredWidth:F1}, visible={row.gameObject.activeInHierarchy}, rebound={needsBinding}.");
            FeatureChecks.Check(row.gameObject.activeInHierarchy && row._tournament.Id == cup.Id &&
                row._dates.text.Contains(expected, StringComparison.Ordinal),
                "a native tournament row includes the European open-entry label");
        }
        finally
        {
            if (needsBinding) row.Init(previous, row.color);
        }
    }
}
#endif
