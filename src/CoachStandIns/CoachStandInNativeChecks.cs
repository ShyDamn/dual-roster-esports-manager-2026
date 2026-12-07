#if DUALROSTER_TESTING
using UnityEngine.UI;

namespace DualRoster.CoachStandIns;

internal static class CoachStandInNativeChecks
{
    private const string MatchId = "3b4fe8a2-e085-bb5e-83fa-d31c95b6b400";
    private const string EventId = "dr-calendar-2027-iem-cologne";

    internal static void Run()
    {
        CheckIsolation();
        var team = GlobalValues.DataTeam;
        var coach = CoachStandInService.Coach(team, null);
        var tournament = DataTournaments.Get(EventId);
        var match = GlobalValues.TodayMatches.ToArray().Single(item => item.Id == MatchId);
        FeatureChecks.Check(coach?.Id == "Kuben" && CoachStandInService.Core(tournament, team).Length == 5 &&
            match.TournamentId == EventId && !match.IsMatchOver, "the isolated IEM Cologne career has Kuben and the genuine unplayed PARIVISION match");

        var original = team.MainSquad.ToArray();
        var full = team.FullSquad.ToArray();
        var staff = team.FullStaff.ToArray();
        var injured = EstablishInjury(tournament, team);
        CheckPreparationWindow(tournament, team);
        OpenOverview(tournament);
        ClickCoachButton();
        FeatureChecks.Check(CoachStandInService.Inspect(tournament, team).IsDeclared, "the visible native tournament button declares Kuben");
        ClickCoachButton();
        FeatureChecks.Check(CoachStandInService.Inspect(tournament, team).IsActive, "the visible native tournament button authorizes the replacement");

        var identity = Entry().Identity;
        AssertWorldRoster(team, identity.Id, original, full, staff);
        PlayNativeQuickMatch(match);
        VerifyMaps(match, identity.Id, injured.Id);
        FeatureChecks.Check(Entry().FirstMatchId == match.Id, "the emergency appearance was registered against the actual match");
        AssertWorldRoster(team, identity.Id, original, full, staff);
        var stats = PlayerStatsDatabase.Get(identity.Id);
        FeatureChecks.Check(stats != null && stats.Id == identity.Id, "the coach owns a native PlayerStatsDatabase record");
        CheckArchive(identity);
        SaveWriter.Drain();
        Plugin.Logger.LogInfo("COACH STAND-IN NATIVE CHECKS PASSED");
    }

    internal static void RunReload()
    {
        CheckIsolation();
        var entry = Entry();
        var team = GlobalValues.DataTeam;
        var tournament = DataTournaments.Get(EventId);
        var match = MatchStorage.Get(MatchId);
        FeatureChecks.Check(entry.FirstMatchId == MatchId && entry.InjuredId != null, "the stand-in entry and match ID were restored");
        VerifyMaps(match, entry.Identity.Id, entry.InjuredId!);
        CheckArchive(entry.Identity);
        CheckNativeArchiveRow(match, entry.Identity);
        FeatureChecks.Check(PlayerStatsDatabase.Get(entry.Identity.Id) != null && !team.MainSquad.Contains(entry.Identity.Id) &&
            !team.FullSquad.Contains(entry.Identity.Id), "statistics survived reload without a coach in the saved player roster");

        var injured = DataPlayers.Get(entry.InjuredId!);
        injured.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
        var offer = CoachStandInService.Inspect(tournament, team);
        FeatureChecks.Check(Entry().Returned && !offer.IsActive && !offer.CanActivate &&
            !CoachStandInService.TryActivate(tournament, team, injured.Id, out _) && team.MainSquad.Contains(injured.Id),
            "the recovered player resumes his seat and the used substitution cannot be reactivated");
        Plugin.Logger.LogInfo("COACH STAND-IN RELOAD CHECKS PASSED");
    }

    private static void CheckIsolation() => FeatureChecks.Check(Plugin.TestMode &&
        File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")), "the coach checks use a marked isolated career");

    private static CoachStandInEntry Entry() => CoachStandInStore.Open()!.Find(EventId, GlobalValues.DataTeam.Id) ??
        throw new InvalidOperationException("The IEM coach entry is absent.");

    private static DataPlayer EstablishInjury(DataTournament tournament, DataTeam team)
    {
        var starters = CoachStandInService.Core(tournament, team).Select(DataPlayers.Get).ToArray();
        foreach (var player in starters)
            if (player.PhysicalStatus.CurrentStatus != PhysicalStatusType.Active)
                player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Other, 0);
        var injured = starters[0];
        injured.PhysicalStatus.SetStatus(PhysicalStatusType.Injured, PhysicalStatusChangeReason.Injury, 3);
        FeatureChecks.Check(CoachStandInService.Inspect(tournament, team).Injured?.Id == injured.Id,
            $"native injury triggers the offer for {injured.Nick}");
        return injured;
    }

