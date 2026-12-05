using System.Security.Cryptography;
using System.Text;
using DualRoster.Identity;
using DualRoster.MapRotation;
using DualRoster.Shared;
using DualRoster.SponsorObligations;
using HarmonyLib;

namespace DualRoster.Bounty;

internal sealed record BountyCupStartResult(bool Success, BountyCupState? State, string? Message);

internal static class BountyCupNative
{
    internal const string MatchIdPrefix = "drb-";

    internal static BountyCupStartResult StartForUser(DataTeam? userTeam, DateTime date)
    {
        if (userTeam == null || userTeam.IsDisbanded || (userTeam.MainSquad?.Count ?? 0) < 5)
            return new(false, null, UiText.T("Нужен активный основной состав из пяти игроков.",
                "An active main roster of five players is required."));
        if (!BountyCupStore.IsAvailable())
            return new(false, null, UiText.T("Не удалось открыть файл кубков этого сохранения.",
                "The Bounty Cup file for this save could not be opened."));
        if (BountyCupStore.TryGet(date.Year, out var existing) && existing != null)
            return new(true, existing, UiText.T($"Кубок {date.Year} уже зарегистрирован. Повторный старт в этом году недоступен.",
                $"The {date.Year} cup is already registered. It cannot be restarted this year."));
        if (BountyCupStore.TryGetUnfinished(out var unfinished) && unfinished != null)
            return new(true, unfinished, UiText.T($"Сначала заверши кубок {unfinished.SeasonYear}; новый кубок откроется после финала.",
                $"Finish the {unfinished.SeasonYear} cup before entering a new one."));
        if (DataTournaments.TryGetTeamActiveTournament(userTeam.Id, out var active))
            return new(false, null, UiText.T($"Сначала заверши турнир «{active.Name}».",
                $"Finish {active.Name} before entering the cup."));
        var opponents = AvailableTeams(userTeam)
            .Select(team => (Team: team, Rank: DataTeams.GetFullSquadERSPlace(team)))
            .OrderBy(item => item.Rank)
            .ThenBy(item => item.Team.Id, StringComparer.Ordinal)
            .Take(7)
            .Select(item => item.Team)
            .ToArray();
        if (opponents.Length != 7)
            return new(false, null, UiText.T("Для кубка нужны ещё семь свободных клубов с активным составом.",
                "The cup needs seven more available clubs with active rosters."));

        var entrants = new List<BountyEntrant>(8);
        for (var i = 0; i < 4; i++) entrants.Add(Entrant(opponents[i], i + 1));
        entrants.Add(Entrant(userTeam, 5));
        for (var i = 4; i < 7; i++) entrants.Add(Entrant(opponents[i], i + 2));

        var cupId = CreateCupId(SlotController.CurrentSlot ?? "", date.Year);
        var state = BountyPolicy.Create(cupId, userTeam.Id, entrants, seasonYear: date.Year);
        if (!BountyCupStore.TrySave(state))
            return new(false, null, UiText.T("Не удалось сохранить регистрацию кубка.",
                "The cup entry could not be saved."));
        return new(true, state, UiText.T(
            "Вы вошли как посев №5 Wildcard. Это даёт первый выбор соперника из верхней корзины.",
            "Your team enters as the #5 Wildcard, which gives it the first pick from the top pot."));
    }

    internal static BountyCupState? Current(int year)
    {
        if (!BountyCupStore.IsAvailable()) return null;
        if (BountyCupStore.TryGet(year, out var state) && state != null)
        {
            Recover(state);
            return BountyCupStore.TryGet(year, out state) ? state : null;
        }
        if (!BountyCupStore.TryGetUnfinished(out state) || state == null) return null;
        Recover(state);
        return BountyCupStore.TryGet(state.SeasonYear, out state) ? state : null;
    }

