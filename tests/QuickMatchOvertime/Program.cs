using DualRoster.QuickMatchOvertime;

const string tied = "ABAABB";
AssertScore("ABAAA", true, 16, 13);
AssertScore(tied + "AABABA", true, 19, 17);
AssertScore(tied + tied + tied + tied + "ABAAA", true, 28, 25);
AssertScore(tied + "BBABB", false, 16, 19);
AssertScore("BBBB" + "AAAA", true, 16, 12);

var attempts = 0;
if (OvertimeRounds.TryPlay(true, (_, _, _) => { attempts++; return false; }) is not null || attempts == 0)
    throw new InvalidOperationException("A sequence that never produces the preselected winner must be rejected.");
Console.WriteLine("Six quick-match MR3 conditions passed.");

static void AssertScore(string sequence, bool winnerIsA, int scoreA, int scoreB)
{
    var index = 0;
    var plan = OvertimeRounds.TryPlay(winnerIsA, (_, _, _) => sequence[index++] == 'A');
    if (plan is null || index != sequence.Length ||
        plan.Rounds.Count(winner => winner) + 12 != scoreA || plan.Rounds.Count(winner => !winner) + 12 != scoreB)
        throw new InvalidOperationException($"Incorrect MR3 result for {scoreA}:{scoreB} from {sequence}.");
}
