#if DUALROSTER_TESTING
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DualRoster;

internal static class NativeCareerUiChecks
{
    internal static void Run(string page)
    {
        var menu = MainWindows.Instance ?? throw new InvalidOperationException("The native career navigator is missing.");
        Shared.UiText.LanguageProvider = () => "ru";
        Action? afterCapture = null;
        string visible;
        switch (page)
        {
            case "native-mail":
                visible = "DualRosterDeclineInvitation";
                afterCapture = VerifyMail(menu);
                break;
            case "native-settings":
                menu.SwitchWindows("settings");
                var settings = UnityEngine.Object.FindObjectOfType<SettingsWindow>();
                FeatureChecks.Check(settings != null && settings.gameObject.activeInHierarchy &&
                    GameObject.Find("DualRosterOfflinePhotos") == null,
                    "native settings open without a separate photo toggle");
                visible = settings.gameObject.name;
                break;
            case "native-scope":
                VerifyRestoredRoutes(menu);
                visible = menu._tournaments.gameObject.name;
                break;
            case "native-ranking":
                menu.SwitchWindows("home");
                var home = UnityEngine.Object.FindObjectOfType<HomeWindow_rd2>();
                FeatureChecks.Check(home != null, "the native home ranking is active");
                visible = RegionalVrs.RegionalRankingDisplay.FilterName;
                var filters = CheckContext(home, visible);
                filters.Find("VrsRegionAsia").GetComponent<Button>().onClick.Invoke();
                afterCapture = () => VerifyRankingButtons(home, filters);
                break;
            default:
                VerifyTournament(menu);
                visible = "DualRosterTournamentEntries";
                break;
        }
        var sidebar = UnityEngine.Object.FindObjectOfType<TopMenuLogoAndName>();
        FeatureChecks.Check(sidebar._allLeftButtons.First(button => button.name == "finances").transform.parent
            .Find("DualRosterClubMenu") == null, "the native career sidebar has no separate mod entry");
        Plugin.Logger.LogInfo("NATIVE CAREER UI PASSED: " + page);
        UiPreviewChecks.Begin(() =>
        {
            FeatureChecks.Check(GameObject.Find(visible) != null, "the expected native controls remained open for the screenshot");
            afterCapture?.Invoke();
        });
    }

    private static void VerifyRestoredRoutes(MainWindows menu)
    {
        VerifyStockPage(menu, "squad", menu._squad, "DualRosterNativeAcademyActions");
        menu._squad.Cast<SquadWindow>().GoToAcademy();
        AssertAbsent(menu._squad, "DualRosterNativeAcademyActions");
        VerifyStockPage(menu, "staffsquad", menu._staffsquad, "DualRosterClubOperations");
        VerifyStockPage(menu, "scouting", menu._scouting, "DualRosterNativeYouthReportButton");
        menu._scouting.Cast<ScoutingWindow>().ShowPlayer();
        AssertAbsent(menu._scouting, "DualRosterNativeYouthReportButton");
        VerifyStockPage(menu, "training", menu._training, "DualRosterMapTrainingActions");
        VerifyStockPage(menu, "sponsors", menu._sponsors, "DualRosterSponsorActions");
        VerifyStockPage(menu, "finances", menu._finances, "NativeFinanceTab");
        VerifyStockPage(menu, "tournaments", menu._tournaments, "DualRosterTournamentExtras");
    }

    private static void VerifyStockPage(MainWindows menu, string route, Windows window, string removedControl)
    {
        menu.SwitchWindows(route);
        FeatureChecks.Check(window != null && window.gameObject.activeInHierarchy, "the game can still open " + route);
        AssertAbsent(window, removedControl);
    }

    private static void AssertAbsent(Windows window, string control) =>
        FeatureChecks.Check(!window.GetComponentsInChildren<RectTransform>(true).Any(item => item.name == control),
            "the native window has no retired action " + control);