    internal static BountyPickResult ChooseForUser(string opponentTeamId, int year)
    {
        var state = Current(year);
        if (state == null) return new(false, EmptyState(), UiText.T("В этом году кубок ещё не зарегистрирован.",
            "This year's cup has not been registered."));
        var main = GlobalValues.DataTeam;
        if (main == null || main.Id != state.UserTeamId || state.CurrentPickerTeamId != main.Id)
            return new(false, state, UiText.T("Сейчас выбирает другая команда.", "Another team is picking now."));

        var chosen = BountyPolicy.TryChooseOpponent(state, main.Id, opponentTeamId);
        if (!chosen.Accepted) return chosen;
        if (!BountyCupStore.TrySave(chosen.State))
            return new(false, state, UiText.T("Выбор не удалось сохранить.", "The pick could not be saved."));
        var completed = CompleteComputerPicks(chosen.State);
        if (completed.Phase == BountyCupPhase.Ready && !ScheduleRound(completed))
            Plugin.Logger.LogWarning($"BLAST Bounty round {completed.Round} could not schedule all native matches yet.");
        return new(true, Current(year) ?? completed);
    }

    internal static bool ScheduleRound(BountyCupState state)
    {
        if (state.Phase is not (BountyCupPhase.Ready or BountyCupPhase.InProgress)) return false;
        var success = true;
        var firstAvailableDate = FirstAvailableCupDate(state);
        foreach (var pairing in state.CurrentRoundMatches)
        {
            if (pairing.Completed) continue;
            if (MatchStorage.Get(pairing.MatchId) is { } existing)
            {
                if (!PairMatches(existing, pairing))
                {
                    Plugin.Logger.LogWarning($"BLAST Bounty kept an existing native fixture with mismatched teams: {pairing.MatchId}");
                    success = false;
                }
                continue;
            }

            var first = DataTeams.Get(pairing.Team1Id);
            var second = DataTeams.Get(pairing.Team2Id);
            if (first == null || second == null || !TryFindMatchDate(first, second, firstAvailableDate, out var date))
            {
                success = false;
                continue;
            }

            try
            {
                var series = state.Round == BountyPolicy.RoundCount(state.EntrantCount)
                    ? SeriesType.Bo5 : SeriesType.Bo3;
                var match = new DataMatch(first, second, null, TypeMatch.TRAINING, series,
                    new Il2CppSystem.DateTime(date.Ticks)) { Id = pairing.MatchId };
                MatchStorage.Add(match);
            }
            catch (Exception exception)
            {
                Plugin.Logger.LogWarning($"BLAST Bounty native match {pairing.MatchId} was not scheduled: {exception.Message}");
                success = false;
            }
        }
        return success;
    }

    internal static void Recover(BountyCupState state)
    {
        RecoverBookedMatches(state);
        if (!BountyCupStore.TryGet(state.SeasonYear, out var current) || current == null) return;
        current = CompleteComputerPicks(current);
        if (current.Phase is BountyCupPhase.Ready or BountyCupPhase.InProgress) ScheduleRound(current);
    }

    // Historic saves may own actual native matches. Finish and pay for those only.
    internal static void RecoverBookedMatches(BountyCupState state)
    {
        foreach (var pairing in state.CurrentRoundMatches.ToArray())
        {
            if (!BountyCupStore.TryGetForMatch(pairing.MatchId, out var latest) || latest?.Phase == BountyCupPhase.Drafting) continue;
            var match = MatchStorage.Get(pairing.MatchId);
            if (match is { IsMatchOver: true }) BountyRuntime.ProcessNativeResult(match);
            else BountyRuntime.TrySimulateDueAiMatch(match);
        }

        if (!BountyCupStore.TryGet(state.SeasonYear, out var current) || current == null) return;
        PostBankedWinnings(current);
    }

    internal static BountyCupState CompleteComputerPicks(BountyCupState state)
    {
        while (state.Phase == BountyCupPhase.Drafting && state.CurrentPickerTeamId != state.UserTeamId)
        {
            var targetId = state.AvailableOpponentIds
                .OrderByDescending(id => state.Team(id).StakedAmount)
                .ThenBy(id => state.Team(id).Seed)
                .FirstOrDefault();
            if (targetId == null) break;
            var picked = BountyPolicy.TryChooseOpponent(state, state.CurrentPickerTeamId!, targetId);
            if (!picked.Accepted || !BountyCupStore.TrySave(picked.State)) break;
            state = picked.State;
        }
        return state;
    }

