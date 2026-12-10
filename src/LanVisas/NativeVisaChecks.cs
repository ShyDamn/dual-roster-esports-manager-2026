#if DUALROSTER_TESTING
using DualRoster.RosterRules;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.LanVisas;

internal static class NativeVisaChecks
{
    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "LAN visas are exercised only in a marked scratch career");
        var club = GlobalValues.DataTeam ?? throw new InvalidOperationException("The scratch club is missing.");
        var core = TournamentRosterRuleService.MainSquadIds(club);
        FeatureChecks.Check(core.Length == 5, "the scratch club has five starters");
        var originalMain = club.MainSquad;
        var reserve = FindReserve(club, core, out var addedReserve);
        var originalToday = GlobalValues.CurrentDate;
        var opponent = DataTeams.ERSTable().ToArray().First(team => !Rules.IsPlayerTeam(team) && team.MainSquad?.Count == 5);
        var originalRoot = MessagePackStorage.PATH;
        var nonce = Guid.NewGuid().ToString("N");
        var fixtureRoot = Path.Combine(Path.GetFullPath(originalRoot), "lan-visa-fixture-" + nonce);
        var tournament = new DataTournament
        {
            Id = "dr-visa-test-" + nonce,
            CupId = "dr-visa-test-" + nonce,
            Name = "Тест",
            Country = "United States",
            City = "Austin",
            DateEnd = originalToday.AddDays(50),
            HasSchedule = true,
            IsLan = true,
            Tier = TournamentType.T1,
            Rating = 3.5f
        };
        var players = core.Select(DataPlayers.Get).Append(reserve).ToArray();
        var passports = players.Select(player => player.Country).ToArray();
        var attached = false;
        try
        {
            MessagePackStorage.PATH = fixtureRoot;
            var config = TournamentEngine.Instance.GetConfig(tournament.Tier);
            tournament.Setup(config.CalculateMoney(tournament.Rating), config.CalculateeERS(tournament.Rating));
            var deadline = VisaPolicy.Deadline(NativeVisaPlans.Arrival(tournament, club));
            var nativeRegistration = new DateTime(tournament.DateRegistration.Ticks).Date;
            var filed = NativeVisaPlans.FilingDay(tournament);
            FeatureChecks.Check((deadline - nativeRegistration).Days == 1,
                "the T1 native registration really leaves only a single day before the visa cutoff");
            FeatureChecks.Check((deadline - filed).Days >= VisaPolicy.MinimumNoticeDays,
                $"the invitation window provides {(deadline - filed).Days} days to prepare visa documents");
            var affectedId = core[0];
            tournament.Id = FixtureId(tournament, club.Id, affectedId, filed, deadline);
            tournament.CupId = tournament.Id;
            DataTournaments.Add(tournament);
            attached = true;

            var store = RosterRuleStore.ForCurrentCareer() ?? throw new InvalidOperationException("The scratch roster store is unavailable.");
            var record = new RosterRuleRecord
            {
                TournamentId = tournament.Id,
                TeamId = club.Id,
                Mode = TournamentRosterMode.DirectVrsSimulation,
                InvitedCorePlayerIds = core,
                RegisteredCorePlayerIds = core,
                EmergencySubstitutePlayerId = reserve.Id,
                Locked = true,
                Automatic = true
            };
            FeatureChecks.Check(store.TrySave(record, out _), "native tournament roster is locked with its named reserve");
            GlobalValues.CurrentDate = tournament.DateRegistration;
            if (tournament.Participants == null) tournament.Initialize();
            tournament.State = TournamentState.Registration;
            foreach (var player in players) player.Country = "United States";
            players[0].Country = "Argentina";

            TournamentEngine.Instance.RegisterPlayer(tournament, club);
            FeatureChecks.Check(Rules.Registered(tournament, club) && NoticeCount(tournament) == 1,
                "native registration posts the notice immediately despite the short T1 window");
            NativeVisaPlans.NotifyUpcoming();
            FeatureChecks.Check(NoticeCount(tournament) == 1, "one native warning is written for repeated checks of this LAN");
            var plan = NativeVisaPlans.Current(tournament, club)?.Plan
                ?? throw new InvalidOperationException("The notified LAN case could not be read back.");
            FeatureChecks.Check(plan.Cases.Single().PlayerId == affectedId && plan.Decision.CanAuthorizeReserve,
                "only the delayed or refused starter is at risk and the named reserve is eligible");
            VerifyActionLayout(tournament);
            FeatureChecks.Check(NativeVisaPlans.ConfirmReserve(tournament, club, plan.Key) &&
                !NativeVisaPlans.ConfirmReserve(tournament, club, plan.Key), "reserve confirmation is stored exactly once");

            tournament.State = TournamentState.InProgress;
            GlobalValues.CurrentDate = tournament.DateStart;
            var bucket = tournament.Stages[0].GetStageBucket(0, 0);
            var match = new DataMatch(club, opponent, tournament, bucket?.TypeMatch ?? (TypeMatch)0,
                SeriesType.Bo1, GlobalValues.CurrentDate);
            var mainPointer = club.MainSquad.Pointer;
            var fullPointer = club.FullSquad.Pointer;
            using (var lineup = VisaMatchLineup.Begin(match))
            {
                FeatureChecks.Check(lineup != null && club.MainSquad.Count == 5 && club.MainSquad.Contains(reserve.Id) &&
                    !club.FullSquad.Contains(affectedId), "the real Quick Match availability scope fields the authorized visa reserve");
            }
            FeatureChecks.Check(club.MainSquad.Pointer == mainPointer && club.FullSquad.Pointer == fullPointer &&
                club.MainSquad.ToArray().SequenceEqual(core), "the career lineup is restored byte-for-byte after match preparation");

            var training = new DataMatch(club, opponent, tournament, TypeMatch.TRAINING, SeriesType.Bo1, GlobalValues.CurrentDate);
            FeatureChecks.Check(VisaMatchLineup.Begin(training) == null, "visa restrictions do not enter a practice match");
        }
        finally
        {
            GlobalValues.CurrentDate = originalToday;
            MessagePackStorage.PATH = originalRoot;
            for (var index = 0; index < players.Length; index++) players[index].Country = passports[index];
            if (addedReserve)
            {
                club.RemoveUser(reserve);
                NativeMainSquad.SetWithoutNotification(club, originalMain);
            }
            if (attached)
            {
                DataEmails.DeleteByAuthor(tournament.Id, EmailAuthorType.Tournament);
                DataTournaments.Remove(tournament.Id);
            }
            if (Directory.Exists(fixtureRoot)) Directory.Delete(fixtureRoot, recursive: true);
        }
        Plugin.Logger.LogInfo("LAN VISA CHECKS PASSED");
    }

    private static void VerifyActionLayout(DataTournament tournament)
    {
        var menu = MainWindows.Instance ?? throw new InvalidOperationException("The scratch career has no window navigation.");
        try
        {
            menu.SwitchWindows("tournament", tournament, false);
            var overview = UnityEngine.Object.FindObjectOfType<TournamentOverview>();
            var parent = overview._registrationYes.transform.parent;
            var row = parent.Find("DualRosterTournamentEntries/MainEntry/Actions")
                ?? throw new InvalidOperationException("The native main roster registration row is missing.");
            var inline = row.Find(TournamentVisaActionPatch.InlineControlName)?.GetComponent<RectTransform>();
            FeatureChecks.Check(inline != null && inline.gameObject.activeInHierarchy &&
                !inline.GetComponent<LayoutElement>().ignoreLayout &&
                parent.Find(TournamentVisaActionPatch.MainControl) == null,
                "registration displays the visa action within the main roster row with no floating duplicate");
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(row.TryCast<RectTransform>());
            var bounds = WorldBounds(inline!);
            FeatureChecks.Check(bounds.width > 0 && bounds.height > 0 &&
                row.GetComponentsInChildren<Button>().All(button => button.name == TournamentVisaActionPatch.InlineControlName ||
                    !bounds.Overlaps(WorldBounds(button.GetComponent<RectTransform>()))),
                "visa and registration buttons have separate hit rectangles");

            tournament.State = TournamentState.Qualification;
            overview.Renew();
            Canvas.ForceUpdateCanvases();
            var floating = parent.Find(TournamentVisaActionPatch.MainControl)?.GetComponent<RectTransform>();
            var coach = parent.Find(CoachStandIns.CoachStandInView.ControlName)?.GetComponent<RectTransform>();
            FeatureChecks.Check(!inline!.gameObject.activeInHierarchy && floating != null &&
                floating.gameObject.activeInHierarchy &&
                (coach == null || !WorldBounds(floating).Overlaps(WorldBounds(coach))),
                "after registration the visa action stays accessible outside the closed roster row and coach action");
        }
        finally
        {
            tournament.State = TournamentState.Registration;
            menu.SwitchWindows("home");
        }
    }

    private static Rect WorldBounds(RectTransform transform)
    {
        var rect = transform.rect;
        var min = transform.TransformPoint(new Vector3(rect.xMin, rect.yMin, 0));
        var max = transform.TransformPoint(new Vector3(rect.xMax, rect.yMax, 0));
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private static int NoticeCount(DataTournament tournament) =>
        DataEmails.Emails.ToArray().Count(email => email.Author?.AuthorId == tournament.Id &&
            email.Subject is "Состав рискует не получить визы на LAN" or "LAN travel clearance at risk");

    private static string FixtureId(DataTournament tournament, string clubId, string playerId, DateTime filed, DateTime deadline)
    {
        var keyPrefix = tournament.Id;
        var starts = new DateTime(tournament.DateStart.Ticks).Date;
        return Enumerable.Range(0, 2048).Select(index => $"{keyPrefix}-{index}").First(id =>
            VisaPolicy.Evaluate(VisaPolicy.CaseKey(id, clubId, starts), playerId, "AR", "US", filed, deadline)?.AtRisk == true);
    }

    private static DataPlayer FindReserve(DataTeam team, IReadOnlyList<string> core, out bool added)
    {
        added = false;
        if (TournamentRosterRuleService.SubstituteIds(team).FirstOrDefault() is { } reserve) return DataPlayers.Get(reserve);
        var players = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>();
        var free = Enumerable.Range(0, players.Count).Select(index => DataPlayers.List[index]).First(player =>
            player is { Retired: false } && string.IsNullOrEmpty(player.TeamId) &&
            player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active);
        team.AddUser(free);
        var startingFive = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var id in core) startingFive.Add(id);
        team.MainSquad = startingFive;
        added = true;
        return free;
    }
}
#endif
