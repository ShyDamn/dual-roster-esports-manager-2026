#if DUALROSTER_TESTING
namespace DualRoster.MapRotation;

internal static class MapRotationRuntimeChecks
{
    internal static void Run()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Isolated career required.");
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        FeatureChecks.Check(academy != null, "the isolated fixture has an academy");
        FeatureChecks.FreeRosters(main, academy);
        var active = MapRotationService.ActivePool;
        var reserve = MapRotationService.SupportedPool.Except(active).ToArray();
        FeatureChecks.Check(active.Length == 7 && reserve.Length > 0, "the native build has seven active maps and a playable reserve");
        var outgoing = active.Contains((int)MapType.Overpass) ? (int)MapType.Overpass : active[0];
        var incoming = reserve.Contains((int)MapType.Cache) ? (int)MapType.Cache : reserve[0];
        var before = MapRotationService.Today;
        var notice = MapRotationService.Announce(outgoing, incoming);
        FeatureChecks.Check(notice == null, "the rotation can be announced in a partially played career: " + notice);
        var state = MapRotationService.State()!;
        FeatureChecks.Check(state.Rotation?.Effective == before.AddDays(14) &&
            MapRotationService.ActivePool.SequenceEqual(active), "the native pool remains active until the published date");
        Book(main, DataFinances.Club);
        Book(academy, DataFinances.Academy);
        var academyCamp = MapRotationService.PaidCamp(academy)!;
        FeatureChecks.Check(academyCamp.Map == incoming && MapRotationService.IsCampScheduled(academy, before.AddDays(1)),
            "the academy books an independent slot for the incoming map");

        GlobalValues.CurrentDate = new Il2CppSystem.DateTime(before.AddDays(1).Ticks);
        var map = (MapType)incoming;
        var trainingMaps = MapTrainingEngine.GetEffectiveTrainingMaps(main);
        var ordinary = Enumerable.Range(0, trainingMaps.Count).Select(index => trainingMaps[index])
            .FirstOrDefault(value => value != map);
        var beforeOrdinary = Strength(main, ordinary);
        var beforeMain = Strength(main, map);
        var beforeAcademy = Strength(academy, map);
        MapTrainingEngine.Instance.NextDay();
        var mainSkill = Strength(main, map);
        var academySkill = Strength(academy, map);
        FeatureChecks.Check(mainSkill > beforeMain && academySkill > beforeAcademy, "the actual daily training hook improves both rosters on the incoming map");
        FeatureChecks.Check(Strength(main, ordinary) <= beforeOrdinary, "normal map practice trades off against the bootcamp");
        MapRotationService.TrainToday(academy);
        FeatureChecks.Check(Strength(academy, map) == academySkill &&
            MapRotationService.PaidCamp(academy)?.Sessions.Length == 1, "retry preserves mastery and one completed session");

        var plan = state.Rotation!;
        GlobalValues.CurrentDate = new Il2CppSystem.DateTime(plan.Effective.Ticks);
        TournamentEngine.Instance.CreateNewMapPool();
        FeatureChecks.Check(MapRotationService.ActivePool.SequenceEqual(plan.After) &&
            !MapRotationService.ActivePool.Contains(outgoing), "the native rotation path activates only the announced map swap");
        TournamentEngine.Instance.CreateNewMapPool();
        FeatureChecks.Check(MapRotationService.ActivePool.SequenceEqual(plan.After), "a second daily dispatch leaves the same active pool");
        VerifyVeto(main, plan);
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Plugin.Logger.LogInfo("MAP ROTATION RUNTIME CHECKS PASSED");
    }

    private static void Book(DataTeam team, BudgetLedger ledger)
    {
        var balance = ledger.TotalBudget;
        var problem = MapRotationService.BookCamp(team);
        FeatureChecks.Check(problem == null && ledger.TotalBudget == balance - MapRotationService.Cost(team),
            "the selected roster pays exactly one bootcamp fee: " + problem);
        FeatureChecks.Check(MapRotationService.BookCamp(team) != null &&
            ledger.TotalBudget == balance - MapRotationService.Cost(team), "the second click does not charge again");
    }

    private static void VerifyVeto(DataTeam main, RotationPlan plan)
    {
        var teams = DataTeams.List;
        var counter = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>();
        var opponent = Enumerable.Range(0, counter.Count).Select(index => teams[index])
            .First(team => team != null && team.Id != main.Id && !team.IsDisbanded && team.MainSquad?.Count == 5);
        FeatureChecks.Check(VetoMaps(new DataMatch(main, opponent, null,
            TypeMatch.TRAINING, SeriesType.Bo3, GlobalValues.CurrentDate)).SetEquals(plan.After),
            "a new match runs a native veto over exactly the updated pool");

        var events = DataTournaments.GetByDateRange(GlobalValues.CurrentDate.AddDays(-100), GlobalValues.CurrentDate, null);
        var earlier = Enumerable.Range(0, events.Count).Select(index => events[index])
            .First(item => item != null && item.DateStart.Ticks < GlobalValues.CurrentDate.Ticks && DataTournaments.Get(item.Id) != null);
        var earlierMatch = new DataMatch(main, opponent, earlier, TypeMatch.TRAINING, SeriesType.Bo3, GlobalValues.CurrentDate);
        FeatureChecks.Check(earlierMatch.TournamentId == earlier.Id && VetoMaps(earlierMatch).SetEquals(plan.Before),
            "the native veto for an already-started tournament uses the previous pool");
        FeatureChecks.Check(MapRotationService.ActivePool.SequenceEqual(plan.After), "the already-started event does not leak its pool to later matches");
    }

    private static HashSet<int> VetoMaps(DataMatch match)
    {
        var veto = MatchVetoBuilder.Build(match, MatchOddsCalculator.BuildPlan(match));
        return Enumerable.Range(0, veto.Steps.Count).Select(index => (int)veto.Steps[index].Map).ToHashSet();
    }

    internal static void Reload()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Isolated career required.");
        var state = MapRotationService.State();
        FeatureChecks.Check(state?.Rotation != null && state.AppliedOn != null &&
            MapRotationService.ActivePool.SequenceEqual(state.Rotation.After), "the rotated native pool survives a fresh process");
        var academy = GlobalValues.DataTeam.GetAcademyTeam();
        var camp = MapRotationService.PaidCamp(academy);
        FeatureChecks.Check(camp?.Sessions is { Length: 1 } && Strength(academy, (MapType)camp.Map) >= camp.Sessions[0].MasteryAfter,
            "the academy training result and original payment survive a fresh process");
        Plugin.Logger.LogInfo("MAP ROTATION RELOAD PASSED");
    }

    private static float Strength(DataTeam team, MapType map) =>
        team.MapTraining != null && team.MapTraining.TryGetValue(map, out var value) ? value : 0f;
}
#endif