    internal static void PostBankedWinnings(BountyCupState state)
    {
        var main = GlobalValues.DataTeam;
        var ledger = DataFinances.Club;
        if (main == null || ledger == null || main.Id != state.UserTeamId) return;
        foreach (var payout in state.Payouts.Where(item => item.TeamId == main.Id && item.Amount > 0))
        {
            if (payout.Amount > int.MaxValue) continue;
            var marker = PaymentMarker(state.CupId, payout.MatchId);
            var transactions = ledger.Transactions;
            long? receiptAmount = null;
            if (transactions != null)
                for (var index = 0; index < transactions.Count; index++)
                {
                    var transaction = transactions[index];
                    if (transaction?.Description?.Contains(marker, StringComparison.Ordinal) != true) continue;
                    receiptAmount = transaction.Amount;
                    break;
                }
            if (receiptAmount.HasValue)
            {
                if (receiptAmount.Value != payout.Amount)
                    Plugin.Logger.LogWarning($"BLAST Bounty receipt amount mismatch for {payout.MatchId}; no second payment was posted.");
                continue;
            }

            try
            {
                var description = $"{marker} · BLAST Bounty Cup bank · {state.SeasonYear}";
                FinancesEventEngine.Instance?.FinanceOperation((int)payout.Amount,
                    FinanceType.YEAR_ORGANIZATION_BONUS, description, ledger);
                var confirmed = false;
                transactions = ledger.Transactions;
                if (transactions != null)
                    for (var index = 0; index < transactions.Count; index++)
                    {
                        var transaction = transactions[index];
                        if (transaction?.Description?.Contains(marker, StringComparison.Ordinal) == true &&
                            transaction.Amount == payout.Amount)
                        {
                            confirmed = true;
                            break;
                        }
                    }
                if (!confirmed)
                    Plugin.Logger.LogWarning($"BLAST Bounty bank was not confirmed in the native wallet for {payout.MatchId}.");
            }
            catch (Exception exception)
            {
                Plugin.Logger.LogWarning($"BLAST Bounty bank failed for {payout.MatchId}; it will retry from the native receipt: {exception.Message}");
            }
        }
    }

    private static IEnumerable<DataTeam> AvailableTeams(DataTeam userTeam)
    {
        var teams = DataTeams.List;
        if (teams == null) yield break;
        var teamCount = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        for (var index = 0; index < teamCount; index++)
        {
            var team = teams[index];
            if (team == null || string.IsNullOrEmpty(team.Id) || team.Id == userTeam.Id ||
                team.IsAcademy || team.IsDisbanded || (team.MainSquad?.Count ?? 0) < 5 ||
                DataTournaments.IsTeamActiveInAnyTournament(team.Id)) continue;
            var rank = DataTeams.GetFullSquadERSPlace(team);
            if (rank > 0) yield return team;
        }
    }

    private static BountyEntrant Entrant(DataTeam team, int seed) => new(
        team.Id, IdentityAliasRuntime.TeamDisplayName(team, team.Id), seed);

