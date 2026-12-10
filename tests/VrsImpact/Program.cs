using DualRoster.RegionalVrs;

var upset = HeadToHeadVrs.WinnerDelta(1300, 1950, 1);
var expected = HeadToHeadVrs.WinnerDelta(1950, 1300, 1);
var even = HeadToHeadVrs.WinnerDelta(1500, 1500, 1);

Check(upset is >= 34 and <= 48, "A clear underdog gets a substantial, bounded gain.");
Check(expected is > 0 and < 3 && even is > 12 and < 18, "Expected and evenly matched results have different weights.");
Check(HeadToHeadVrs.WinnerDelta(1300, 1950, .4) < upset, "Native match weight reduces the impact of a low-information result.");
Check(HeadToHeadVrs.WinnerDelta(1300, 1950, 0) == 0, "Zero-weight results do not change either rating.");
Check(HeadToHeadVrs.WinnerDelta(1300, 1950, double.NaN) == 0, "Invalid match weights cannot corrupt ratings.");
Check(HeadToHeadVrs.WinnerDelta(1, 1e30, 1e30) <= 48, "Extreme input cannot produce an unbounded jump.");
Check(upset > HeadToHeadVrs.WinnerDelta(1300, 1550, 1), "A higher-rated opponent is worth more.");
double winner = 1300, loser = 1950;
HeadToHeadVrs.Apply(ref winner, ref loser, 1);
Check(Math.Abs(winner - 1300 - upset) < 1e-8 && Math.Abs(1950 - loser - upset) < 1e-8,
    "The preview and rating update use the same balanced adjustment.");

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine($"PASS {message}");
}