    private static void VerifyRankingButtons(HomeWindow_rd2 home, Transform filter)
    {
        foreach (var button in filter.GetComponentsInChildren<Button>())
        {
            var bounds = button.GetComponent<RectTransform>();
            var canvas = bounds.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, bounds.TransformPoint(bounds.rect.center))
            };
            var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            FeatureChecks.Check(hits.Count != 0 && hits[0].gameObject.GetComponentInParent<Button>() == button,
                "the ranking filter can receive a pointer click " + button.name);
        }
        RegionalVrs.NativeRegionalVrsChecks.VerifyRankingButtons(home);
        filter.Find("VrsRegionall").GetComponent<Button>().onClick.Invoke();
        FeatureChecks.Check(ClubManagement.ClubMenuChecks.HasHomeRanking(), "world standings can be restored in place");
    }

    private static void VerifyTournament(MainWindows menu)
    {
        var tournament = RegistrationFixture();
        menu.SwitchWindows("tournament", tournament, false);
        var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
        FeatureChecks.Check(overview != null, "the native tournament overview is visible");
        Dump(overview._registrationYes.transform, "native registration");
        Dump(overview._registerMain.transform, "native register main");
        Dump(overview._registerAcademy.transform, "native register academy");
        var actions = CheckContext(overview, "DualRosterTournamentEntries");
        FeatureChecks.Check(actions.GetComponentsInChildren<Button>().Count(button => button.gameObject.activeInHierarchy) >= 2,
            "both roster actions are reachable from the native registration section");
        VerifyRosterActions(tournament, actions);
        overview.Renew();
        FeatureChecks.Check(overview.GetComponentsInChildren<RectTransform>(true).Count(item => item.name == actions.name) == 1,
            "refreshing the native event keeps one set of actions");
        tournament.State = TournamentState.Qualification;
        overview.Renew();
        FeatureChecks.Check(!actions.gameObject.activeInHierarchy, "registration controls disappear when entry closes");
        tournament.State = TournamentState.Registration;
        overview.Renew();
    }

    private static DataTournament RegistrationFixture()
    {
        var today = GlobalValues.CurrentDate;
        var events = DataTournaments.GetByDateRange(today, today.AddDays(300), null);
        var tournament = Enumerable.Range(0, events.Count).Select(index => events[index])
            .First(t => t.Tier == TournamentType.T4 && !t.IsLan);
        tournament.Initialize();
        tournament.State = TournamentState.Registration;
        return tournament;
    }

    private static Action VerifyMail(MainWindows menu)
    {
        var tournament = RegistrationFixture();
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        FeatureChecks.FreeRosters(main, academy);
        var letters = new[] { false, true }.Select(isAcademy =>
        {
            var invitation = new DataEmail(new EmailAuthor { Type = EmailAuthorType.Tournament, AuthorId = tournament.Id, Name = tournament.Name },
                true, new TournamentRegistrationContent(tournament, isAcademy));
            invitation.Initialize();
            invitation.Subject = "Тест";
            DataEmails.Emails.Add(invitation);
            return invitation;
        }).ToArray();
        menu.SwitchWindows("inbox");
        var inbox = menu._inbox.TryCast<InboxWindow>();
        FeatureChecks.Check(inbox != null && inbox.gameObject.activeInHierarchy, "the native inbox is open");
        inbox.ClickEmail(letters[0]);
        var view = inbox._emailView;
        var decline = view._btnContainer.transform.Find("DualRosterDeclineInvitation")?.GetComponent<Button>();
        FeatureChecks.Check(view._confirmBtn.interactable && view._cancelBtn.interactable && decline is { interactable: true },
            "the native email has two active roster actions and a refusal");
        return () =>
        {
            decline.onClick.Invoke();
            FeatureChecks.Check(letters.All(letter => Invitations.Declined(letter) && !letter.IsActive) &&
                !Rules.Registered(tournament, main) && !Rules.Registered(tournament, academy),
                "refusing in the inbox closes both invitations without entering either roster");
        };
    }

    private static void VerifyRosterActions(DataTournament tournament, Transform actions)
    {
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        FeatureChecks.Check(academy != null, "the fixture has an academy");
        FeatureChecks.FreeRosters(main, academy);
        var mainAction = actions.Find("MainEntry/Actions").GetComponentsInChildren<Button>()[0];
        var academyAction = actions.Find("AcademyEntry/Actions").GetComponentsInChildren<Button>()[0];

        Enter(mainAction, tournament, main);
        Enter(academyAction, tournament, academy);
        FeatureChecks.Check(Rules.Registered(tournament, main) && Rules.Registered(tournament, academy),
            "the native buttons enter both rosters in the same tournament");
        mainAction.onClick.Invoke();
        FeatureChecks.Check(!Rules.Registered(tournament, main) && Rules.Registered(tournament, academy),
            "withdrawal only removes the selected roster");
        Enter(mainAction, tournament, main);
    }

    private static void Enter(Button action, DataTournament tournament, DataTeam team)
    {
        FeatureChecks.Check(Rules.CannotEnter(tournament, team) == null, "registration preconditions hold for " + team.Id);
        action.onClick.Invoke();
        var confirmation = PopupCreator.Instance._popupYesNo;
        if (!Rules.Registered(tournament, team) && confirmation != null && confirmation.gameObject.activeInHierarchy)
            confirmation.ClickButtonYes();
        FeatureChecks.Check(Rules.Registered(tournament, team), "the native registration action records " + team.Id);
    }

    private static Transform CheckContext(Component? owner, string name)
    {
        FeatureChecks.Check(owner != null && owner.gameObject.activeInHierarchy, "the expected native window is active");
        Canvas.ForceUpdateCanvases();
        foreach (var t in owner.GetComponentsInChildren<RectTransform>(true).Where(t => t.parent == owner.transform).Take(12))
            Dump(t, "native child");
        var action = owner.GetComponentsInChildren<RectTransform>().FirstOrDefault(t => t.name == name);
        FeatureChecks.Check(action != null && action.gameObject.activeInHierarchy, "the native window owns the visible " + name);
        FeatureChecks.Check(action.GetComponent<Canvas>() == null && action.GetComponentInParent<Canvas>() != null,
            "the action is drawn by the game's canvas");
        return action;
    }

    private static void Dump(Transform transform, string label)
    {
        var r = transform.GetComponent<RectTransform>();
        var text = transform.GetComponentInChildren<TMP_Text>(true)?.text;
        Plugin.Logger.LogInfo($"{label} {transform.name} parent={transform.parent?.name}, width={r.rect.width:F0}, height={r.rect.height:F0}, active={transform.gameObject.activeInHierarchy}, position={r.anchoredPosition}, anchors={r.anchorMin}/{r.anchorMax}, caption={text}");
    }

}
#endif
