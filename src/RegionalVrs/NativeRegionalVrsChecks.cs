#if DUALROSTER_TESTING
using System.Diagnostics.CodeAnalysis;
using DualRoster.ClubBranding;
using DualRoster.Identity;
using DualRoster.Shared;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.RegionalVrs;

internal static class NativeRegionalVrsChecks
{

    internal static void Run()
    {
        Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-fresh-career")),
            "a fresh isolated career is required");
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        Check(academy != null, "the career has an academy");
        var rankings = NativeRegionalMajor.CurrentRosterTable();
        Check(rankings.Any(team => team.Id == main.Id) && rankings.Any(team => team.Id == academy.Id),
            "the native world ranking lists the two owned rosters independently");

        var tournament = FirstMajor();
        var engine = TournamentEngine.Instance;
        OpenInvitations(engine, tournament, main, academy);
        var registration = RegionalMajorStore.Active()!.Registrations[tournament.Id];
        var initial = registration.Plan()!.Initial;
        Check(initial.Count == 32 && initial.Any(seat => seat.Team.Id == main.Id) && initial.Any(seat => seat.Team.Id == academy.Id),
            "the opened Major had 32 regional invitations with both owned rosters eligible");
        Check(!Rules.Registered(tournament, main) && !Rules.Registered(tournament, academy), "invitations do not enter owned rosters automatically");
        Check(MajorLetters(tournament).OrderBy(forAcademy => forAcademy).SequenceEqual(new[] { false, true }),
            "the native calendar sent one incoming invitation per owned roster");

        engine.RegisterPlayer(tournament, main);
        engine.RegisterPlayer(tournament, academy);
        Check(tournament.Participants.Count == 32 && Rules.Registered(tournament, main) && Rules.Registered(tournament, academy),
            "accepting both native registrations fills exactly 32 seats");
        engine.UnregisterPlayer(tournament, academy);
        Check(Rules.Registered(tournament, main) && !Rules.Registered(tournament, academy), "withdrawing the academy keeps the main roster");

        GlobalValues.CurrentDate = tournament.DateQualification;
        DataTournaments.RefreshActiveTournamentsCache(true);
        engine.CheckEvents();
        var testRoot = Path.GetFullPath(MessagePackStorage.PATH).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var sidecarPath = Path.GetFullPath(Path.Combine(testRoot, SlotController.CurrentSlot, "DualRoster", $"vrs-{GlobalValues.WorldSeed}.json"));
        Check(sidecarPath.StartsWith(testRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(sidecarPath),
            "regional state is kept with the isolated career slot");
        RegionalMajorStore.ReloadForTest();
        var settled = RegionalMajorStore.Active()!.Registrations[tournament.Id].Field;
        Check(settled is { Length: 32 }, "the native qualification date closes the field at 32 and preserves it across state reload");
        AssertField(initial, settled!, academy.Id);
        AssertSeeds(tournament, settled!);
        CheckLiveRegionChangesPreserveMajorHistory(tournament, main);
        Plugin.Logger.LogInfo("REGIONAL VRS NATIVE CHECKS PASSED");
    }

    internal static void RunTeamMenu()
    {
        Check(Plugin.TestMode && IsIsolatedCareer(), "the team menu check uses an isolated career copy");
        var team = GlobalValues.DataTeam ?? throw new InvalidOperationException("The isolated career has no active team.");
        Check(team.MainSquad is { Count: 5 }, "the active team has a complete starting five");

        Shared.UiText.LanguageProvider = () => "ru";
        var windows = MainWindows.Instance ?? throw new InvalidOperationException("The native career window is unavailable.");
        windows.SwitchWindows("squad");
        var squad = windows._squad.Cast<SquadWindow>();
        Check(squad.gameObject.activeInHierarchy, "the native squad page opens");
        var squadLabel = SquadVrsPositionView.Label(squad);
        Check(squadLabel != null && squadLabel.gameObject.activeInHierarchy,
            "the native squad information displays global and regional VRS before opening details");
        Check(squadLabel!.text == OrganizationVrsPositionView.BuildText(team),
            "the Squad page displays the current world and regional VRS positions");
        CheckSquadLabelLayout(squad, squadLabel);
        squad.OnMoreInfo();

        var view = windows._currentWindow?.TryCast<OrganizationWindow>();
        Check(view?._team?.Id == team.Id && view.gameObject.activeInHierarchy,
            "Squad → More Info opens the active team's native organization profile");
        var label = OrganizationVrsPositionView.Label(view!);
        Check(label != null && label.gameObject.activeInHierarchy,
            "the native team profile displays its world and regional VRS label");

        VerifyTeamPosition(windows, squad, squadLabel, view!, label!);
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DUALROSTER_UI_SCREENSHOT")))
            UiPreviewChecks.Begin(() => Check(view.gameObject.activeInHierarchy &&
                OrganizationVrsPositionView.Label(view)?.gameObject.activeInHierarchy == true,
                "the native team VRS label remains visible after UI preview delay"));
    }

