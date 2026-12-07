#if DUALROSTER_TESTING
using DualRoster.Identity;
using SimpleFileBrowser;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.ClubBranding;

internal static class ClubBrandingChecks
{
    private const string ExpectedTeam = "Phantom";
    private const string ChangedName = "Тест";
    private const string ChangedShort = "TST";
    private const string MatchId = "3b4fe8a2-e085-bb5e-83fa-d31c95b6b400";
    private const int LogoWidth = 32;
    private const int LogoHeight = 24;

    internal static void Run()
    {
        var team = RequireOwnClub();
        var original = ClubNames.Preview(team);
        var academy = team.GetAcademyTeam();
        var academyName = academy?.Name;
        var academyKey = academy?.LogoKey;
        var match = MatchStorage.Get(MatchId);
        FeatureChecks.Check(match is { IsMatchOver: true } && match.Team1Id == team.Id,
            "the copied career supplies a completed Phantom match");
        var result = (match.Team1Score, match.Team2Score, match.TournamentId, match.MapStats.Count);

        MainWindows.Instance.SwitchWindows("squad");
        var squad = MainWindows.Instance._squad.Cast<SquadWindow>();
        Plugin.Logger.LogInfo($"NATIVE CLUB PROFILE ENTRY: {squad._moreInfoButtonText?.text}");
        squad.OnMoreInfo();
        var view = CurrentOrganization(team.Id);
        var edit = Control<Button>(view.transform, ClubBrandingView.OpenButtonName);
        Canvas.ForceUpdateCanvases();
        CheckBounds(view, edit.transform);
        CheckNoOverlap(view, edit.transform, view._kitButton?.transform);
        edit.onClick.Invoke();
        var panel = view.transform.Find(ClubBrandingEditor.PanelName);
        var full = Control<TMP_InputField>(panel, ClubBrandingEditor.FullNameField);
        var shortName = Control<TMP_InputField>(panel, ClubBrandingEditor.ShortNameField);
        var save = Control<Button>(panel, ClubBrandingEditor.SaveButton);
        FeatureChecks.Check(full.text == original.FullName && shortName.text == original.ShortName,
            "the editable fields are populated with the current club names");

        var path = MakeFixtureLogo();
        ChooseLogo(panel, path);
        CheckLogo(Control<Image>(panel, ClubBrandingEditor.LogoPreview).sprite, "the form previews the imported PNG");
        FeatureChecks.Check(!ClubLogo.TryGet(team, out _), "a staged logo has no effect before Save");
        full.text = "";
        save.onClick.Invoke();
        FeatureChecks.Check(!ClubLogo.TryGet(team, out _) && ClubNames.Preview(team) == original,
            "invalid name prevents applying either draft change");

        full.text = ChangedName;
        shortName.text = ChangedShort;
        save.onClick.Invoke();
        FeatureChecks.Check(ClubBrandingView.OpenEditor == null && team.Id == ExpectedTeam &&
            (match.Team1Score, match.Team2Score, match.TournamentId, match.MapStats.Count) == result,
            "saving through the native club page preserves the club ID and completed match");
        FeatureChecks.Check(academy == null || (academy.Name, academy.LogoKey) == (academyName, academyKey),
            "changing the first team's identity preserves the academy's own identity");
        VerifyNativeViews(team, original.FullName);
        SaveWriter.Drain();
        Plugin.Logger.LogInfo("CLUB BRANDING NATIVE CHECKS PASSED");
    }

    internal static void Reload()
    {
        var team = RequireOwnClub();
        VerifyNativeViews(team, "Phantom Esports");
        var opponent = MatchStorage.Get(MatchId).Team2;
        MainWindows.Instance.SwitchWindows("organization", opponent.Id, false);
        var view = CurrentOrganization(opponent.Id);
        var button = view.transform.Find(ClubBrandingView.OpenButtonName);
        FeatureChecks.Check((button == null || !button.gameObject.activeInHierarchy) && !ClubLogo.TryGet(opponent, out _),
            "an opponent's club page provides no edit button or custom club logo");
        Plugin.Logger.LogInfo("CLUB BRANDING RELOAD CHECKS PASSED");
    }