    internal static bool HasScheduledMatch(DataTeam team, DateTime date)
    {
        if (team == null || string.IsNullOrEmpty(team.Id)) return false;
        var matches = MatchStorage.GetByDateRange(new Il2CppSystem.DateTime(date.Date.Ticks),
            new Il2CppSystem.DateTime(date.Date.AddDays(1).Ticks), null);
        if (matches == null) return false;
        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index];
            if (match == null || match.IsMatchOver || string.IsNullOrEmpty(match.Id) ||
                !match.Id.StartsWith(MatchIdPrefix, StringComparison.Ordinal) ||
                (match.Team1Id != team.Id && match.Team2Id != team.Id) ||
                !BountyCupStore.TryGetForMatch(match.Id, out var cup) || cup == null) continue;
            if (cup.Matches.Any(pairing => pairing.MatchId == match.Id && !pairing.Completed)) return true;
        }
        return false;
    }

    private static DateTime FirstAvailableCupDate(BountyCupState state)
    {
        var first = new DateTime(GlobalValues.CurrentDate.Ticks).Date.AddDays(1);
        foreach (var prior in state.Matches.Where(match => match.Round < state.Round))
        {
            var native = MatchStorage.Get(prior.MatchId);
            if (native == null) continue;
            var afterPriorFixture = new DateTime(native.Date.Ticks).Date.AddDays(1);
            if (afterPriorFixture > first) first = afterPriorFixture;
        }
        return first;
    }

    private static bool TryFindMatchDate(DataTeam first, DataTeam second, DateTime firstPossibleDate, out DateTime date)
    {
        for (var offset = 0; offset <= 120; offset++)
        {
            var candidate = firstPossibleDate.AddDays(offset);
            var matches = MatchStorage.GetByDateRange(new Il2CppSystem.DateTime(candidate.Ticks),
                new Il2CppSystem.DateTime(candidate.AddDays(1).Ticks), null);
            if (HasConflictingNativeMatch(matches, first.Id, second.Id) ||
                SponsorObligationsService.HasRosterCommitment(first, candidate) ||
                SponsorObligationsService.HasRosterCommitment(second, candidate) ||
                MapRotationService.IsCampScheduled(first, candidate) ||
                MapRotationService.IsCampScheduled(second, candidate)) continue;

            date = candidate;
            return true;
        }
        date = default;
        return false;
    }

    private static bool HasConflictingNativeMatch(
        Il2CppSystem.Collections.Generic.List<DataMatch>? matches, string firstTeamId, string secondTeamId)
    {
        if (matches == null) return false;
        for (var index = 0; index < matches.Count; index++)
        {
            var match = matches[index];
            if (match == null || match.IsMatchOver) continue;
            if (match.Team1Id == firstTeamId || match.Team2Id == firstTeamId ||
                match.Team1Id == secondTeamId || match.Team2Id == secondTeamId) return true;
        }
        return false;
    }

    private static bool PairMatches(DataMatch native, BountyMatch pairing) =>
        (native.Team1Id == pairing.Team1Id && native.Team2Id == pairing.Team2Id) ||
        (native.Team1Id == pairing.Team2Id && native.Team2Id == pairing.Team1Id);

    private static string CreateCupId(string slot, int year) => MatchIdPrefix + ShortHash($"{slot}:{year}");

    private static string PaymentMarker(string cupId, string matchId) => "[DRB-" + ShortHash($"{cupId}:{matchId}") + "]";

    private static string ShortHash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16];

    private static BountyCupState EmptyState() => new("", "", 1, 8, 0, 0, BountyCupPhase.Completed,
        Array.Empty<BountyTeamState>(), Array.Empty<BountyMatch>(), Array.Empty<BountyPayout>(),
        Array.Empty<string>(), Array.Empty<string>(), false, 1900);
}

internal static class BountyRuntime
{
    internal static BountyCupStartResult StartForUser(DataTeam? team, DateTime date) =>
        BountyCupNative.StartForUser(team, date);

    internal static BountyPickResult ChooseForUser(string opponentTeamId, int year) =>
        BountyCupNative.ChooseForUser(opponentTeamId, year);

    internal static BountyCupState? Current(int year) => BountyCupNative.Current(year);

    internal static bool HasScheduledMatch(DataTeam team, DateTime date) =>
        BountyCupNative.HasScheduledMatch(team, date);

    internal static bool CopyNativeSeriesResult(DataMatch? match, SeriesResult? result)
    {
        if (match == null || result == null || string.IsNullOrEmpty(match.Id) ||
            !match.Id.StartsWith(BountyCupNative.MatchIdPrefix, StringComparison.Ordinal) ||
            !BountyCupStore.TryGetForMatch(match.Id, out var cup) || cup == null ||
            !cup.Matches.Any(item => item.MatchId == match.Id && !item.Completed) ||
            !IsValidSeriesResult(match, result)) return false;

        match.Team1Score = result.Team1Score;
        match.Team2Score = result.Team2Score;
        return true;
    }