    private static void VerifyTeamPosition(MainWindows windows, SquadWindow squad, TMPro.TMP_Text squadLabel,
        OrganizationWindow view, TMPro.TMP_Text label)
    {
        var team = view._team ?? throw new InvalidOperationException("The native organization profile has no team.");
        var position = RegionalVrsPosition.Find(team.Id, NativeRegionalMajor.CurrentRosterTable());
        Check(label.text == OrganizationVrsPositionView.BuildText(team),
            $"team profile shows the current world and regional VRS position for {team.Id}");
        CheckOrganizationLabelLayout(view, label);
        if (position is not { } current || team.MainSquad is not { Count: 5 } lineup)
        {
            Plugin.Logger.LogInfo("REGIONAL VRS TEAM MENU CHECKS PASSED");
            return;
        }
        Check(current.Region == VrsRegion.Europe, "the original roster starts in European VRS");
        var originalPlayers = lineup.ToArray();
        var mixedAsianPlayers = MixedAsianPlayerIds();
        Check(mixedAsianPlayers.Length == 5 && mixedAsianPlayers.Distinct(StringComparer.Ordinal).Count() == 5,
            "the career has three Mongolians, one Kazakh, and one Australian for the mixed-region UI scenario");

        try
        {
            lineup.Clear();
            foreach (var playerId in mixedAsianPlayers) lineup.Add(playerId);
            squad.Renew();
            Check(SquadVrsPositionView.Label(squad)?.Pointer == squadLabel.Pointer,
                "refresh updates the existing Squad VRS label");
            view.Renew();
            Check(OrganizationVrsPositionView.Label(view)?.Pointer == label.Pointer,
                "refresh updates the existing organization VRS label");
            var changed = RegionalVrsPosition.Find(team.Id, NativeRegionalMajor.CurrentRosterTable());
            Check(changed is { Region: VrsRegion.Asia },
                "three Mongolian starters plus one Kazakh and one Australian put the team in the Asian VRS region");
            var expected = OrganizationVrsPositionView.BuildText(team);
            Check(squadLabel.text == expected && label.text == expected &&
                expected.Contains(UiText.T("Азия", "Asia"), StringComparison.Ordinal),
                "Squad and organization both display the current Asian global and regional ranks");
            CheckSquadLabelLayout(squad, squadLabel);
            CheckOrganizationLabelLayout(view, label);
            Check(current.WorldRank == changed!.Value.WorldRank,
                "changing citizenship-based region does not alter the source world VRS position in the same ranking snapshot");

            view.OnSquadClick();
            var returned = windows._currentWindow?.TryCast<SquadWindow>();
            Check(returned != null && returned.gameObject.activeInHierarchy,
                "the native organization page returns to the Squad page");
            var returnedLabel = SquadVrsPositionView.Label(returned!);
            Check(returnedLabel != null && returnedLabel.text == expected,
                "returning to Squad keeps the new Asian world and regional positions visible");
            CheckSquadLabelLayout(returned!, returnedLabel!);
            returned!.OnMoreInfo();
            view = windows._currentWindow?.TryCast<OrganizationWindow>()
                ?? throw new InvalidOperationException("Returning to the organization profile failed.");
            label = OrganizationVrsPositionView.Label(view)
                ?? throw new InvalidOperationException("The organization VRS label disappeared after navigation.");
        }
        finally
        {
            lineup.Clear();
            foreach (var playerId in originalPlayers) lineup.Add(playerId);
            squad.Renew();
            view.Renew();
        }
        Check(squadLabel.text == OrganizationVrsPositionView.BuildText(team) &&
            label.text == OrganizationVrsPositionView.BuildText(team),
            "restoring the original lineup refreshes both native VRS labels");
        Plugin.Logger.LogInfo("REGIONAL VRS TEAM MENU CHECKS PASSED");
    }

