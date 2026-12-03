#if DUALROSTER_TESTING
using DualRoster.Shared;

namespace DualRoster.OpenCups;

internal static class OpenCupsNativeChecks
{
    internal static void Run()
    {
        if (!Plugin.TestMode || !File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")))
            throw new InvalidOperationException("Open Cups native checks require the isolated test-copy launcher.");

        var main = GlobalValues.DataTeam ?? throw new InvalidOperationException("The isolated career has no main team.");
        var academy = main.GetAcademyTeam();
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var (offer, team, offerDate) = FindNativeOffer(main, academy, today);
        if (offer == null)
        {
            var diagnostic = CalendarDiagnostic(main, academy, today);
            Plugin.Logger.LogWarning("OPEN CUPS CALENDAR DIAGNOSTIC: " + diagnostic);
            throw new InvalidOperationException("No staggered native Open Cup → regional → Pro League route is available in this isolated career, including future Cup registration windows. " + diagnostic);
        }

        Check(offer.OpenCupEnd < offer.RegionalFinalStart && offer.RegionalFinalEnd < offer.ProLeagueStart,
            "native calendar offers chronologically staggered stages");
        Check(offer.RegionalFinalStart < offer.RegionalFinalEnd && offer.ProLeagueStart < offer.ProLeagueEnd,
            "native calendar stages have positive durations");
        Plugin.Logger.LogInfo($"OPEN CUPS NATIVE OFFER: team={team.Id}; plannedAsOf={offerDate:yyyy-MM-dd}; cup={offer.OpenCupName} {offer.OpenCupStart:yyyy-MM-dd}..{offer.OpenCupEnd:yyyy-MM-dd}; regional={offer.RegionalFinalName} {offer.RegionalFinalStart:yyyy-MM-dd}..{offer.RegionalFinalEnd:yyyy-MM-dd}; final={offer.ProLeagueName} tier={offer.ProLeagueTier} {offer.ProLeagueStart:yyyy-MM-dd}..{offer.ProLeagueEnd:yyyy-MM-dd}; namedProLeague={offer.IsNamedProLeague}");

        if (Environment.GetEnvironmentVariable("DUALROSTER_CREATE_TEST_CAREER") is { Length: > 0 })
        {
            CheckCompleteNativeRoute(offer, team, offerDate);
            Plugin.Logger.LogInfo("OPEN CUPS RUNTIME CHECKS PASSED");
            return;
        }

        var seedTarget = DataTournaments.Get(offer.RegionalFinalId) ??
            throw new InvalidOperationException("The selected route's native regional tournament is missing before the seed check.");
        var targetCount = seedTarget.ParticipantCountTarget;
        var originalState = seedTarget.State;
        Check(targetCount > 0 && (seedTarget.Participants?.Count ?? 0) < targetCount && !Rules.Registered(seedTarget, team),
            "the selected native regional tournament has capacity for the earned seat");
        try
        {
            if (seedTarget.State == TournamentState.Upcoming) seedTarget.State = TournamentState.Registration;
            Check(seedTarget.State == TournamentState.Registration, "the isolated fixture is pre-draw for native registration");
            seedTarget.AddParticipant(team.Id);
            Check(Rules.Registered(seedTarget, team), "DataTournament.AddParticipant records the earned native seat");
            Check((seedTarget.Participants?.Count ?? 0) <= targetCount, "the earned seat does not overfill the native tournament");
            if (seedTarget.Stages == null || seedTarget.Stages.Count == 0) seedTarget.Initialize();
            Check(seedTarget.Stages != null && seedTarget.Stages.Count > 0, "the native tournament has a first stage to seed");
            seedTarget.Seed();
            Check(FirstStageContains(seedTarget, team.Id), "DataTournament.Seed copies Participants into the native first-stage draw");
        }
        finally
        {
            seedTarget.State = originalState;
        }

        var core = OpenCupsRuntime.CurrentCore(team);
        var path = OpenCupsPolicy.Start(team.Id, "test-open-cup", "test-regional", "test-pro", core);
        var changed = OpenCupsPolicy.Advance(path, finished: true, place: 1,
            currentCore: new[] { core[0], core[1], "changed-3", "changed-4", "changed-5" }, nextSlotOpen: true);
        Check(changed.NativeSlotEventId == null && changed.Path.Reason == OpenCupsReason.CoreChanged,
            "a Cup champion who changed more than two starters receives no slot");

        Plugin.Logger.LogInfo($"OPEN CUPS RUNTIME CHECKS PASSED: cup={offer.OpenCupName}; regional={seedTarget.Name}; tier={seedTarget.Tier}; originalState={originalState}; participantLimit={targetCount}; seededTeam={team.Id}; firstStage={seedTarget.CurrentStageIndex}");
    }

    private static void CheckCompleteNativeRoute(OpenCupsOffer offer, DataTeam team, DateTime offerDate)
    {
        var cup = Resolve(offer.OpenCupId);
        var regional = Resolve(offer.RegionalFinalId);
        var league = Resolve(offer.ProLeagueId);
        var planned = OpenCupsRuntime.Start(team, cup.Id, offerDate);
        Check(OpenCupsRuntime.PathFor(team) is { Stage: OpenCupsStage.OpenCup, Status: OpenCupsStatus.Active },
            "one career stores the three native event ids from the normal Open Cup action: " + planned);
        var events = new[] { cup, regional, league };
        var originalDate = GlobalValues.CurrentDate;
        try
        {
            foreach (var tournament in events)
            {
                var registration = tournament.DateRegistration;
                GlobalValues.CurrentDate = registration;
                tournament.State = TournamentState.Registration;
                OpenCupsRuntime.OnDay(new DateTime(registration.Ticks));
                Check(Rules.Registered(tournament, team) && OpenCupsRuntime.PathFor(team)?.CurrentEventId == tournament.Id,
                    $"native entry reaches {tournament.Name} through the tracked path");
                if (tournament.Stages == null || tournament.Stages.Count == 0) tournament.Initialize();
                tournament.Seed();
                Check(FirstStageContains(tournament, team.Id), $"native seeding includes the earned roster in {tournament.Name}");
                CompleteControlledEvent(tournament, team);
                OpenCupsRuntime.OnDay(new DateTime(tournament.DateEnd.Ticks).Date);
            }
            Check(OpenCupsRuntime.PathFor(team) is { Stage: OpenCupsStage.ProLeague, Status: OpenCupsStatus.Complete },
                "a single route progresses through the Open Cup, regional event and league to completion");
            Plugin.Logger.LogInfo($"OPEN CUPS THREE-EVENT FIXTURE PASSED: {cup.Name} -> {regional.Name} -> {league.Name}");
        }
        finally { GlobalValues.CurrentDate = originalDate; }
    }

    private static void CompleteControlledEvent(DataTournament tournament, DataTeam team)
    {
        var opponent = DataTeams.Get(team.Id == "Valtari" ? "Siprit" : "Valtari") ??
            throw new InvalidOperationException("A native match opponent is needed.");
        GlobalValues.CurrentDate = tournament.DateStart;
        tournament.State = TournamentState.InProgress;
        var match = new DataMatch(team, opponent, tournament, TypeMatch.TRAINING, SeriesType.Bo1, tournament.DateStart)
        {
            Id = "dualroster-cup-check-" + Guid.NewGuid().ToString("N")
        };
        MatchStorage.Add(match);
        MatchesEngine.Instance.EndMatch(match, MatchesEngine.ForceSeries(match, true));
        Check(MatchStorage.Get(match.Id) is { IsMatchOver: true } saved && saved.TournamentId == tournament.Id &&
            saved.WinnerId == team.Id, $"{tournament.Name} records the controlled replay win through the native match engine");
        tournament.FinalList.Clear();
        tournament.FinalList.Add(new TournamentFinalData { TeamId = team.Id, Place = 1 });
        tournament.State = TournamentState.Finished;
    }

    private static DataTournament Resolve(string id) => DataTournaments.Get(id) ??
        throw new InvalidOperationException($"Native Open Cups event {id} is unavailable.");

    private static (OpenCupsOffer? Offer, DataTeam Team, DateTime Date) FindNativeOffer(DataTeam main, DataTeam? academy, DateTime today)
    {
        var teams = new List<DataTeam> { main };
        if (academy != null) teams.Add(academy);
        foreach (var team in teams)
        {
            var dates = new[] { today }
                .Concat(OpenCupsRuntime.CalendarEvents(today)
                    .Where(x => x.Tier == TournamentType.T4 && x.State is TournamentState.Upcoming or TournamentState.Registration)
                    .Select(x => new DateTime(x.DateRegistration.Ticks).Date.AddDays(-1))
                    .Where(x => x >= today.Date))
                .Distinct()
                .OrderBy(x => x);
            foreach (var date in dates)
            {
                var offer = OpenCupsRuntime.Offers(team, date).FirstOrDefault();
                if (offer != null) return (offer, team, date);
            }
        }
        return (null, main, today);
    }

    private static string CalendarDiagnostic(DataTeam main, DataTeam? academy, DateTime today)
    {
        var events = OpenCupsRuntime.CalendarEvents(today)
            .Where(x => x.Tier is TournamentType.T1 or TournamentType.T2 or TournamentType.T3 or TournamentType.T4 ||
                (x.Name ?? "").Contains("Pro League", StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.DateStart.Ticks)
            .Take(40)
            .ToArray();
        var mainId = main.Id;
        var academyId = academy?.Id;
        var tiers = string.Join(",", new[] { TournamentType.T1, TournamentType.T2, TournamentType.T3, TournamentType.T4 }
            .Select(x => $"{x}:{TournamentEngine.LadderTierRank(x)}"));
        var entries = string.Join(" | ", events.Select(x =>
            $"{x.Id}/{x.Name};tier={x.Tier};state={x.State};lan={x.IsLan};reg={new DateTime(x.DateRegistration.Ticks):yyyy-MM-dd};qual={new DateTime(x.DateQualification.Ticks):yyyy-MM-dd};start={new DateTime(x.DateStart.Ticks):yyyy-MM-dd};end={new DateTime(x.DateEnd.Ticks):yyyy-MM-dd};seats={x.Participants?.Count ?? 0}/{x.ParticipantCountTarget};main={Rules.Registered(x, main)};academy={academy != null && Rules.Registered(x, academy)}"));
        return $"today={today:yyyy-MM-dd};calendarEvents={events.Length};tiers=[{tiers}];main={mainId};academy={academyId ?? "none"};events=[{entries}]";
    }

    private static bool FirstStageContains(DataTournament tournament, string teamId)
    {
        if (tournament.Stages == null || tournament.Stages.Count == 0) return false;
        var stage = tournament.Stages[0];
        if (stage?.Participants == null) return false;
        foreach (var participant in stage.Participants)
            if (participant != null && participant.TeamId == teamId) return true;
        return false;
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }
}
#endif
