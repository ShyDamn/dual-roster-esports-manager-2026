namespace DualRoster.QuickMatchOvertime;

internal sealed record OvertimeRounds(bool[] Rounds, int FinalPeriodA, int FinalPeriodB)
{
    internal const int RegulationRounds = 24;
    internal const int FirstOvertimeRound = RegulationRounds + 1;

    private const int RoundsToWin = 4;
    private const int RoundsPerPeriod = 6;
    private const int AttemptLimit = 32;
    private const int PeriodLimit = 32;

    internal static OvertimeRounds? TryPlay(bool winnerIsA, Func<int, int, int, bool> drawRound)
    {
        // The series engine has already selected each map winner. Sample complete
        // overtime sequences subject to that result without forcing any one round.
        for (var attempt = 0; attempt < AttemptLimit; attempt++)
        {
            var result = Play(drawRound);
            if (result != null && (result.FinalPeriodA > result.FinalPeriodB) == winnerIsA)
                return result;
        }
        return null;
    }

    private static OvertimeRounds? Play(Func<int, int, int, bool> drawRound)
    {
        List<bool> rounds = new(RoundsPerPeriod);
        for (var period = 0; period < PeriodLimit; period++)
        {
            var scoreA = 0;
            var scoreB = 0;
            for (var played = 0; played < RoundsPerPeriod; played++)
            {
                var aWon = drawRound(FirstOvertimeRound + rounds.Count, scoreA, scoreB);
                rounds.Add(aWon);
                if (aWon) scoreA++;
                else scoreB++;

                if (scoreA == RoundsToWin || scoreB == RoundsToWin)
                    return new OvertimeRounds(rounds.ToArray(), scoreA, scoreB);
            }
        }
        return null;
    }
}