    private static void CheckSquadLabelLayout(SquadWindow squad, TMPro.TMP_Text label)
    {
        Canvas.ForceUpdateCanvases();
        Plugin.Logger.LogInfo($"REGIONAL VRS SQUAD BOUNDS label={RelativeBounds(squad.transform, label.transform)} " +
            $"team={RelativeBounds(squad.transform, squad._teamName?.transform)} " +
            $"stars={RelativeBounds(squad.transform, squad._rating?.transform)} " +
            $"details={RelativeBounds(squad.transform, squad._moreInfoButtonText?.GetComponentInParent<Button>()?.transform)} " +
            $"physical={RelativeBounds(squad.transform, squad._physicalBar?.transform)} " +
            $"cohesion={RelativeBounds(squad.transform, squad._cohesionBar?.transform)} " +
            $"morale={RelativeBounds(squad.transform, squad._moraleBar?.transform)}");
        CheckInside(squad.transform, label.transform, "the Squad VRS label stays inside the native page");
        CheckSeparated(squad.transform, label.transform, squad._teamName?.transform, "the team name");
        CheckSeparated(squad.transform, label.transform, squad._rating?.transform, "the roster star rating");
        CheckSeparated(squad.transform, label.transform,
            squad._moreInfoButtonText?.GetComponentInParent<Button>()?.transform, "the details button");
        CheckSeparated(squad.transform, label.transform, squad._physicalBar?.transform, "the physical status bar");
        CheckSeparated(squad.transform, label.transform, squad._cohesionBar?.transform, "the team cohesion bar");
        CheckSeparated(squad.transform, label.transform, squad._moraleBar?.transform, "the morale bar");
    }

    private static void CheckOrganizationLabelLayout(OrganizationWindow view, TMPro.TMP_Text label)
    {
        Canvas.ForceUpdateCanvases();
        Plugin.Logger.LogInfo($"REGIONAL VRS PROFILE BOUNDS label={RelativeBounds(view.transform, label.transform)} " +
            $"team={RelativeBounds(view.transform, view._nameText?.transform)} " +
            $"country={RelativeBounds(view.transform, view._countryText?.transform)} " +
            $"description={RelativeBounds(view.transform, view._descriptionText?.transform)} " +
            $"history={RelativeBounds(view.transform, view._diagramController?.transform)} " +
            $"branding={RelativeBounds(view.transform, view.transform.Find(ClubBrandingView.OpenButtonName))}");
        CheckInside(view.transform, label.transform, "the organization VRS label stays inside the native page");
        CheckSeparated(view.transform, label.transform, view._nameText?.transform, "the team name");
        CheckSeparated(view.transform, label.transform, view._countryText?.transform, "the country line");
        CheckSeparated(view.transform, label.transform, view._descriptionText?.transform, "the club description");
        CheckSeparated(view.transform, label.transform, view._diagramController?.transform, "the rating history chart");
        CheckSeparated(view.transform, label.transform,
            view.transform.Find(ClubBrandingView.OpenButtonName), "the name and logo button");
    }

    private static void CheckInside(Transform root, Transform control, string description)
    {
        var rootRect = root.GetComponent<RectTransform>();
        var bounds = OwnRelativeBounds(root, control);
        Check(bounds.size.x > 0 && bounds.size.y > 0 && bounds.min.x >= rootRect.rect.xMin - 1 &&
            bounds.max.x <= rootRect.rect.xMax + 1 && bounds.min.y >= rootRect.rect.yMin - 1 &&
            bounds.max.y <= rootRect.rect.yMax + 1, description);
    }