    private static void CheckPreparationWindow(DataTournament tournament, DataTeam team)
    {
        var state = tournament.State;
        var tier = tournament.Tier;
        var matches = GlobalValues.TodayMatches;
        try
        {
            tournament.State = TournamentState.Qualification;
            GlobalValues.TodayMatches = new Il2CppSystem.Collections.Generic.List<DataMatch>();
            FeatureChecks.Check(CoachStandInService.Inspect(tournament, team).CanDeclare,
                "a registered normal tournament can declare the coach during preparation without a match today");
            tournament.Tier = TournamentType.Major;
            FeatureChecks.Check(!CoachStandInService.Inspect(tournament, team).CanDeclare,
                "a Major keeps the substitute registration deadline");
        }
        finally
        {
            tournament.State = state;
            tournament.Tier = tier;
            GlobalValues.TodayMatches = matches;
        }
    }

    private static void OpenOverview(DataTournament tournament)
    {
        var navigation = MainWindows.Instance;
        navigation.SwitchWindows("tournament", tournament, false);
        var native = navigation._currentWindow?.TryCast<TournamentWindow>();
        FeatureChecks.Check(native != null && native._tournament.Id == tournament.Id, "the actual IEM overview is current");
        native!.ShowOverview();
    }

    private static void ClickCoachButton()
    {
        var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
        var button = overview?.GetComponentsInChildren<Button>(false)
            .SingleOrDefault(element => element.gameObject.name == "DualRosterCoachStandIn" && element.interactable);
        FeatureChecks.Check(button != null && button.gameObject.activeInHierarchy, "the native tournament coach action is visible");
        button!.onClick.Invoke();
    }

    private static void PlayNativeQuickMatch(DataMatch match)
    {
        GlobalValues.CurrentMatch = match;
        var creator = PopupCreator.Instance;
        FeatureChecks.Check(creator.CreateDebugPopup() && creator._debugMatch._currentMatch.Id == match.Id, "native match preview loads PARIVISION");
        var popup = creator._debugMatch;
        ClickMatchButton(popup._canvasGo, nameof(PopupStartDebugMatch.ClickQuickMatch));
        ClickMatchButton(popup._quickMatchWindowCg.gameObject, nameof(PopupStartDebugMatch.FastResult));
    }

    private static void ClickMatchButton(UnityEngine.GameObject scope, string method)
    {
        var button = scope.GetComponentsInChildren<Button>(false).SingleOrDefault(element =>
            Enumerable.Range(0, element.onClick.GetPersistentEventCount()).Any(i => element.onClick.GetPersistentMethodName(i) == method));
        FeatureChecks.Check(button != null && button.interactable, $"native match control {method} is available");
        button!.onClick.Invoke();
    }

    private static void VerifyMaps(DataMatch match, string coach, string injured)
    {
        FeatureChecks.Check(match != null && match.IsMatchOver && !match.ByTechicalIssue && match.MapStats.Count > 0,
            "the native quick match completes with actual maps rather than a forfeit");
        var teamId = GlobalValues.DataTeam.Id;
        foreach (var map in match.MapStats.ToArray())
            FeatureChecks.Check(map.GetPlayerTeam(coach) == teamId && map.GetPlayerTeam(injured) != teamId &&
                map.TeamStats[teamId]._playerIds.Count == 5,
                $"the native map {map.Id} credits Kuben among exactly five participants");
    }

    private static void AssertWorldRoster(DataTeam team, string identity, string[] main, string[] full, string[] staff)
    {
        FeatureChecks.Check(team.MainSquad.ToArray().SequenceEqual(main) && team.FullSquad.ToArray().SequenceEqual(full) &&
            team.FullStaff.ToArray().SequenceEqual(staff) && DataPlayers.Get(identity) == null,
            "the temporary player ID and lineup do not leak beyond the match scope");
        var list = DataPlayers.List;
        var count = list.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        FeatureChecks.Check(Enumerable.Range(0, count).All(i => list[i].Id != identity),
            "the temporary player is never listed in the world player pool");
    }

    private static void CheckArchive(CoachStandInIdentity identity)
    {
        using (CoachStandInService.WithArchivedPlayers(new[] { identity.Id }))
            FeatureChecks.Check(DataPlayers.Get(identity.Id)?.Nick == "Kuben" &&
                CoachStandInService.ArchivedCoach(identity.Id)?.Id == "Kuben", "the historical stats resolve the original coach's identity");
        FeatureChecks.Check(DataPlayers.Get(identity.Id) == null, "opening the archive does not put the coach on the player market");
    }

    private static void CheckNativeArchiveRow(DataMatch match, CoachStandInIdentity identity)
    {
        var creator = PopupCreator.Instance;
        creator.ShowMatchDetails(match.Id);
        var popup = creator._matchDetailsPopup;
        var details = popup.GetComponentInChildren<PopupMatchDetailsSetup>(true);
        var row = popup.GetComponentsInChildren<MapDetailsRow>(false).First(item => item.Stats != null);
        details.OnMapRowClicked(row);
        var player = popup.GetComponentsInChildren<MatchPlayerStatRow>(false).SingleOrDefault(item => item._playerId == identity.Id);
        FeatureChecks.Check(player != null && player._nick.text == "Kuben" &&
            player.GetContextUser()?.TryCast<DataStaff>()?.Id == identity.StaffId,
            "the actual archived match row displays Kuben and points to the existing staff profile");
    }
}
#endif
