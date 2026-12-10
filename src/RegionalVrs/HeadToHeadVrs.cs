namespace DualRoster.RegionalVrs;

/// <summary>Fixed-deviation Glicko calculation for a completed ranked series.</summary>
internal static class HeadToHeadVrs
{
    private const double RatingDeviation = 75;
    private const double UpsetGapStarts = 150;
    private const double UpsetGapForFullWeight = 750;
    private const double ExtraUpsetWeight = .25;
    private const double MaximumSeriesDelta = 48;
    private static readonly double Q = Math.Log(10) / 400;
    private static readonly double G = 1 / Math.Sqrt(1 + 3 * Math.Pow(Q * RatingDeviation / Math.PI, 2));

    internal static double WinnerDelta(double winner, double loser, double information)
    {
        if (!double.IsFinite(winner) || !double.IsFinite(loser) || !double.IsFinite(information) || information <= 0)
            return 0;
        var gap = loser - winner;
        var expected = 1 / (1 + Math.Exp(Math.Clamp(Q * G * gap, -60, 60)));
        var upset = Math.Clamp((gap - UpsetGapStarts) / (UpsetGapForFullWeight - UpsetGapStarts), 0, 1);
        var weight = Math.Min(information, 1.5) * (1 + ExtraUpsetWeight * upset);
        var precision = 1 / Math.Pow(RatingDeviation, 2) + Math.Pow(Q * G * weight, 2) * expected * (1 - expected);
        return Math.Min(MaximumSeriesDelta, Q * G * weight * (1 - expected) / precision);
    }

    internal static void Apply(ref double winner, ref double loser, double information)
    {
        var delta = WinnerDelta(winner, loser, information);
        winner += delta;
        loser -= delta;
    }
}