    private static void CheckSeparated(Transform root, Transform control, Transform? other, string description)
    {
        if (other == null || !other.gameObject.activeInHierarchy) return;
        var first = OwnRelativeBounds(root, control);
        var second = OwnRelativeBounds(root, other);
        Check(first.max.x <= second.min.x || second.max.x <= first.min.x ||
            first.max.y <= second.min.y || second.max.y <= first.min.y,
            $"the VRS label does not overlap {description}");
    }

    private static string RelativeBounds(Transform root, Transform? control)
    {
        if (control == null) return "missing";
        var bounds = OwnRelativeBounds(root, control);
        return $"[{bounds.min.x:0.0},{bounds.min.y:0.0}..{bounds.max.x:0.0},{bounds.max.y:0.0}]";
    }

    private static Bounds OwnRelativeBounds(Transform root, Transform control)
    {
        var rect = control.GetComponent<RectTransform>();
        var area = rect.rect;
        var lowerLeft = new Vector3(area.xMin, area.yMin, 0);
        var upperLeft = new Vector3(area.xMin, area.yMax, 0);
        var upperRight = new Vector3(area.xMax, area.yMax, 0);
        var lowerRight = new Vector3(area.xMax, area.yMin, 0);
        var bounds = new Bounds(root.InverseTransformPoint(rect.TransformPoint(lowerLeft)), Vector3.zero);
        bounds.Encapsulate(root.InverseTransformPoint(rect.TransformPoint(upperLeft)));
        bounds.Encapsulate(root.InverseTransformPoint(rect.TransformPoint(upperRight)));
        bounds.Encapsulate(root.InverseTransformPoint(rect.TransformPoint(lowerRight)));
        return bounds;
    }

    private static DataTournament FirstMajor()
    {
        var today = GlobalValues.CurrentDate;
        return DataTournaments.GetByDateRange(today, today.AddDays(370), null).ToArray()
            .Where(tournament => tournament.Tier == TournamentType.Major && tournament.State == TournamentState.Upcoming)
            .MinBy(tournament => tournament.DateRegistration.Ticks)
            ?? throw new InvalidOperationException("No unopened native Major is scheduled.");
    }

    private static void OpenInvitations(TournamentEngine engine, DataTournament tournament, DataTeam main, DataTeam academy)
    {
        // Promote the career club for this disposable fixture. Native actors and citizenships stay real.
        NativeRegionalMajor.TestInviteStanding = roster => roster.Id == main.Id ? roster with { Standing = -2 } :
            roster.Id == academy.Id ? roster with { Standing = -1 } : roster;
        try
        {
            GlobalValues.CurrentDate = tournament.DateRegistration;
            DataTournaments.RefreshActiveTournamentsCache(true);
            engine.CheckEvents();
            Check(tournament.State == TournamentState.Registration, "native CheckEvents opened the Major registration");
        }
        finally { NativeRegionalMajor.TestInviteStanding = null; }
    }

    private static IEnumerable<bool> MajorLetters(DataTournament tournament)
    {
        foreach (var email in DataEmails.Emails)
            if (email.IsIncoming && Invitations.Content(email) is { } content && content.TournamentData?.Id == tournament.Id)
                yield return content.ForAcademy;
    }

    private static void AssertField(IReadOnlyList<RegionalMajorSeat> initial, IReadOnlyList<RegionalMajorSeat> field, string withdrawn)
    {
        var former = initial.Single(seat => seat.Team.Id == withdrawn);
        var originalIds = initial.Select(seat => seat.Team.Id).ToHashSet(StringComparer.Ordinal);
        var reserve = field.Single(seat => !originalIds.Contains(seat.Team.Id));
        Check(reserve.Team.Region == former.Team.Region && reserve.Stage == former.Stage,
            "the replacement took the same region and stage");
        foreach (var stage in Enumerable.Range(1, 3))
            foreach (var region in VrsRegions.All)
                Check(field.Count(seat => seat.Stage == stage && seat.Team.Region == region) ==
                    initial.Count(seat => seat.Stage == stage && seat.Team.Region == region), $"locked quota {region} stage {stage}");
    }

