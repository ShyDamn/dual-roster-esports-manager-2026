using System.Text.Json.Serialization;

namespace DualRoster.Bounty;

internal sealed record BountyEntrant(string TeamId, string Name, int Seed);

internal sealed record BountyFixture(string MatchId, string Team1Id, string Team2Id);

internal sealed record BountyMatch(
    string MatchId,
    string Team1Id,
    string Team2Id,
    int Round,
    bool Completed = false,
    string? WinnerId = null,
    string? LoserId = null);

internal sealed record BountyPayout(string MatchId, string TeamId, long Amount);

internal sealed record BountyTeamState(
    string TeamId,
    string Name,
    int Seed,
    long InitialBounty,
    long EarnedBounty,
    long BankedAmount,
    long BankedInitial,
    long BankedEarned,
    long DeferredEarned,
    bool Crystallized,
    bool Eliminated,
    int Wins)
{
    [JsonIgnore]
    internal long StakedAmount => Eliminated ? 0 :
        Math.Max(0, InitialBounty - BankedInitial + EarnedBounty - BankedEarned - DeferredEarned);
}

internal enum BountyCupPhase
{
    Drafting,
    Ready,
    InProgress,
    Completed
}

internal sealed record BountyCupState(
    string CupId,
    string UserTeamId,
    int Round,
    int EntrantCount,
    long InitialPool,
    long UnclaimedPool,
    BountyCupPhase Phase,
    BountyTeamState[] Teams,
    BountyMatch[] Matches,
    BountyPayout[] Payouts,
    string[] DraftOrder,
    string[] AvailableTargetIds,
    bool UsedPreDrawnFixtures,
    int SeasonYear)
{
    [JsonIgnore]
    internal string? CurrentPickerTeamId => Phase == BountyCupPhase.Drafting && DraftOrder.Length > 0
        ? DraftOrder[0] : null;

    [JsonIgnore]
    internal IReadOnlyList<string> AvailableOpponentIds => AvailableTargetIds;

    [JsonIgnore]
    internal IReadOnlyList<BountyMatch> CurrentRoundMatches => Matches.Where(match => match.Round == Round).ToArray();

    [JsonIgnore]
    internal bool IsCurrentRoundComplete => CurrentRoundMatches.Count > 0 && CurrentRoundMatches.All(match => match.Completed);

    internal BountyTeamState Team(string teamId) => Teams.First(team => team.TeamId == teamId);
}

internal sealed record BountyPickResult(bool Accepted, BountyCupState State, string? Error = null);

internal sealed record BountyResultResult(bool Accepted, BountyCupState State, long RewardToWinner, string? Error = null);

internal static class BountyPolicy
{
    private const long Seed1To4 = 60_000;
    private const long Seed5To8 = 30_000;
    private const long Seed9To12 = 20_000;
    private const long Seed13To16 = 15_000;
    private const long GiftedRoundOneBank = 2_500;

    internal static BountyCupState Create(
        string cupId,
        string userTeamId,
        IReadOnlyCollection<BountyEntrant> entrants,
        IReadOnlyCollection<BountyFixture>? preDrawnFixtures = null,
        int? seasonYear = null)
    {
        if (string.IsNullOrWhiteSpace(cupId)) throw new ArgumentException("A cup ID is required.", nameof(cupId));
        if (string.IsNullOrWhiteSpace(userTeamId)) throw new ArgumentException("A user team ID is required.", nameof(userTeamId));
        ArgumentNullException.ThrowIfNull(entrants);

        var ordered = entrants.OrderBy(entrant => entrant.Seed).ToArray();
        ValidateEntrants(ordered, userTeamId);
        var teams = ordered.Select(entrant => new BountyTeamState(
            entrant.TeamId, entrant.Name, entrant.Seed, InitialBountyForSeed(entrant.Seed, ordered.Length),
            0, 0, 0, 0, 0, false, false, 0)).ToArray();
        var round = 1;
        var initialPool = teams.Sum(team => team.InitialBounty);
        var fixtures = preDrawnFixtures?.ToArray() ?? Array.Empty<BountyFixture>();
        if (fixtures.Length == 0)
        {
            var (draftOrder, targets) = DraftPools(teams);
            return new BountyCupState(cupId, userTeamId, round, ordered.Length, initialPool, 0,
                BountyCupPhase.Drafting, teams, Array.Empty<BountyMatch>(), Array.Empty<BountyPayout>(), draftOrder, targets,
                false, seasonYear ?? DateTime.Now.Year);
        }

        ValidateFixtures(ordered, fixtures);
        var matches = fixtures.Select(fixture => new BountyMatch(
            fixture.MatchId, fixture.Team1Id, fixture.Team2Id, round)).ToArray();
        return new BountyCupState(cupId, userTeamId, round, ordered.Length, initialPool, 0,
            BountyCupPhase.Ready, teams, matches, Array.Empty<BountyPayout>(), Array.Empty<string>(), Array.Empty<string>(),
            true, seasonYear ?? DateTime.Now.Year);
    }