    internal static bool TrySimulateDueAiMatch(DataMatch? match)
    {
        if (match == null || match.IsMatchOver || !string.IsNullOrEmpty(match.TournamentId) ||
            string.IsNullOrEmpty(match.Id) || !match.Id.StartsWith(BountyCupNative.MatchIdPrefix, StringComparison.Ordinal) ||
            (match.Team1Id == GlobalValues.DataTeam?.Id || match.Team2Id == GlobalValues.DataTeam?.Id) ||
            new DateTime(match.Date.Ticks).Date > new DateTime(GlobalValues.CurrentDate.Ticks).Date ||
            !BountyCupStore.TryGetForMatch(match.Id, out var cup) || cup == null ||
            !cup.Matches.Any(item => item.MatchId == match.Id && !item.Completed)) return false;

        try
        {
            var engine = MatchesEngine.Instance;
            if (engine == null) return false;
            engine.ProccesAIMatch(match, false);
            ProcessNativeResult(match);
            return true;
        }
        catch (Exception exception)
        {
            Plugin.Logger.LogWarning($"BLAST Bounty AI fixture {match.Id} did not simulate: {exception.Message}");
            return false;
        }
    }

    internal static void ProcessNativeResult(DataMatch? match)
    {
        if (match == null || !match.IsMatchOver || string.IsNullOrEmpty(match.Id) ||
            !match.Id.StartsWith(BountyCupNative.MatchIdPrefix, StringComparison.Ordinal) ||
            match.Team1Score == match.Team2Score ||
            !BountyCupStore.TryGetForMatch(match.Id, out var state) || state == null) return;

        if (!state.Matches.Any(item => item.MatchId == match.Id && item.Round == state.Round && !item.Completed))
        {
            BountyCupNative.PostBankedWinnings(state);
            return;
        }

        var winnerId = match.Team1Score > match.Team2Score ? match.Team1Id : match.Team2Id;
        var loserId = match.Team1Score > match.Team2Score ? match.Team2Id : match.Team1Id;
        var settled = BountyPolicy.RecordResult(state, match.Id, winnerId, loserId);
        if (!settled.Accepted) return;
        if (!BountyCupStore.TrySave(settled.State))
        {
            Plugin.Logger.LogWarning($"BLAST Bounty result for {match.Id} was not saved; no prize was posted.");
            return;
        }

        BountyCupNative.PostBankedWinnings(settled.State);
    }

    private static bool IsValidSeriesResult(DataMatch match, SeriesResult result)
    {
        var winsNeeded = match.SeriesType == SeriesType.Bo5 ? 3 : 2;
        var winnerScore = Math.Max(result.Team1Score, result.Team2Score);
        var loserScore = Math.Min(result.Team1Score, result.Team2Score);
        return winnerScore == winsNeeded && loserScore < winsNeeded && loserScore >= 0;
    }
}

[HarmonyPatch]
internal static class BountyEndMatchSeriesPatch
{
    private static System.Reflection.MethodBase TargetMethod() =>
        AccessTools.Method(typeof(MatchesEngine), nameof(MatchesEngine.EndMatch),
            new[] { typeof(DataMatch), typeof(SeriesResult), typeof(bool) })!;

    private static void Prefix(DataMatch __0, SeriesResult? __1) =>
        BountyRuntime.CopyNativeSeriesResult(__0, __1);

    private static void Postfix(DataMatch __0) => BountyRuntime.ProcessNativeResult(__0);
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.RecordMatchResults))]
internal static class BountyRecordedMatchPatch
{
    private static void Postfix(DataMatch __0) => BountyRuntime.ProcessNativeResult(__0);
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ProccesAIMatch))]
internal static class BountySingleAiMatchPatch
{
    private static void Postfix(DataMatch __0) => BountyRuntime.ProcessNativeResult(__0);
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.CloseWatchedMatch))]
internal static class BountyWatchedMatchPatch
{
    private static void Postfix(DataMatch __0) => BountyRuntime.ProcessNativeResult(__0);
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.EndMatchByTechicalIssue))]
internal static class BountyTechnicalMatchPatch
{
    private static void Postfix(DataMatch __0) => BountyRuntime.ProcessNativeResult(__0);
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ProcessAIMatches))]
internal static class BountyBatchAiMatchPatch
{
    private static void Postfix(Il2CppSystem.Collections.Generic.List<DataMatch> __0)
    {
        if (__0 == null) return;
        for (var index = 0; index < __0.Count; index++)
        {
            var match = __0[index];
            if (!BountyRuntime.TrySimulateDueAiMatch(match)) BountyRuntime.ProcessNativeResult(match);
        }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.NextDay))]
