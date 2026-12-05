#if DUALROSTER_TESTING
using TMPro;
using UnityEngine;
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
            case "native-sponsors":
                menu.SwitchWindows("sponsors");
                var sponsors = menu._sponsors.TryCast<SponsorsWindow>();
                DumpMenu(sponsors?._topMenu);
                if (sponsors?._overview?._sponsors?._offerBtn != null)
                    Dump(sponsors._overview._sponsors._offerBtn.transform, "native sponsor offer");
                visible = SponsorObligations.SponsorObligationsPanel.RootName;
                VerifySheet(menu, "sponsors", sponsors!, NativeClubActions.SponsorAction, visible);
                ClickByPrefix(GameObject.Find(visible).transform, "Принять кампанию");
                FeatureChecks.Check(SponsorObligations.SponsorObligationsService.ActiveCampaign(GlobalValues.DataTeam, out _) != null,
                    "the native sponsor action creates a campaign for the selected roster");
                break;
            case "native-training":
                menu.SwitchWindows("training");
                var training = menu._training.TryCast<TrainingWindow>();
                training?.ClickMapTraining();
                DumpMenu(training?._topMenu);
                if (training?._mapTraining?._selectedCountText != null)
                    Dump(training._mapTraining._selectedCountText.transform, "native map selection");
                visible = MapRotation.MapRotationPanel.RootName;
                VerifySheet(menu, "training", training!, NativeClubActions.MapAction, visible);
                ClickByPrefix(GameObject.Find(visible).transform, "Объявить ротацию");
                FeatureChecks.Check(MapRotation.MapRotationService.State()?.Rotation != null,
                    "the native training action schedules a map rotation");
                break;
            case "native-mail":
                visible = "DualRosterDeclineInvitation";
                afterCapture = VerifyMail(menu);
                break;
            case "native-settings":
                SwitchSettings(menu);
                visible = IdentityMedia.NativePhotoSettings.ActionName;
                break;
            case "native-scout":
                menu.SwitchWindows("scouting");
                var scouting = menu._scouting.Cast<ScoutingWindow>();
                scouting.ShowPlayer();
                visible = "DualRosterNativeYouthReportButton";
                afterCapture = () =>
                {
                    CareerJourneyCapture.VerifyScoutingPlacement();
                    CheckContext(scouting, visible).GetComponent<Button>().onClick.Invoke();
                    CheckContext(scouting, "DualRosterScoutingReport");
                };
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

    private static void SwitchSettings(MainWindows menu)
    {
        menu.SwitchWindows("settings");
        var settings = UnityEngine.Object.FindObjectOfType<SettingsWindow>();
        CheckContext(settings, IdentityMedia.NativePhotoSettings.ActionName);
    }

    private static void ClickByPrefix(Transform panel, string prefix)
    {
        var button = panel.GetComponentsInChildren<TMP_Text>()
            .FirstOrDefault(text => text.text.StartsWith(prefix, StringComparison.Ordinal))?.GetComponentInParent<Button>();
        FeatureChecks.Check(button != null && button.interactable, "the native sheet has the action " + prefix);
        button.onClick.Invoke();
    }

    private static void VerifySheet(MainWindows menu, string route, Component owner, string button, string sheet)
    {
        CheckContext(owner, button).GetComponent<Button>().onClick.Invoke();
        var panel = CheckContext(owner, sheet);
        menu.SwitchWindows("home");
        FeatureChecks.Check(!panel.gameObject.activeInHierarchy, "leaving the native page hides its controls and sheet");
        menu.SwitchWindows(route);
        FeatureChecks.Check(!panel.gameObject.activeInHierarchy, "returning opens the native page without a stale sheet");
        CheckContext(owner, button).GetComponent<Button>().onClick.Invoke();
        CheckContext(owner, sheet);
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

    private static void DumpMenu(TopMenu? menu)
    {
        if (menu == null) return;
        Dump(menu.transform, "native top menu");
        foreach (var button in menu._topbuttons)
            if (button != null) Dump(button.transform, "native top menu button");
    }
}
#endif