    internal static long InitialBountyForSeed(int seed, int entrantCount)
    {
        if (seed < 1 || entrantCount < 8 || entrantCount > 32 || (entrantCount & (entrantCount - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(seed), "BLAST Bounty cups need a power-of-two field from 8 to 32 teams.");
        if (seed > entrantCount) throw new ArgumentOutOfRangeException(nameof(seed));

        var bandWidth = entrantCount / 8;
        return seed <= bandWidth ? Seed1To4
            : seed <= 2 * bandWidth ? Seed5To8
            : seed <= 3 * bandWidth ? Seed9To12
            : seed <= 4 * bandWidth ? Seed13To16
            : 0;
    }

    internal static BountyPickResult TryChooseOpponent(BountyCupState state, string pickerTeamId, string opponentTeamId)
    {
        if (state.Phase != BountyCupPhase.Drafting)
            return new(false, state, state.UsedPreDrawnFixtures
                ? "This round already has native fixtures; those pairings stay fixed."
                : "The opponent draft is not open.");
        if (state.CurrentPickerTeamId != pickerTeamId)
            return new(false, state, "The current lower-seeded team picks first.");
        if (!state.AvailableTargetIds.Contains(opponentTeamId, StringComparer.Ordinal))
            return new(false, state, "Choose an available team from the upper seed pot.");

        var picked = new BountyMatch(
            MatchId(state.CupId, state.Round, state.Matches.Count(match => match.Round == state.Round) + 1),
            pickerTeamId, opponentTeamId, state.Round);
        var draftOrder = state.DraftOrder.Skip(1).ToArray();
        var targets = state.AvailableTargetIds.Where(id => id != opponentTeamId).ToArray();
        var phase = draftOrder.Length == 0 ? BountyCupPhase.Ready : BountyCupPhase.Drafting;
        var next = state with
        {
            Phase = phase,
            Matches = state.Matches.Append(picked).ToArray(),
            DraftOrder = draftOrder,
            AvailableTargetIds = targets
        };
        return new(true, next);
    }

    internal static BountyResultResult RecordResult(
        BountyCupState state,
        string matchId,
        string winnerTeamId,
        string loserTeamId)
    {
        if (state.Phase is BountyCupPhase.Drafting or BountyCupPhase.Completed)
            return new(false, state, 0, "The cup is not accepting a result right now.");

        var match = state.Matches.FirstOrDefault(item => item.MatchId == matchId && item.Round == state.Round);
        if (match == null) return new(false, state, 0, "The match does not belong to the current cup round.");
        if (match.Completed) return new(false, state, 0, "This native match result was already recorded.");
        if (!PairMatches(match, winnerTeamId, loserTeamId))
            return new(false, state, 0, "The winner and loser must match the native fixture.");

        var winner = state.Team(winnerTeamId);
        var loser = state.Team(loserTeamId);
        var earnedThisMatch = loser.StakedAmount;
        var finalRound = state.Round == RoundCount(state.EntrantCount);
        var winnerWasCrystallized = winner.Crystallized;
        var initialRemaining = Math.Max(0, winner.InitialBounty - winner.BankedInitial);
        var earnedAfter = winner.EarnedBounty + earnedThisMatch;
        var crystallizedAfter = winnerWasCrystallized || earnedThisMatch > 0;
        var bankedInitial = winner.BankedInitial;
        var bankedEarned = winner.BankedEarned;
        var deferredEarned = winner.DeferredEarned;
        long reward;

        if (finalRound)
        {
            reward = winner.StakedAmount + winner.DeferredEarned + earnedThisMatch;
            bankedInitial = winner.InitialBounty;
            bankedEarned = earnedAfter;
            deferredEarned = 0;
        }
        else if (winner.InitialBounty > 0 && state.Round == 1)
        {
            var initialReward = Math.Min(GiftedRoundOneBank, initialRemaining);
            reward = initialReward;
            bankedInitial += initialReward;
            if (earnedThisMatch > 0 && crystallizedAfter)
                deferredEarned += earnedThisMatch - earnedThisMatch / 2;
        }
        else
        {
            var earnedReward = crystallizedAfter ? earnedThisMatch / 2 : 0;
            reward = earnedReward;
            bankedEarned += earnedReward;

            if (winner.InitialBounty > 0 && state.Round == 2 && earnedThisMatch > 0)
            {
                var initialReward = initialRemaining / 2;
                reward += initialReward;
                bankedInitial += initialReward;
            }
        }

        var newWinner = winner with
        {
            EarnedBounty = earnedAfter,
            BankedAmount = winner.BankedAmount + reward,
            BankedInitial = bankedInitial,
            BankedEarned = bankedEarned,
            DeferredEarned = deferredEarned,
            Crystallized = crystallizedAfter,
            Wins = winner.Wins + 1
        };
        var unclaimed = state.UnclaimedPool + loser.DeferredEarned;
        var newLoser = loser with { Eliminated = true, DeferredEarned = 0 };
        var newTeams = state.Teams.Select(team => team.TeamId == winnerTeamId ? newWinner
            : team.TeamId == loserTeamId ? newLoser : team).ToArray();
        var newMatches = state.Matches.Select(item => item.MatchId == matchId
            ? item with { Completed = true, WinnerId = winnerTeamId, LoserId = loserTeamId }
            : item).ToArray();
        var next = state with
        {
            Teams = newTeams,
            Matches = newMatches,
            Payouts = reward > 0
                ? state.Payouts.Append(new BountyPayout(matchId, winnerTeamId, reward)).ToArray()
                : state.Payouts,
            UnclaimedPool = unclaimed,
            Phase = BountyCupPhase.InProgress
        };

        if (next.IsCurrentRoundComplete)
            next = AdvanceRound(next);

        return new(true, next, reward);
    }

    internal static long AccountedPoolValue(BountyCupState state) =>
        state.UnclaimedPool + state.Teams.Sum(team => team.BankedAmount + team.StakedAmount + team.DeferredEarned);

    internal static int RoundCount(int entrantCount)
    {
        var rounds = 0;
        while ((1 << rounds) < entrantCount) rounds++;
        return rounds;
    }

    internal static string MatchId(string cupId, int round, int matchNumber) =>
        $"{cupId}-r{round}-m{matchNumber}";

    private static BountyCupState AdvanceRound(BountyCupState state)
    {
        var survivors = state.Teams.Where(team => !team.Eliminated).OrderBy(team => team.Seed).ToArray();
        if (survivors.Length == 1)
            return state with { Phase = BountyCupPhase.Completed, DraftOrder = Array.Empty<string>(), AvailableTargetIds = Array.Empty<string>() };

        var (draftOrder, targets) = DraftPools(survivors);
        return state with
        {
            Round = state.Round + 1,
            Phase = BountyCupPhase.Drafting,
            DraftOrder = draftOrder,
            AvailableTargetIds = targets
        };
    }

    private static (string[] DraftOrder, string[] Targets) DraftPools(IReadOnlyCollection<BountyTeamState> survivingTeams)
    {
        var ordered = survivingTeams.OrderBy(team => team.Seed).ToArray();
        var half = ordered.Length / 2;
        var targets = ordered.Take(half).Select(team => team.TeamId).ToArray();
        var pickers = ordered.Skip(half).Select(team => team.TeamId).ToArray();
        return (pickers, targets);
    }

    private static bool PairMatches(BountyMatch match, string winnerId, string loserId) =>
        (match.Team1Id == winnerId && match.Team2Id == loserId) ||
        (match.Team1Id == loserId && match.Team2Id == winnerId);

    private static void ValidateEntrants(BountyEntrant[] entrants, string userTeamId)
    {
        if (entrants.Length < 8 || entrants.Length > 32 || (entrants.Length & (entrants.Length - 1)) != 0)
            throw new ArgumentException("The in-mod Bounty Cup needs 8, 16, or 32 teams.", nameof(entrants));
        if (entrants.Any(entrant => string.IsNullOrWhiteSpace(entrant.TeamId) || string.IsNullOrWhiteSpace(entrant.Name)))
            throw new ArgumentException("Every Bounty entrant needs a native team ID and display name.", nameof(entrants));
        if (entrants.Select(entrant => entrant.TeamId).Distinct(StringComparer.Ordinal).Count() != entrants.Length)
            throw new ArgumentException("A native team can enter this cup only once.", nameof(entrants));
        if (entrants.Select(entrant => entrant.Seed).Distinct().Count() != entrants.Length ||
            !entrants.Select(entrant => entrant.Seed).OrderBy(seed => seed).SequenceEqual(Enumerable.Range(1, entrants.Length)))
            throw new ArgumentException("Bounty seeds must be unique and continuous from 1.", nameof(entrants));
        if (!entrants.Any(entrant => entrant.TeamId == userTeamId))
            throw new ArgumentException("The user's native team must be included in the cup.", nameof(entrants));
    }

    private static void ValidateFixtures(BountyEntrant[] entrants, BountyFixture[] fixtures)
    {
        var entrantIds = entrants.Select(entrant => entrant.TeamId).ToHashSet(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var matchIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var fixture in fixtures)
        {
            if (string.IsNullOrWhiteSpace(fixture.MatchId) || !matchIds.Add(fixture.MatchId))
                throw new ArgumentException("Pre-drawn native fixtures need unique match IDs.", nameof(fixtures));
            if (fixture.Team1Id == fixture.Team2Id || !entrantIds.Contains(fixture.Team1Id) || !entrantIds.Contains(fixture.Team2Id) ||
                !used.Add(fixture.Team1Id) || !used.Add(fixture.Team2Id))
                throw new ArgumentException("Pre-drawn fixtures must use every cup entrant exactly once.", nameof(fixtures));
        }
        if (fixtures.Length * 2 != entrants.Length)
            throw new ArgumentException("All pre-drawn fixtures must be present before the draft can be skipped.", nameof(fixtures));
    }
}
