using DualRoster.Bounty;

var checks = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("FAIL " + label);
    Console.WriteLine("PASS " + label);
    checks++;
}

var entrants = Enumerable.Range(1, 8)
    .Select(seed => new BountyEntrant($"team-{seed}", $"Team {seed}", seed))
    .ToArray();
var state = BountyPolicy.Create("cup-1", "team-5", entrants);
Check(state.Teams.OrderBy(x => x.Seed).Select(x => x.InitialBounty).SequenceEqual(
        new long[] { 60_000, 30_000, 20_000, 15_000, 0, 0, 0, 0 }),
    "2026 seed bands scale cleanly to an eight-team cup");
Check(state.CurrentPickerTeamId == "team-5" && state.AvailableOpponentIds.SequenceEqual(
        new[] { "team-1", "team-2", "team-3", "team-4" }),
    "the best seed in Pot 2 picks first from every remaining Pot 1 team");

var rejected = BountyPolicy.TryChooseOpponent(state, "team-6", "team-1");
Check(!rejected.Accepted && ReferenceEquals(rejected.State, state),
    "a later seed cannot pick before the current lower-seed picker");
var firstPick = BountyPolicy.TryChooseOpponent(state, "team-5", "team-1");
Check(firstPick.Accepted && firstPick.State.CurrentPickerTeamId == "team-6" &&
        !firstPick.State.AvailableOpponentIds.Contains("team-1"),
    "a legal pick is saved and removes that opponent from the remaining pool");

state = firstPick.State;
foreach (var (picker, opponent) in new[]
{
    ("team-6", "team-2"), ("team-7", "team-3"), ("team-8", "team-4")
})
{
    var pick = BountyPolicy.TryChooseOpponent(state, picker, opponent);
    Check(pick.Accepted, $"seeded opponent pick {picker} to {opponent} is accepted");
    state = pick.State;
}
Check(state.Phase == BountyCupPhase.Ready && state.CurrentRoundMatches.Count == 4 &&
        state.CurrentRoundMatches[0].Team1Id == "team-5" && state.CurrentRoundMatches[0].Team2Id == "team-1",
    "the draft creates fixed native-match pairings without changing the chosen order");

var firstMatch = state.CurrentRoundMatches[0];
var firstWin = BountyPolicy.RecordResult(state, firstMatch.MatchId, "team-5", "team-1");
Check(firstWin.Accepted && firstWin.RewardToWinner == 30_000 &&
        firstWin.State.Team("team-5").EarnedBounty == 60_000 &&
        firstWin.State.Team("team-5").BankedAmount == 30_000 &&
        firstWin.State.Team("team-5").StakedAmount == 30_000 &&
        BountyPolicy.AccountedPoolValue(firstWin.State) == firstWin.State.InitialPool,
    "a lower seed earns half of a gifted opponent's bounty and carries the other half");
var duplicate = BountyPolicy.RecordResult(firstWin.State, firstMatch.MatchId, "team-5", "team-1");
Check(!duplicate.Accepted && duplicate.State.Team("team-5").BankedAmount == 30_000,
    "replayed native match results cannot award the same bounty twice");

state = firstWin.State;
foreach (var match in state.CurrentRoundMatches.Skip(1).ToArray())
{
    var winner = match.Team1Id;
    var loser = match.Team2Id;
    var result = BountyPolicy.RecordResult(state, match.MatchId, winner, loser);
    Check(result.Accepted, $"round-one native result for {winner} is recorded");
    state = result.State;
}
Check(state.Round == 2 && state.CurrentPickerTeamId == "team-7" &&
        state.AvailableOpponentIds.SequenceEqual(new[] { "team-5", "team-6" }),
    "round-two choice is rebuilt from the original seeds of the surviving teams");

var secondPick = BountyPolicy.TryChooseOpponent(state, "team-7", "team-5");
Check(secondPick.Accepted, "the lower-seeded survivor may choose the stronger survivor");
var secondMatchPick = BountyPolicy.TryChooseOpponent(secondPick.State, "team-8", "team-6");
Check(secondMatchPick.Accepted, "the last lower seed in a later round receives its legal pick");
state = secondMatchPick.State;
var secondRoundMatch = state.CurrentRoundMatches[0];
var beforeLoss = state.Team("team-7").BankedAmount;
var upset = BountyPolicy.RecordResult(state, secondRoundMatch.MatchId, "team-5", "team-7");
Check(upset.Accepted && upset.State.Team("team-7").Eliminated &&
        upset.State.Team("team-7").BankedAmount == beforeLoss,
    "an eliminated team keeps the amount banked before it loses");
Check(BountyPolicy.AccountedPoolValue(upset.State) == upset.State.InitialPool,
    "banked prize, surviving stakes and forfeited deferred value still equal the cup pool");

var lastSecondRoundMatch = upset.State.CurrentRoundMatches.Single(match => match.Team1Id == "team-8");
var secondRoundWin = BountyPolicy.RecordResult(upset.State, lastSecondRoundMatch.MatchId, "team-8", "team-6");
Check(secondRoundWin.Accepted && secondRoundWin.State.Round == 3 &&
        BountyPolicy.AccountedPoolValue(secondRoundWin.State) == secondRoundWin.State.InitialPool,
    "two-round earned and banked amounts advance without creating prize value");

var finalPick = BountyPolicy.TryChooseOpponent(secondRoundWin.State, "team-8", "team-5");
Check(finalPick.Accepted, "the finalist with the worse original seed drafts the final opponent");
var finalMatch = finalPick.State.CurrentRoundMatches.Single();
var finalWin = BountyPolicy.RecordResult(finalPick.State, finalMatch.MatchId, "team-5", "team-8");
Check(finalWin.Accepted && finalWin.State.Phase == BountyCupPhase.Completed &&
        finalWin.State.Team("team-5").StakedAmount == 0 &&
        finalWin.State.Team("team-5").DeferredEarned == 0 &&
        finalWin.State.Teams.Sum(team => team.BankedAmount) + finalWin.State.UnclaimedPool == finalWin.State.InitialPool,
    "the final winner banks its remaining stake and the full cup pool is accounted for");

var fixedFixtures = new[]
{
    new BountyFixture("game-1", "team-1", "team-2"),
    new BountyFixture("game-2", "team-3", "team-4"),
    new BountyFixture("game-3", "team-5", "team-6"),
    new BountyFixture("game-4", "team-7", "team-8")
};
var preDrawn = BountyPolicy.Create("cup-pre-drawn", "team-5", entrants, fixedFixtures);
var preDrawPick = BountyPolicy.TryChooseOpponent(preDrawn, "team-5", "team-1");
Check(preDrawn.UsedPreDrawnFixtures && preDrawn.Phase == BountyCupPhase.Ready &&
        !preDrawPick.Accepted && preDrawPick.State.CurrentRoundMatches.Single(x => x.MatchId == "game-3").Team2Id == "team-6",
    "a pre-drawn fixture is retained and reported instead of being silently rewritten");

Console.WriteLine($"{checks} BLAST Bounty policy checks passed.");
