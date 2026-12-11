using DualRoster.CareerQualifiers;

internal static class AtlantaChecks
{
    internal static void VerifyTopology(Action<bool, string> check)
    {
        var open = AtlantaBracketPlan.Open;
        var closed = AtlantaBracketPlan.Closed;
        check(open.Waves.Select(wave => wave.Day).SequenceEqual(new[] { 7, 8 }), "Atlanta open spans February 7–8");
        check(open.Games.Count(match => match.BestOf == 1) == 8 &&
            open.Games.Count(match => match.BestOf == 3) == 4, "Atlanta open uses four BO3 deciders");
        check(closed.Waves.Select(wave => wave.Hour).SequenceEqual(new[] { 11, 14, 17, 20, 14, 17, 20, 17, 20 }),
            "Atlanta closed uses the nine published waves");
        check(closed.Games.GroupBy(match => match.Wave).OrderBy(wave => wave.Key).Select(wave => wave.Count())
            .SequenceEqual(new[] { 4, 4, 4, 4, 4, 4, 2, 2, 1 }), "Atlanta closed has the published number of matches per wave");
        check(closed.Games.Length == 29 && closed.Games.All(match => match.BestOf == 3), "Atlanta closed uses 29 BO3s");
        VerifyRoutes(open, 4, check);
        VerifyRoutes(closed, 2, check);
    }

    private static void VerifyRoutes(AtlantaBracketPlan plan, int qualifiers, Action<bool, string> check)
    {
        var seats = new Dictionary<(int Match, int Slot), int>();
        var losses = new int[17];
        var advanced = new List<int>();
        var distinctFixtures = true;
        var validLosses = true;
        var legalSchedule = true;
        foreach (var match in plan.Games.OrderBy(match => match.Wave).ThenBy(match => match.Id))
        {
            if (match.OpeningSeed > 0)
            {
                seats.Add((match.Id, 0), match.OpeningSeed);
                seats.Add((match.Id, 1), 17 - match.OpeningSeed);
            }
            var winner = seats[(match.Id, 0)];
            var loser = seats[(match.Id, 1)];
            distinctFixtures &= winner != loser;
            losses[loser]++;
            var threshold = plan == AtlantaBracketPlan.Open ? 1 : 2;
            validLosses &= losses[winner] < threshold;
            if (match.Winner is { } winSeat)
            {
                legalSchedule &= plan.Games[winSeat.Match].Wave > match.Wave;
                seats.Add((winSeat.Match, winSeat.Slot), winner);
            }
            else advanced.Add(winner);
            if (match.Loser is { } loseSeat)
            {
                legalSchedule &= plan.Games[loseSeat.Match].Wave > match.Wave;
                seats.Add((loseSeat.Match, loseSeat.Slot), loser);
            }
            else validLosses &= losses[loser] == threshold;
        }
        check(distinctFixtures, "A club occupies only one slot per match");
        check(validLosses, "The bracket eliminates clubs only after the required number of losses");
        check(legalSchedule, "Every destination starts in a later wave than its feeder");
        check(advanced.Count == qualifiers && advanced.Distinct().Count() == qualifiers, "Terminal wins yield exactly the allotted unique seats");
    }
}
