using DualRoster.OpenCups;

OpenCupsChecks.Run();

internal static class OpenCupsChecks
{
    internal static void Run()
    {
        var core = new[] { "p1", "p2", "p3", "p4", "p5" };
        var path = OpenCupsPolicy.Start("main", "cup-1", "regional-1", "pro-1", core);

        var pending = OpenCupsPolicy.Advance(path, finished: false, place: null, currentCore: core, nextSlotOpen: true);
        Check(ReferenceEquals(path, pending.Path) && pending.NativeSlotEventId == null,
            "unfinished cups cannot advance the ladder");

        var cupWin = OpenCupsPolicy.Advance(path, finished: true, place: 1,
            currentCore: new[] { "p1", "p2", "p3", "new4", "new5" }, nextSlotOpen: true);
        Check(cupWin.Path.Stage == OpenCupsStage.RegionalFinal && cupWin.Path.Status == OpenCupsStatus.Active,
            "a cup winner with three retained starters advances to the regional final");
        Check(cupWin.NativeSlotEventId == "regional-1", "the cup win fields the selected native regional final");

        var runnerUp = OpenCupsPolicy.Advance(path, finished: true, place: 2, currentCore: core, nextSlotOpen: true);
        Check(runnerUp.Path.Status == OpenCupsStatus.Eliminated && runnerUp.NativeSlotEventId == null,
            "a runner-up cannot claim the champion's regional slot");

        var rosterChanged = OpenCupsPolicy.Advance(path, finished: true, place: 1,
            currentCore: new[] { "p1", "p2", "new3", "new4", "new5" }, nextSlotOpen: true);
        Check(rosterChanged.Path.Status == OpenCupsStatus.Eliminated && rosterChanged.Path.Reason == OpenCupsReason.CoreChanged,
            "changing more than two starters invalidates the earned slot");

        var missedWindow = OpenCupsPolicy.Advance(path, finished: true, place: 1, currentCore: core, nextSlotOpen: false);
        Check(missedWindow.Path.Status == OpenCupsStatus.SlotMissed && missedWindow.NativeSlotEventId == null,
            "a closed, drawn, full, or conflicting native event cannot receive a late slot");

        var missingResult = OpenCupsPolicy.Advance(path, finished: true, place: null, currentCore: core, nextSlotOpen: true);
        Check(missingResult.Path.Status == OpenCupsStatus.Eliminated && missingResult.Path.Reason == OpenCupsReason.NoFinalPlacement,
            "a finished tournament without a native result cannot advance");

        var waiting = OpenCupsPolicy.WaitForRegistration(path);
        Check(waiting.Status == OpenCupsStatus.Active && waiting.Stage == OpenCupsStage.OpenCup &&
            waiting.Reason == OpenCupsReason.WaitingForRegistration,
            "a champion stays on the completed stage while the next native registration is still upcoming");
        var entryCore = new[] { "p1", "p2", "changed3", "changed4", "changed5" };
        var cupEntered = OpenCupsPolicy.EnterOpenCup(waiting, entryCore);
        Check(cupEntered.Reason == OpenCupsReason.None && cupEntered.CorePlayerIds.SequenceEqual(entryCore),
            "a future Open Cup snapshots the roster only when the native entry is submitted");
        var released = OpenCupsPolicy.Advance(waiting, finished: true, place: 1, currentCore: core, nextSlotOpen: true);
        Check(released.Path.Stage == OpenCupsStage.RegionalFinal && released.NativeSlotEventId == "regional-1",
            "the retained win fields the native slot once the upcoming event opens");

        var finalWin = OpenCupsPolicy.Advance(cupWin.Path, finished: true, place: 1, currentCore: core, nextSlotOpen: true);
        Check(finalWin.Path.Stage == OpenCupsStage.ProLeague && finalWin.NativeSlotEventId == "pro-1",
            "a regional-final champion receives a native Pro League slot");

        var proFinish = OpenCupsPolicy.Advance(finalWin.Path, finished: true, place: 4, currentCore: core, nextSlotOpen: false);
        Check(proFinish.Path.Status == OpenCupsStatus.Complete,
            "completing the Pro League stage closes the path regardless of placement");

        var academyPath = OpenCupsPolicy.Start("academy", "academy-cup", "academy-regional", "academy-pro", core);
        Check(academyPath.TeamId != path.TeamId && academyPath.OpenCupId != path.OpenCupId,
            "main and academy paths keep separate team and event identities");

        ExpectArgument(() => OpenCupsPolicy.Start("main", "cup", "cup", "pro", core),
            "a path rejects duplicate native event ids");
        ExpectArgument(() => OpenCupsPolicy.Start("main", "cup", "regional", "pro", new[] { "p1", "p1", "p3", "p4", "p5" }),
            "a path requires five distinct core players");

        Check(OpenCupsPolicy.RetainsMajority(core, new[] { "p1", "p2", "p3", "new4", "new5" }),
            "three of five original starters retain the core");
        Check(!OpenCupsPolicy.RetainsMajority(core, new[] { "p1", "p2", "new3", "new4", "new5" }),
            "two of five original starters do not retain the core");

        var schedule = OpenCupsPolicy.HasStaggeredSchedule(new DateTime(2026, 6, 1),
            new(new DateTime(2026, 7, 12), new DateTime(2026, 7, 9), new DateTime(2026, 7, 14)),
            new(new DateTime(2026, 12, 14), new DateTime(2026, 12, 11), new DateTime(2026, 12, 18)),
            new(new DateTime(2027, 2, 4), new DateTime(2027, 1, 15), new DateTime(2027, 2, 7)));
        Check(schedule, "native dates allow a cup winner to enter a later regional final and Pro League event");
        Check(!OpenCupsPolicy.HasStaggeredSchedule(new DateTime(2026, 6, 1),
                new(new DateTime(2026, 7, 12), new DateTime(2026, 7, 9), new DateTime(2026, 7, 14)),
                new(new DateTime(2026, 12, 14), new DateTime(2026, 7, 13), new DateTime(2026, 12, 18)),
                new(new DateTime(2027, 2, 4), new DateTime(2027, 1, 15), new DateTime(2027, 2, 7))),
            "an event drawn before the cup finishes cannot be offered as the next step");

        Console.WriteLine("Open Cups checks passed.");
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
    }

    private static void ExpectArgument(Action action, string description)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException(description);
    }
}