    private static DataTeam RequireOwnClub()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "club branding checks use an isolated career");
        var team = GlobalValues.DataTeam;
        FeatureChecks.Check(team?.Id == ExpectedTeam, "the test uses the existing Phantom career");
        return team!;
    }

    private static OrganizationWindow CurrentOrganization(string id)
    {
        var view = MainWindows.Instance._currentWindow?.TryCast<OrganizationWindow>();
        FeatureChecks.Check(view?._team?.Id == id && view.gameObject.activeInHierarchy,
            "the native club profile is open for the requested team");
        return view!;
    }

    private static T Control<T>(Transform parent, string name) where T : Component =>
        parent.GetComponentsInChildren<T>(false).Single(control => control.gameObject.name == name);

    private static void CheckBounds(OrganizationWindow view, Transform control)
    {
        var root = view.GetComponent<RectTransform>();
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root, control);
        FeatureChecks.Check(bounds.size.x > 0 && bounds.min.x >= root.rect.xMin - 1 && bounds.max.x <= root.rect.xMax + 1 &&
            bounds.min.y >= root.rect.yMin - 1 && bounds.max.y <= root.rect.yMax + 1,
            "the branding button fits inside the native profile");
    }

    private static void CheckNoOverlap(OrganizationWindow view, Transform control, Transform? other)
    {
        if (other == null || !other.gameObject.activeInHierarchy) return;
        var first = RectTransformUtility.CalculateRelativeRectTransformBounds(view.transform, control);
        var second = RectTransformUtility.CalculateRelativeRectTransformBounds(view.transform, other);
        FeatureChecks.Check(first.max.x <= second.min.x || second.max.x <= first.min.x ||
            first.max.y <= second.min.y || second.max.y <= first.min.y,
            "the branding button leaves the native kit button accessible");
    }

    private static string MakeFixtureLogo()
    {
        var path = Path.Combine(MessagePackStorage.PATH, "test-club-logo.png");
        var texture = new Texture2D(LogoWidth, LogoHeight, TextureFormat.RGBA32, false);
        try
        {
            texture.SetPixels(Enumerable.Repeat(new Color(.05f, .6f, .7f, .5f), LogoWidth * LogoHeight).ToArray());
            texture.Apply();
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(texture).ToArray());
            return path;
        }
        finally { UnityEngine.Object.Destroy(texture); }
    }

    private static void ChooseLogo(Transform panel, string path)
    {
        Control<Button>(panel, ClubBrandingEditor.ChooseLogoButton).onClick.Invoke();
        FeatureChecks.Check(FileBrowser.IsOpen, "the native file picker opens from the logo button");
        var browser = FileBrowser.Instance;
        browser.CurrentPath = Path.GetDirectoryName(path);
        browser.filenameInputField.text = Path.GetFileName(path);
        browser.OnSubmitButtonClicked();
        FeatureChecks.Check(!FileBrowser.IsOpen, "the game file picker accepts the fixture image");
    }

    private static void VerifyNativeViews(DataTeam team, string oldName)
    {
        FeatureChecks.Check(team.Name == ChangedName && team.Nick == ChangedShort &&
            IdentityAliasRuntime.TeamDisplayName(team) == ChangedName,
            "the saved native team names and protected display name agree");
        FeatureChecks.Check(ClubLogo.TryGet(team, out var assigned), "the club owns the custom logo after applying or reloading");
        CheckLogo(assigned, "the persisted club logo uses the uploaded dimensions");
        if (team.GetAcademyTeam() is { } academy)
        {
            FeatureChecks.Check(!ClubLogo.TryGetByNativeKey(academy.Id, true, out _) &&
                (!string.Equals(academy.LogoKey, team.LogoKey, StringComparison.OrdinalIgnoreCase) ||
                    !ClubLogo.TryGetByNativeKey(academy.LogoKey, false, out _)),
                "the logo resolver isolates the academy even when its original logo key matches");
        }

        var windows = MainWindows.Instance;
        windows.SwitchWindows("organization", team.Id, false);
        var organization = CurrentOrganization(team.Id);
        FeatureChecks.Check(organization._nameText.text == ChangedName, "the native profile shows the new name");
        CheckLogo(organization._logo._logo.sprite, "the native profile displays the custom logo");
        var top = UnityEngine.Object.FindObjectOfType<TopMenuLogoAndName>();
        FeatureChecks.Check(top != null && top._team.text == ChangedName, "the top menu shows the current club name");

        var match = MatchStorage.Get(MatchId);
        var creator = PopupCreator.Instance;
        creator.ShowMatchDetails(match.Id);
        var popup = UnityEngine.Object.FindObjectOfType<PopupMatchDetails>();
        FeatureChecks.Check(popup != null && popup._setup._match.Id == match.Id &&
            (popup._setup._t1Nick.text == ChangedName || popup._setup._t1Nick.text == ChangedShort),
            "the finished native match shows the current club name");
        CheckLogo(popup!._setup._t1Logo._logo.sprite, "the finished native match displays the custom logo");
        creator.CloseMatchPopups();

        windows.SwitchWindows("tournament", DataTournaments.Get(match.TournamentId), false);
        var tournament = windows._currentWindow.Cast<TournamentWindow>();
        tournament.ShowGroupStage(0);
        var stage = tournament._deGroupstage != null && tournament._deGroupstage.gameObject.activeInHierarchy
            ? (Component)tournament._deGroupstage : tournament._groupstage;
        FeatureChecks.Check(stage.GetComponentsInChildren<TMP_Text>(false).Any(label =>
            label.text == ChangedName || label.text == ChangedShort), "the native tournament group bracket shows the current club name");
        VerifyEmail(team, oldName);
    }

    private static void VerifyEmail(DataTeam team, string oldName)
    {
        MainWindows.Instance.SwitchWindows("inbox");
        var view = UnityEngine.Object.FindObjectOfType<InboxWindow>()._emailView;
        var probe = new DataEmail
        {
            Author = new EmailAuthor { Type = EmailAuthorType.Team, AuthorId = team.Id, Name = oldName },
            Content = new EmailContent(),
            Date = GlobalValues.CurrentDate,
            Subject = $"Message from {oldName}",
            BodyBeforeContent = $"<link=\"team:{team.Id}\">{oldName}</link>"
        };
        view.SetupHeader(probe);
        view.SetupBody(probe);
        FeatureChecks.Check(view._authorName.text == ChangedName && view._subject.text == $"Message from {ChangedName}" &&
            view._bodyBeforeContent.text == $"<link=\"team:{team.Id}\">{ChangedName}</link>" &&
            probe.Subject == $"Message from {oldName}", "native mail shows current club branding and keeps the original letter and link target");
        view.Clear();
    }

    private static void CheckLogo(Sprite? sprite, string check) => FeatureChecks.Check(sprite?.texture != null &&
        sprite.texture.width == LogoWidth && sprite.texture.height == LogoHeight, check);
}
#endif
