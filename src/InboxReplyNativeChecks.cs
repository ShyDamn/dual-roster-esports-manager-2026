#if DUALROSTER_TESTING
using System.Diagnostics.CodeAnalysis;
using DualRoster.CareerInvitations;
using DualRoster.RegionalVrs;
using DualRoster.Shared;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DualRoster;

internal static class InboxReplyNativeChecks
{
    internal static void CheckEplInbox()
    {
        Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "the inbox test uses an isolated save");
        var club = GlobalValues.DataTeam;
        var email = DataEmails.Emails.ToArray().FirstOrDefault(message => message.IsIncoming &&
            Invitations.Content(message)?.TournamentData is { Name: "ESL Pro League Season 23", State: TournamentState.Upcoming });
        Check(email != null && club?.Name == "Team Vitality", "the actual Vitality invitation is available");
        var content = Invitations.Content(email)!;
        var tournament = content.TournamentData;
        Check(EarlyInvites.ForDiscovery(tournament, club)?.Accepted == null && Invitations.State(content, false).Interactable,
            "the main roster is waiting for a reply");

        VerifyClick(email, view =>
        {
            Check(EarlyInvites.ForDiscovery(tournament, club)?.Accepted == true && !Rules.Registered(tournament, club),
                "clicking the actual inbox button accepts the invitation before registration opens");
            Check(!email.IsActive, "the letter stops asking for a reply");
            Check(view._bodyAfterContent.gameObject.activeInHierarchy &&
                view._bodyAfterContent.text.Contains(UiText.T("Приглашение принято", "Invitation accepted"), StringComparison.Ordinal),
                "the selected invitation visibly confirms the reply above the footer");
            RegionalMajorStore.ReloadForTest();
            Check(EarlyInvites.ForDiscovery(tournament, club)?.Accepted == true,
                "the reply survives reloading the saved invitation state");
            view.Refresh();
            Check(view._bodyAfterContent.text.Contains(UiText.T("Регистрация откроется", "Registration opens"), StringComparison.Ordinal),
                "a refreshed invitation explains when registration opens");

            GlobalValues.CurrentDate = tournament.DateRegistration;
            DataTournaments.RefreshActiveTournamentsCache(true);
            TournamentEngine.Instance.CheckEvents();
            Check(Rules.Registered(tournament, club), "the accepted invitation registers the main roster on opening day");
            Plugin.Logger.LogInfo("EPL INBOX BUTTON CHECKS PASSED");
        });
    }

    internal static void CheckLawsuitInbox()
    {
        Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "the lawsuit test uses an isolated save");
        var email = DataEmails.Emails.ToArray().FirstOrDefault(message => message.IsIncoming && message.IsActive &&
            message.Content?.TryCast<LawsuitEmailContent>()?.LawsuitData is { FineAmount: 42000, IsResolved: false });
        Check(email != null, "the unresolved $42K lawsuit is in the native inbox");
        var lawsuit = email.Content.Cast<LawsuitEmailContent>().LawsuitData;
        var engine = LawsuitEventEngine.Instance;
        var before = engine.CaptureState().PendingVerdicts.Count;
        VerifyClick(email, view =>
        {
            var scheduled = engine.CaptureState().PendingVerdicts;
            Check(scheduled.Count == before + 1 && scheduled.ToArray().Any(verdict => verdict.Lawsuit.Pointer == lawsuit.Pointer),
                "the court button schedules the actual native verdict");
            Check(!email.IsActive, "the lawsuit letter stops asking for a response");
            var verdict = scheduled.ToArray().Single(item => item.Lawsuit.Pointer == lawsuit.Pointer);
            var date = new DateTime(verdict.VerdictDate.Ticks).ToString("dd.MM.yyyy");
            Check(view._bodyAfterContent.gameObject.activeInHierarchy &&
                view._bodyAfterContent.text.Contains(UiText.T("Дело передано в суд", "Case sent to court"), StringComparison.Ordinal) &&
                view._bodyAfterContent.text.Contains(date, StringComparison.Ordinal),
                "the selected lawsuit visibly confirms the native verdict date above the footer");
            MessagePackStorage.Save("DualRosterCourtReplyTest", email);
            Check(MessagePackStorage.TryLoad<DataEmail>("DualRosterCourtReplyTest", out var restored) &&
                restored?.BodyAfterContent == email.BodyAfterContent,
                "the court receipt survives native email serialization");
            Plugin.Logger.LogInfo("LAWSUIT INBOX BUTTON CHECKS PASSED");
        });
    }

    private static void VerifyClick(DataEmail email, Action<EmailView> verify)
    {
        var menu = MainWindows.Instance;
        menu.SwitchWindows("inbox");
        var inbox = menu._inbox.TryCast<InboxWindow>();
        Check(inbox != null, "the native inbox is available");
        inbox.ClickEmail(email);
        var view = inbox._emailView;
        var manual = Environment.GetEnvironmentVariable("DUALROSTER_MANUAL_INBOX_INPUT") == "1";
        if (manual) Plugin.Logger.LogInfo("INBOX INPUT READY: " + email.Subject);
        UiPreviewChecks.Begin(() =>
        {
            if (!manual) ClickPrimary(view, email);
            verify(view);
        }, verifyAfter: manual ? 45 : 6);
    }

    private static void ClickPrimary(EmailView view, DataEmail email)
    {
        var button = view._confirmBtn;
        Check(view.GetEmail()?.Pointer == email.Pointer && button.gameObject.activeInHierarchy && button.IsInteractable(),
            "the email confirmation button is visible and enabled");
        Canvas.ForceUpdateCanvases();
        var rect = button.GetComponent<RectTransform>();
        var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
        var position = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
            rect.TransformPoint(rect.rect.center));
        var pointer = new PointerEventData(EventSystem.current) { position = position, button = PointerEventData.InputButton.Left };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        var hit = hits.Count == 0 ? null : hits[0].gameObject.transform;
        Plugin.Logger.LogInfo($"INBOX POINTER: {position} in {Screen.width}x{Screen.height}, target={button.name}, " +
            $"graphic={button.targetGraphic?.name} raycast={button.targetGraphic?.raycastTarget}, " +
            "hits=" + string.Join(",", hits.ToArray().Take(8).Select(item => item.gameObject.name)));
        Check(hit != null && (hit == button.transform || hit.IsChildOf(button.transform)),
            $"the email confirmation button receives the pointer (top hit: {hit?.name})");
        button.OnPointerClick(pointer);
    }

    private static void Check([DoesNotReturnIf(false)] bool passed, string behavior)
    {
        FeatureChecks.Check(passed, behavior);
    }
}
#endif