internal static class BookedBountyMatchRecoveryPatch
{
    private static void Postfix()
    {
        foreach (var cup in BountyCupStore.All()) BountyCupNative.RecoverBookedMatches(cup);
    }
}

#if DUALROSTER_TESTING
internal static class BountyRuntimeChecks
{
    internal static void Run()
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("Bounty runtime checks require the marked isolated save copy.");
        var main = GlobalValues.DataTeam ?? throw new InvalidOperationException("The test copy has no user club.");
        var academy = main.GetAcademyTeam();
        if (academy != null) FeatureChecks.FreeRosters(main, academy);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var started = BountyRuntime.StartForUser(main, today);
        Check(started.Success && started.State?.UserTeamId == main.Id && started.State.Team(main.Id).Seed == 5,
            "the isolated native cup saves the player as its Pot 2 Wildcard seed");
        var repeated = BountyRuntime.StartForUser(main, today);
        Check(repeated.Success && repeated.State?.CupId == started.State?.CupId &&
            BountyCupStore.All().Count(cup => cup.SeasonYear == today.Year) == 1,
            "the native save permits one non-restartable cup per calendar year");

        var state = started.State!;
        var favoriteId = state.AvailableOpponentIds.OrderByDescending(id => state.Team(id).InitialBounty).First();
        var pick = BountyRuntime.ChooseForUser(favoriteId, today.Year);
        Check(pick.Accepted && pick.State.Phase == BountyCupPhase.Ready && pick.State.CurrentRoundMatches.Count == 4,
            "the saved user choice completes and persists the native first-round schedule");
        var scheduled = pick.State.CurrentRoundMatches.Select(pairing => MatchStorage.Get(pairing.MatchId)).ToArray();
        Check(scheduled.All(match => match != null && match.Type == TypeMatch.TRAINING && string.IsNullOrEmpty(match.TournamentId)),
            "cup fixtures are real native matches with no normal tournament payout path");

        var userMatch = scheduled.Single(match => match!.Team1Id == main.Id || match.Team2Id == main.Id)!;
        var before = DataFinances.Club.TotalBudget;
        var userIsTeamOne = userMatch.Team1Id == main.Id;
        var firstTeam = DataTeams.Get(userMatch.Team1Id);
        var secondTeam = DataTeams.Get(userMatch.Team2Id);
        Check(firstTeam != null && secondTeam != null &&
            MakeMatchRosterAvailable(firstTeam) && MakeMatchRosterAvailable(secondTeam) &&
            !MatchesEngine.CannotFieldFive(firstTeam) && !MatchesEngine.CannotFieldFive(secondTeam),
            "both native match lineups can field five active players");
        Plugin.Logger.LogInfo($"Bounty native payout diagnostic: cup={pick.State.CupId}, planned={pick.State.CurrentRoundMatches.Single(match => match.Team1Id == main.Id || match.Team2Id == main.Id).MatchId}, actual={userMatch.Id}, sidecar={BountyCupStore.TryGetForMatch(userMatch.Id, out _)}");
        ForceWinner(userMatch, userIsTeamOne);
        LogNativePayoutDiagnostic("after ForceWinner", userMatch, main.Id, before);
        var autoPayout = BountyCupStore.TryGet(today.Year, out var autoSettled) && autoSettled != null
            ? autoSettled.Payouts.FirstOrDefault(payout => payout.MatchId == userMatch.Id)?.Amount ?? 0 : 0;
        var firstBalance = DataFinances.Club.TotalBudget;
        Check(userMatch.IsMatchOver && userMatch.WinnerId == main.Id && !userMatch.ByTechicalIssue &&
            autoPayout > 0 && firstBalance == before + autoPayout,
            "native EndMatch records its series result and bank before any manual replay");

        BountyRuntime.ProcessNativeResult(userMatch);
        LogNativePayoutDiagnostic("after ProcessNativeResult", userMatch, main.Id, before);
        Check(DataFinances.Club.TotalBudget == firstBalance,
            "replaying a real native result cannot post the banked reward twice");