    private static void AssertSeeds(DataTournament tournament, IReadOnlyList<RegionalMajorSeat> field)
    {
        if (tournament.Stages[0].Participants.Count == 0) tournament.Seed();
        foreach (var stage in Enumerable.Range(1, 3))
        {
            var expected = field.Where(seat => seat.Stage == stage).Select(seat => seat.Team.Id).ToHashSet(StringComparer.Ordinal);
            var actual = tournament.Stages[stage - 1].Participants.ToArray();
            Check(expected.Count == actual.Length && expected.SetEquals(actual.Select(team => team.TeamId)),
                $"native seeded participants exactly match the regional invite list for Stage {stage}");
        }
    }

    private static void CheckLiveRegionChangesPreserveMajorHistory(DataTournament tournament, DataTeam team)
    {
        var store = RegionalMajorStore.Active()!;
        var original = store.Registrations[tournament.Id].Candidates.Single(roster => roster.Id == team.Id);
        var lineup = team.MainSquad ?? throw new InvalidOperationException("The invited roster has no current lineup.");
        var players = lineup.ToArray();
        var mongolianPlayers = MongolianPlayerIds();
        Check(mongolianPlayers.Length == 5, "the save has enough distinct Mongolian players to exercise a region change");

        try
        {
            lineup.Clear();
            foreach (var playerId in mongolianPlayers) lineup.Add(playerId);
            var current = NativeRegionalMajor.CurrentRosterTable().Single(roster => roster.Id == team.Id);
            Check(current.Region == VrsRegion.Asia, "the five-player main lineup recalculates from Europe to Asia");
            var saved = store.Registrations[tournament.Id].Candidates.Single(roster => roster.Id == team.Id);
            Check(saved.Region == original.Region && RegionalInvitePlan.HasSameFive(saved, original.Players),
                "the accepted Major invitation keeps its saved region and original five players");
        }
        finally
        {
            lineup.Clear();
            foreach (var playerId in players) lineup.Add(playerId);
        }
    }

    private static string[] MongolianPlayerIds() => PlayerIdsForCountry("Mongolia", 5);

    private static string[] MixedAsianPlayerIds() => PlayerIdsForCountry("Mongolia", 3)
        .Concat(PlayerIdsForCountry("Kazakhstan", 1))
        .Concat(PlayerIdsForCountry("Australia", 1))
        .ToArray();

    private static string[] PlayerIdsForCountry(string country, int limit)
    {
        var ids = new List<string>(limit);
        var players = DataPlayers.List;
        if (players == null) return Array.Empty<string>();
        var count = players.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        for (var index = 0; index < count && ids.Count < limit; index++)
        {
            if (players[index] is not { } player ||
                !string.Equals(player.Country?.Trim(), country, StringComparison.OrdinalIgnoreCase) ||
                ids.Contains(player.Id, StringComparer.Ordinal)) continue;
            ids.Add(player.Id);
        }
        return ids.ToArray();
    }

    internal static void VerifyRankingButtons(HomeWindow_rd2 home)
    {
        home.SetupRanks();
        var filter = GameObject.Find(RegionalRankingDisplay.FilterName);
        Check(filter != null && filter.transform.IsChildOf(home.transform), "regional filters are displayed inside the game home page");
        var table = NativeRegionalMajor.CurrentRosterTable();
        foreach (var region in VrsRegions.All)
        {
            var button = filter.transform.Find("VrsRegion" + region)?.GetComponent<Button>();
            Check(button != null && button.interactable, $"native rankings can be filtered by {region}");
            button.onClick.Invoke();
            var top = table.Where(row => row.Region == region).Take(5).ToArray();
            Check(top.Length == 5, $"the {region} fixture has at least five ranked teams");
            for (var i = 0; i < top.Length; i++)
            {
                var team = DataTeams.Get(top[i].Id);
                var name = IdentityDisplay.TeamNameText(team, team.Name);
                Check(home.ranks[i].nameTxt.text == name, $"{region} #{i + 1} displays {name} in the correct native ranking order");
            }
        }
    }

    private static void Check([DoesNotReturnIf(false)] bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Regional VRS: " + label);
        Plugin.Logger.LogInfo("PASS: regional VRS " + label);
    }

    private static bool IsIsolatedCareer() =>
        File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")) ||
        File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-fresh-career"));
}
#endif
