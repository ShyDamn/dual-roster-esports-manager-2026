#if DUALROSTER_TESTING
namespace DualRoster.IdentityMessaging;

internal static class IdentityMessagingChecks
{
    internal static void Run()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked isolated test save.");
        var navigation = MainWindows.Instance;
        if (navigation == null) throw new InvalidOperationException("IDENTITY MESSAGING CHECKS FAILED: MainWindows is unavailable.");
        var previousWindow = navigation.CurrentWindowName;
        var emailPassed = false;
        var eventPassed = false;
        try
        {
            navigation.SwitchWindows("inbox");
            var inbox = UnityEngine.Object.FindObjectOfType<InboxWindow>();
            emailPassed = VerifyActiveEmailPrefab(inbox);

            navigation.SwitchWindows("home");
            var home = UnityEngine.Object.FindObjectOfType<HomeWindow_rd2>();
            eventPassed = VerifyActiveHomeEventPrefab(home?.keyEvent_prefab);
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(previousWindow)) navigation.SwitchWindows(previousWindow);
        }
        if (!emailPassed || !eventPassed)
            throw new InvalidOperationException($"IDENTITY MESSAGING CHECKS FAILED: native entry point unavailable [email={emailPassed}, homeEvent={eventPassed}].");
        Plugin.Logger.LogInfo("IDENTITY MESSAGING CHECKS PASSED");
    }

    private static bool VerifyActiveEmailPrefab(InboxWindow? inbox)
    {
        var view = inbox?._emailView;
        if (inbox == null)
        {
            Plugin.Logger.LogInfo("IDENTITY MAIL PREFAB CHECK FAILED: inbox window is unavailable.");
            return false;
        }
        if (view == null)
        {
            Plugin.Logger.LogInfo("IDENTITY MAIL PREFAB CHECK FAILED: inbox has no serialized EmailView reference.");
            return false;
        }

        var previousEmail = view.GetEmail();
        var probe = new DataEmail();
        probe.Author = new EmailAuthor
        {
            Type = EmailAuthorType.Team,
            AuthorId = "Falcnoi",
            Name = "Falcnoi Esports",
            Address = "Falcnoi@fixture.invalid"
        };
        probe.Content = new EmailContent();
        probe.Date = GlobalValues.CurrentDate;
        probe.Subject = "Team Siprit received a note from Valtari Esports";
        probe.Greetings = "Hello dnok";
        probe.BodyBeforeContent = "<link=\"team:Siprit\">Team Siprit</link> meets Falcnoi.";
        probe.BodyAfterContent = "Signed by Falcnoi Esports.";
        probe.Closing = "Regards, s1ho";
        var savedFields = new[] { probe.Subject, probe.Greetings, probe.BodyBeforeContent, probe.BodyAfterContent, probe.Closing };
        UnityEngine.GameObject? testRowObject = null;
        EmailRow? row = null;
        try
        {
            view.SetupHeader(probe);
            view.SetupBody(probe);
            FeatureChecks.Check(view._authorName?.text == "Falcons Esports", "native email header restores the verified sender club name");
            FeatureChecks.Check(view._subject?.text == "Team Spirit received a note from Team Vitality", "native email subject restores distinct verified club names");
            FeatureChecks.Check(view._greeting?.text == "Hello donk", "native email greeting restores the verified player nickname");
            FeatureChecks.Check(view._bodyBeforeContent?.text == "<link=\"team:Siprit\">Team Spirit</link> meets Falcons.",
                "native email body restores visible names while retaining the link target");
            FeatureChecks.Check(view._bodyAfterContent?.text == "Signed by Falcons Esports.", "native email body restores a second saved paragraph");
            FeatureChecks.Check(view._closing?.text == "Regards, sh1ro", "native email closing restores the verified player nickname");
            FeatureChecks.Check(view._address?.text == "Falcnoi@fixture.invalid", "native email address remains unchanged");
            FeatureChecks.Check(savedFields.SequenceEqual(new[] { probe.Subject, probe.Greetings, probe.BodyBeforeContent, probe.BodyAfterContent, probe.Closing }),
                "native email rendering leaves all source fields unchanged");

            if (inbox._emailRowPrefab == null || inbox._contentScroll == null)
                throw new InvalidOperationException("IDENTITY MAIL ROW CHECK FAILED: inbox row prefab or scroll content is unavailable.");
            testRowObject = UnityEngine.Object.Instantiate(inbox._emailRowPrefab.gameObject, inbox._contentScroll.transform) as UnityEngine.GameObject;
            if (testRowObject == null) throw new InvalidOperationException("IDENTITY MAIL ROW CHECK FAILED: row prefab instantiation returned no GameObject.");
            testRowObject.SetActive(false);
            row = testRowObject.GetComponent<EmailRow>();
            if (row == null) throw new InvalidOperationException("IDENTITY MAIL ROW CHECK FAILED: row prefab has no EmailRow component.");
            row.Init(probe, view);
            var aliases = IdentityMessageCatalog.Current;
            var rowAuthor = row._author?.text;
            var rowSubject = row._subject?.text;
            var rowBody = row._body?.text;
            Plugin.Logger.LogInfo($"IDENTITY MAIL ROW FIXTURE: author='{rowAuthor}', subject='{rowSubject}', body='{rowBody}'");
            FeatureChecks.Check(aliases.ContainsVisible(rowAuthor, "Falcons") && !aliases.ContainsVisible(rowAuthor, "Falcnoi"),
                "native inbox row restores the sender identity");
            FeatureChecks.Check(aliases.ContainsVisible(rowSubject, "Team Spirit") &&
                aliases.ContainsVisible(rowSubject, "Team Vitality") &&
                !aliases.ContainsVisible(rowSubject, "Team Siprit") &&
                !aliases.ContainsVisible(rowSubject, "Valtari Esports"),
                "native inbox row restores identities in the subject");
            FeatureChecks.Check(aliases.ContainsVisible(rowBody, "Team Spirit") &&
                aliases.ContainsVisible(rowBody, "Falcons") &&
                !aliases.ContainsVisible(rowBody, "Team Siprit") &&
                !aliases.ContainsVisible(rowBody, "Falcnoi"),
                "native inbox row restores identities in the body preview");
            return true;
        }
        finally
        {
            try { if (testRowObject != null) UnityEngine.Object.Destroy(testRowObject); }
            finally
            {
                if (previousEmail != null)
                {
                    view.SetupHeader(previousEmail);
                    view.SetupBody(previousEmail);
                }
                else view.Clear();
            }
        }
    }

    private static bool VerifyActiveHomeEventPrefab(HomeKeyEvent? view)
    {
        if (view == null || view.txt == null)
        {
            Plugin.Logger.LogInfo("IDENTITY HOME EVENT PREFAB CHECK FAILED: home window has no serialized event prefab.");
            return false;
        }

        var originalText = view.txt.text;
        try
        {
            view.Setup(new KeyEvent
            {
                Key = "dualroster-identity-probe",
                Text = "<link=\"club:Siprit\">Team Siprit</link> signed dnok.",
                Tone = default,
                RemainingDays = 1
            });
            FeatureChecks.Check(view.txt.text == "<link=\"club:Siprit\">Team Spirit</link> signed donk.",
                "native home event displays verified names without changing its link target");
            return true;
        }
        finally { view.txt.text = originalText; }
    }

    internal static bool VerifyOpenEmail(EmailView? view, string nativeName, string displayName)
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked isolated test save.");
        var email = view?.GetEmail();
        if (view == null || email == null)
        {
            Plugin.Logger.LogInfo("IDENTITY MAIL CHECK SKIPPED: no email is open.");
            return false;
        }

        var rewriter = IdentityMessageCatalog.Current;
        var source = string.Join("\n", email.Subject, email.Greetings, email.BodyBeforeContent, email.BodyAfterContent, email.Closing);
        if (!rewriter.ContainsVisible(source, nativeName))
        {
            Plugin.Logger.LogInfo($"IDENTITY MAIL CHECK SKIPPED: the open email does not contain {nativeName} in serialized prose.");
            return false;
        }

        var storedFields = new[] { email.Subject, email.Greetings, email.BodyBeforeContent, email.BodyAfterContent, email.Closing };
        IdentityMessageDisplay.ApplyEmailHeader(view);
        IdentityMessageDisplay.ApplyEmailBody(view);
        var visible = VisibleEmailText(view);
        FeatureChecks.Check(rewriter.ContainsVisible(visible, displayName),
            $"the open email displays {displayName} in place of {nativeName}");
        FeatureChecks.Check(!rewriter.ContainsVisible(visible, nativeName),
            $"the open email has no visible legacy token {nativeName}");
        FeatureChecks.Check(storedFields.SequenceEqual(new[] { email.Subject, email.Greetings, email.BodyBeforeContent, email.BodyAfterContent, email.Closing }),
            "display restoration leaves the saved email fields unchanged");
        Plugin.Logger.LogInfo("IDENTITY MAIL CHECK PASSED");
        return true;
    }

    internal static bool VerifyHomeEvent(HomeKeyEvent? view, string nativeName, string displayName)
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Use a marked isolated test save.");
        if (view == null || view.txt == null)
        {
            Plugin.Logger.LogInfo("IDENTITY EVENT CHECK SKIPPED: no home event row is active.");
            return false;
        }
        var rewriter = IdentityMessageCatalog.Current;
        if (!rewriter.ContainsVisible(view.txt.text, nativeName))
        {
            Plugin.Logger.LogInfo($"IDENTITY EVENT CHECK SKIPPED: the visible event does not contain {nativeName}.");
            return false;
        }
        var restored = IdentityMessageDisplay.RestoreVisibleNames(view.txt.text);
        FeatureChecks.Check(rewriter.ContainsVisible(restored, displayName) && !rewriter.ContainsVisible(restored, nativeName),
            $"the visible home event displays {displayName} and preserves its markup");
        Plugin.Logger.LogInfo("IDENTITY HOME EVENT CHECK PASSED");
        return true;
    }

    private static string VisibleEmailText(EmailView view)
    {
        var parts = new List<string>
        {
            view._authorName?.text ?? string.Empty,
            view._subject?.text ?? string.Empty,
            view._greeting?.text ?? string.Empty,
            view._bodyBeforeContent?.text ?? string.Empty,
            view._bodyAfterContent?.text ?? string.Empty,
            view._closing?.text ?? string.Empty
        };
        if (view._contentBlock != null)
            parts.AddRange(view._contentBlock.GetComponentsInChildren<TMPro.TMP_Text>(true).Select(label => label?.text ?? string.Empty));
        return string.Join("\n", parts);
    }
}
#endif
