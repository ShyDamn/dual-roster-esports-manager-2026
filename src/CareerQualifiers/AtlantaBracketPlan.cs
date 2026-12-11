namespace DualRoster.CareerQualifiers;

internal enum AtlantaRound
{
    OpenRoundOf16, OpenDecider, UpperRoundOf16, UpperQuarter, UpperSemi, UpperDecider,
    LowerRoundOne, LowerRoundTwo, LowerRoundThree, LowerRoundFour, LowerSemi, LowerDecider
}

internal readonly record struct AtlantaBracketSeat(int Match, int Slot);
internal sealed record AtlantaBracketGame(int Id, int Wave, AtlantaRound Round, int BestOf, int OpeningSeed,
    AtlantaBracketSeat? Winner, AtlantaBracketSeat? Loser);

internal sealed class AtlantaBracketPlan
{
    private static readonly int[] OpeningSeeds = { 1, 8, 4, 5, 2, 7, 3, 6 };

    internal static AtlantaBracketPlan Open { get; } = CreateOpen();
    internal static AtlantaBracketPlan Closed { get; } = CreateClosed();

    internal (int Day, int Hour)[] Waves { get; }
    internal AtlantaBracketGame[] Games { get; }

    private AtlantaBracketPlan((int Day, int Hour)[] waves, AtlantaBracketGame[] games)
    {
        Waves = waves;
        Games = games;
    }

    private static AtlantaBracketPlan CreateOpen()
    {
        var games = new List<AtlantaBracketGame>();
        for (var i = 0; i < 8; i++)
            games.Add(new(i, 0, AtlantaRound.OpenRoundOf16, 1, OpeningSeeds[i], new(8 + i / 2, i % 2), null));
        for (var i = 0; i < 4; i++)
            games.Add(new(8 + i, 1, AtlantaRound.OpenDecider, 3, 0, null, null));
        return new(new[] { (7, 18), (8, 18) }, games.ToArray());
    }

    private static AtlantaBracketPlan CreateClosed()
    {
        const int upperQuarter = 8, lowerOne = 12, lowerTwo = 16, upperSemi = 20, lowerThree = 22;
        const int lowerFour = 24, upperDecider = 26, lowerSemi = 27, lowerDecider = 28;
        var games = new List<AtlantaBracketGame>();
        for (var i = 0; i < 8; i++)
            games.Add(new(i, i / 4, AtlantaRound.UpperRoundOf16, 3, OpeningSeeds[i],
                new(upperQuarter + i / 2, i % 2), new(lowerOne + i / 2, i % 2)));
        for (var i = 0; i < 4; i++)
        {
            games.Add(new(upperQuarter + i, 2 + i / 2, AtlantaRound.UpperQuarter, 3, 0,
                new(upperSemi + i / 2, i % 2), new(lowerTwo + (i ^ 1), 1)));
            games.Add(new(lowerOne + i, 2 + i / 2, AtlantaRound.LowerRoundOne, 3, 0, new(lowerTwo + i, 0), null));
            games.Add(new(lowerTwo + i, 4, AtlantaRound.LowerRoundTwo, 3, 0, new(lowerThree + i / 2, i % 2), null));
        }
        for (var i = 0; i < 2; i++)
        {
            games.Add(new(upperSemi + i, 5, AtlantaRound.UpperSemi, 3, 0, new(upperDecider, i), new(lowerFour + (i ^ 1), 1)));
            games.Add(new(lowerThree + i, 5, AtlantaRound.LowerRoundThree, 3, 0, new(lowerFour + i, 0), null));
            games.Add(new(lowerFour + i, 6, AtlantaRound.LowerRoundFour, 3, 0, new(lowerSemi, i), null));
        }
        games.Add(new(upperDecider, 7, AtlantaRound.UpperDecider, 3, 0, null, new(lowerDecider, 1)));
        games.Add(new(lowerSemi, 7, AtlantaRound.LowerSemi, 3, 0, new(lowerDecider, 0), null));
        games.Add(new(lowerDecider, 8, AtlantaRound.LowerDecider, 3, 0, null, null));
        return new(new[] { (10, 11), (10, 14), (10, 17), (10, 20), (11, 14), (11, 17), (11, 20), (12, 17), (12, 20) },
            games.OrderBy(game => game.Id).ToArray());
    }
}