        var opponentMatch = scheduled.First(match => match != null && match.Id != userMatch.Id)!;
        opponentMatch.Date = GlobalValues.CurrentDate;
        var userBalance = DataFinances.Club.TotalBudget;
        var dueAiMatches = new Il2CppSystem.Collections.Generic.List<DataMatch>();
        dueAiMatches.Add(opponentMatch);
        MatchesEngine.Instance.ProcessAIMatches(dueAiMatches);
        var afterOpponent = BountyCupStore.TryGet(today.Year, out var afterMatch) && afterMatch != null &&
            afterMatch.Matches.Any(pairing => pairing.MatchId == opponentMatch.Id && pairing.Completed);
        Check(afterOpponent && DataFinances.Club.TotalBudget == userBalance,
            "the native AI simulator records a non-user cup result without paying the user's wallet");
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Plugin.Logger.LogInfo("BLAST BOUNTY RUNTIME CHECKS PASSED");
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Bounty check failed: " + label);
        Plugin.Logger.LogInfo("PASS Bounty: " + label);
    }

    private static void ForceWinner(DataMatch match, bool teamOneWins)
    {
        var result = MatchesEngine.ForceSeries(match, teamOneWins);
        Plugin.Logger.LogInfo($"Bounty native payout diagnostic: ForceSeries requestedTeam1Win={teamOneWins}, seriesScore={result.Team1Score}-{result.Team2Score}, seriesWinnerTeam1={result.IsTeamOneWon}");
        MatchesEngine.Instance.EndMatch(match, result);
        Plugin.Logger.LogInfo($"Bounty native payout diagnostic: after EndMatch {MatchDetails(match)}");
    }

    private static bool MakeMatchRosterAvailable(DataTeam team)
    {
        var players = team.GetMainSquadPlayers();
        if (players == null || players.Count < 5) return false;
        var available = 0;
        for (var index = 0; index < players.Count; index++)
        {
            var player = players[index];
            if (player == null || player.Retired || player.PhysicalStatus == null) continue;
            player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
            if (player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Active) available++;
        }
        return available >= 5;
    }

    private static void LogNativePayoutDiagnostic(string stage, DataMatch match, string userTeamId, int startingBalance)
    {
        var hasState = BountyCupStore.TryGetForMatch(match.Id, out var cup) && cup != null;
        var pairing = hasState ? cup!.Matches.FirstOrDefault(item => item.MatchId == match.Id) : null;
        var payouts = hasState ? cup!.Payouts.Where(item => item.MatchId == match.Id).ToArray() : Array.Empty<BountyPayout>();
        var userBank = hasState ? cup!.Team(userTeamId).BankedAmount : 0;
        var ledger = DataFinances.Club;
        Plugin.Logger.LogInfo($"Bounty native payout diagnostic: {stage}; {MatchDetails(match)}; sidecar={hasState}, pairingCompleted={pairing?.Completed}, payouts={payouts.Length}, payoutAmount={payouts.Sum(item => item.Amount)}, userBank={userBank}, balance={ledger?.TotalBudget}, delta={(ledger?.TotalBudget ?? 0) - startingBalance}, receipts={RecentReceipts(ledger)}");
    }

    private static string MatchDetails(DataMatch match) =>
        $"match={match.Id}, over={match.IsMatchOver}, technicalIssue={match.ByTechicalIssue}, team1={match.Team1Id}, team2={match.Team2Id}, order=playerIsTeam1:{match.Team1Id == GlobalValues.DataTeam?.Id}, score={match.Team1Score}-{match.Team2Score}, winner={match.WinnerId}, loser={match.LosserId}, isTeamOneWon={match.IsTeamOneWon}";

    private static string RecentReceipts(BudgetLedger? ledger)
    {
        var transactions = ledger?.Transactions;
        if (transactions == null) return "<none>";
        var start = Math.Max(0, transactions.Count - 4);
        var receipts = new List<string>();
        for (var index = start; index < transactions.Count; index++)
        {
            var item = transactions[index];
            if (item != null) receipts.Add($"{item.Amount}:{item.Description}");
        }
        return string.Join(" | ", receipts);
    }
}
#endif
