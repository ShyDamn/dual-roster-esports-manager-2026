using DualRoster.Identity;
using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.Circuit;

internal static class AnnualCircuitIncentive
{
    private static readonly object PaymentLock = new();
    private static DateTime _lastAttemptDate = DateTime.MinValue;
    private static string _lastAttemptSlot = "";
    private static string _lastAttemptClub = "";
    private static ClosedPayout? _closedWithoutAward;
#if DUALROSTER_TESTING
    internal static bool UsedClosedPayoutResult { get; private set; }
    internal static long DailyPayoutMilliseconds { get; set; }
#endif

    internal static CircuitSeason BuildSeason(int year, DateTime asOf) => CircuitSeasonReader.Build(year, asOf);

    internal static string ClubId(DataTeam? team) => team == null ? "" :
        team.IsAcademy && !string.IsNullOrEmpty(team.OriginTeamId) ? team.OriginTeamId : team.Id ?? "";

    internal static long PaidAmount(int year, BudgetLedger? ledger)
    {
        return ledger == null ? 0 : CircuitIncentivePolicy.ReceiptAmount(year, ReadTransactions(ledger));
    }

    internal static bool HasReceipt(int year, BudgetLedger? ledger) =>
        ledger != null && CircuitIncentivePolicy.HasReceipt(year, ReadTransactions(ledger));

    internal static bool TryPostReward(DateTime date, CircuitSeason season, string clubId, BudgetLedger? ledger)
    {
        if (season == null || string.IsNullOrEmpty(clubId) || ledger == null ||
            !CircuitIncentivePolicy.IsPayoutWindow(date, season.Year)) return false;

        lock (PaymentLock)
        {
            if (CircuitIncentivePolicy.HasReceipt(season.Year, ReadTransactions(ledger))) return false;
            var standing = PayableStanding(season, clubId);
            if (standing == null) return false;

            var engine = FinancesEventEngine.Instance;
            if (engine == null) return false;
            var title = UiText.T("Премия клубного контура", "Club Circuit Incentive");
            engine.FinanceOperation((int)standing.Payout, FinanceType.YEAR_ORGANIZATION_BONUS,
                CircuitIncentivePolicy.Description(season.Year, title), ledger);
            return CircuitIncentivePolicy.HasReceipt(season.Year, ReadTransactions(ledger));
        }
    }

    internal static bool IsSeasonClosed(int year, DateTime asOf)
    {
        foreach (var tournament in CircuitSeasonReader.PotentialEvents(year))
            if (IsCircuitEvent(tournament) && new DateTime(tournament.DateStart.Ticks).Year == year &&
                (tournament.State != TournamentState.Finished || new DateTime(tournament.DateEnd.Ticks).Date > asOf.Date))
                return false;
        return true;
    }

    internal static void ProcessGameDate(DateTime date)
    {
#if DUALROSTER_TESTING
        UsedClosedPayoutResult = false;
#endif
        var seasonYear = date.Year - 1;
        if (!CircuitIncentivePolicy.IsPayoutWindow(date, seasonYear)) return;

        lock (PaymentLock)
        {
            var club = GlobalValues.DataTeam;
            var ledger = DataFinances.Club;
            if (club == null || ledger == null) return;
            var slot = SlotController.CurrentSlot ?? "";
            var clubId = ClubId(club);
            if (_lastAttemptDate.Date == date.Date && _lastAttemptSlot == slot && _lastAttemptClub == clubId) return;
            _lastAttemptDate = date.Date;
            _lastAttemptSlot = slot;
            _lastAttemptClub = clubId;
            var payout = new CareerPayout(slot, clubId, seasonYear);
            if (_closedWithoutAward is { } settled && settled.Payout == payout && date.Date >= settled.ClosedOn)
            {
#if DUALROSTER_TESTING
                UsedClosedPayoutResult = true;
#endif
                return;
            }
            if (HasReceipt(seasonYear, ledger) || !IsSeasonClosed(seasonYear, date)) return;
            try
            {
                var season = BuildSeason(seasonYear, date);
                if (PayableStanding(season, clubId) == null)
                {
                    _closedWithoutAward = new(payout, date.Date);
                    return;
                }
                TryPostReward(date, season, clubId, ledger);
            }
            catch (Exception e)
            {
                Plugin.Logger.LogWarning($"Circuit club incentive was not posted; native wallet retained: {e.Message}");
            }
        }
    }

    internal static void HistoricalTournamentCompleted(DataTournament tournament)
    {
        if (!IsCircuitEvent(tournament) || tournament.State != TournamentState.Finished) return;
        lock (PaymentLock)
        {
            if (_closedWithoutAward is not { } settled) return;
            var year = tournament.DateStart.Year;
            if (year < settled.Payout.SeasonYear - 1 || year > settled.Payout.SeasonYear) return;
            ResetDailyPayout();
        }
    }

    internal static void ResetDailyPayout()
    {
        lock (PaymentLock)
        {
            _closedWithoutAward = null;
            _lastAttemptDate = DateTime.MinValue;
        }
    }

    private static CircuitStanding? PayableStanding(CircuitSeason season, string clubId) =>
        season.Standings.FirstOrDefault(row => row.ClubId == clubId && row.Eligible && row.AwardRank.HasValue &&
            row.Payout is > 0 and <= int.MaxValue);

    private readonly record struct CareerPayout(string Slot, string Club, int SeasonYear);
    private sealed record ClosedPayout(CareerPayout Payout, DateTime ClosedOn);

    private static IEnumerable<CircuitTransaction> ReadTransactions(BudgetLedger ledger)
    {
        var transactions = ledger.Transactions;
        if (transactions == null) yield break;
        for (var index = 0; index < transactions.Count; index++)
        {
            var transaction = transactions[index];
            if (transaction == null) continue;
            yield return new CircuitTransaction(transaction.Description ?? "",
                transaction.TypeTransaction == FinanceType.YEAR_ORGANIZATION_BONUS, transaction.Amount);
        }
    }

    internal static bool IsCircuitEvent(DataTournament? tournament) => tournament != null &&
        tournament.Tier is TournamentType.Major or TournamentType.T1 or TournamentType.T2;
}

internal static class CircuitSeasonReader
{
    internal static CircuitSeason Build(int year, DateTime asOf)
    {
        var clubs = new Dictionary<string, CircuitClub>(StringComparer.Ordinal);
        var teamToClub = new Dictionary<string, string>(StringComparer.Ordinal);
        var teams = DataTeams.List;
        if (teams != null)
        {
            var teamCount = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
            for (var index = 0; index < teamCount; index++)
            {
                var team = teams[index];
                if (team == null || string.IsNullOrEmpty(team.Id)) continue;
                var ownerId = AnnualCircuitIncentive.ClubId(team);
                if (ownerId.Length == 0) continue;
                var owner = DataTeams.Get(ownerId) ?? team;
                clubs.TryAdd(ownerId, new CircuitClub(ownerId, IdentityAliasRuntime.TeamDisplayName(owner, ownerId)));
                teamToClub[team.Id] = ownerId;
            }
        }

        var player = GlobalValues.DataTeam;
        if (player != null && !string.IsNullOrEmpty(player.Id))
        {
            var playerClubId = AnnualCircuitIncentive.ClubId(player);
            if (!clubs.ContainsKey(playerClubId))
                clubs[playerClubId] = new CircuitClub(playerClubId, IdentityAliasRuntime.TeamDisplayName(player, playerClubId));
            teamToClub[player.Id] = playerClubId;
        }

        var userInvites = UserInvitationIds(year - 1);
        userInvites.UnionWith(UserInvitationIds(year));
        var tournaments = PotentialEvents(year - 1).Concat(PotentialEvents(year))
            .Where(tournament => new DateTime(tournament.DateStart.Ticks).Year >= year - 1 &&
                new DateTime(tournament.DateStart.Ticks).Year <= year && tournament.State == TournamentState.Finished &&
                new DateTime(tournament.DateEnd.Ticks).Date <= asOf.Date)
            .GroupBy(tournament => tournament.Id, StringComparer.Ordinal).Select(group => group.First()).ToArray();
        var rows = new List<CircuitEvent>(tournaments.Length);
        foreach (var tournament in tournaments)
        {
            if (!AnnualCircuitIncentive.IsCircuitEvent(tournament)) continue;
            var tournamentStart = new DateTime(tournament.DateStart.Ticks);
            var invited = new HashSet<string>(StringComparer.Ordinal);
            if (tournament.Participants != null)
            {
                foreach (var pair in teamToClub)
                    if (tournament.Participants.ContainsKey(pair.Key)) invited.Add(pair.Value);
            }
            if (userInvites.Contains(tournament.Id) && player != null)
                invited.Add(AnnualCircuitIncentive.ClubId(player));

            var clubsInEvent = new Dictionary<string, MatchAudience>(StringComparer.Ordinal);
            var matches = MatchStorage.GetByDateRange(
                new Il2CppSystem.DateTime(tournamentStart.AddDays(-1).Ticks),
                new Il2CppSystem.DateTime(new DateTime(tournament.DateEnd.Ticks).AddDays(1).Ticks), null);
            if (matches != null)
            {
                for (var index = 0; index < matches.Count; index++)
                {
                    var match = matches[index];
                    if (match == null || !match.IsMatchOver || match.TournamentId != tournament.Id) continue;
                    var clubsInMatch = new HashSet<string>(StringComparer.Ordinal);
                    if (teamToClub.TryGetValue(match.Team1Id ?? "", out var first)) clubsInMatch.Add(first);
                    if (teamToClub.TryGetValue(match.Team2Id ?? "", out var second)) clubsInMatch.Add(second);
                    foreach (var clubId in clubsInMatch)
                    {
                        if (!clubsInEvent.TryGetValue(clubId, out var audience))
                            clubsInEvent[clubId] = audience = new MatchAudience();
                        audience.Attended = true;
                        if (match.HasViewers && match.ViewersBase > 0)
                        {
                            audience.ViewerTotal += match.ViewersBase;
                            audience.MatchesWithViewers++;
                        }
                    }
                }
            }

            var eventClubs = new Dictionary<string, CircuitClubEventResult>(StringComparer.Ordinal);
            foreach (var clubId in invited)
                eventClubs[clubId] = new CircuitClubEventResult(clubId, true, false, 0);
            foreach (var (clubId, audience) in clubsInEvent)
                eventClubs[clubId] = new CircuitClubEventResult(clubId, invited.Contains(clubId), true,
                    audience.MatchesWithViewers == 0 ? 0 : audience.ViewerTotal / audience.MatchesWithViewers);

            rows.Add(new CircuitEvent(tournamentStart.Year, tournament.Id, PointsForTopFour(tournament.Tier),
                eventClubs.Values, tournament.Tier == TournamentType.Major));
        }

        return CircuitIncentivePolicy.Build(year, clubs.Values.ToArray(), rows);
    }

    internal static IEnumerable<DataTournament> PotentialEvents(int year)
    {
        if (year < 1900 || year > 9998) yield break;
        var firstDay = new Il2CppSystem.DateTime(new DateTime(year, 1, 1).AddDays(-60).Ticks);
        var endOfFollowingYear = year == 9998 ? DateTime.MaxValue.Date : new DateTime(year + 1, 1, 1).AddDays(60);
        var lastDay = new Il2CppSystem.DateTime(endOfFollowingYear.Ticks);
        var tournaments = DataTournaments.GetByDateRange(firstDay, lastDay, null);
        if (tournaments == null) yield break;
        for (var index = 0; index < tournaments.Count; index++)
        {
            var tournament = tournaments[index];
            if (tournament != null) yield return tournament;
        }
    }

    private static HashSet<string> UserInvitationIds(int year)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var emails = DataEmails.Emails;
        if (emails == null) return result;
        for (var index = 0; index < emails.Count; index++)
        {
            var email = emails[index];
            if (email == null || (!email.IsIncoming && !Invitations.Declined(email))) continue;
            var tournament = Invitations.Content(email)?.TournamentData;
            if (tournament != null && AnnualCircuitIncentive.IsCircuitEvent(tournament) &&
                new DateTime(tournament.DateStart.Ticks).Year == year)
                result.Add(tournament.Id);
        }
        return result;
    }

    private static int PointsForTopFour(TournamentType tier) => tier switch
    {
        TournamentType.Major => 14,
        TournamentType.T1 => 12,
        TournamentType.T2 => 8,
        _ => throw new ArgumentOutOfRangeException(nameof(tier), "Only circuit tiers have viewership weights.")
    };

    private sealed class MatchAudience
    {
        internal bool Attended;
        internal long ViewerTotal;
        internal int MatchesWithViewers;
    }
}

internal sealed class AnnualCircuitIncentivePanel
{
    private readonly GameObject _root;
    private readonly TMP_FontAsset _font;
    private GameObject? _body;
    private int? _seasonYear;

    private AnnualCircuitIncentivePanel(Transform parent)
    {
        _root = NativeUi.Overlay(parent, "DualRosterAnnualCircuitIncentive", out _font);
        _root.GetComponent<Canvas>().sortingOrder = 203;
        Render();
    }

    internal static void Show(Transform parent) => _ = new AnnualCircuitIncentivePanel(parent);

    private void Render()
    {
        if (_body != null)
        {
            _body.SetActive(false);
            UnityEngine.Object.Destroy(_body);
        }

        _body = NativeUi.Column(_root.transform, "CircuitIncentiveBody", 0, 10);
        NativeUi.Stretch(_body, 64, 48, 64, 48);
        var heading = NativeUi.Row(_body.transform, "Heading", 48);
        NativeUi.Label(heading.transform, UiText.T("Годовая премия клуба · Circuit", "Annual club incentive · Circuit"), _font, 26);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, () =>
        {
            _root.SetActive(false);
            UnityEngine.Object.Destroy(_root);
        });
        var closeLayout = close.GetComponent<LayoutElement>();
        closeLayout.preferredWidth = 150;
        closeLayout.flexibleWidth = 0;

        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var year = _seasonYear ?? (today.Month <= 3 ? today.Year - 1 : today.Year);
        var seasons = NativeUi.Row(_body.transform, "SeasonSelector", 42);
        foreach (var seasonYear in new[] { today.Year - 1, today.Year })
        {
            var captured = seasonYear;
            NativeUi.Button(seasons.transform, UiText.T($"Сезон {seasonYear}", $"Season {seasonYear}"), _font,
                () => { _seasonYear = captured; Render(); }, captured == year);
        }
        var season = AnnualCircuitIncentive.BuildSeason(year, today);
        var userId = AnnualCircuitIncentive.ClubId(GlobalValues.DataTeam);
        var user = season.Standings.FirstOrDefault(row => row.ClubId == userId);
        var paid = AnnualCircuitIncentive.PaidAmount(year, DataFinances.Club);
        var hasReceipt = AnnualCircuitIncentive.HasReceipt(year, DataFinances.Club);
        NativeUi.Label(_body.transform, UiText.T(
            "Вымышленный клубный контур Dual Roster. Основа расчёта — сыгранные события и аудитория из сохранённой игровой карьеры.",
            "A fictional Dual Roster club circuit. Calculations use played events and audience recorded in the saved career."), _font, 18, 50);
        NativeUi.Label(_body.transform, UiText.T(
            "Мероприятия контура: Major, T1 и T2; веса топ-4: 14/12/8. Вклад = очки аудитории × число посещённых событий; места 5–8 получают 75% веса, 9–12 — 50%. Пропуски: не более двух за год и трёх за два; если в двухлетнем окне был Major — не более двух. Топ-16 делят фонд пропорционально. Если клуб теряет право после предварительного расчёта, его доля вычитается из фонда, а не перераспределяется.",
            "Circuit events: Major, T1 and T2; top-four viewership weights are 14/12/8. Contribution = viewership points × events attended; places 5–8 get 75% of the weight and 9–12 get 50%. Declines: at most two per year and three across two years; if that window includes a Major, at most two. The top 16 split the pool pro rata. When a club loses eligibility after provisional ranking, its share is removed from the pool instead of being redistributed."), _font, 17, 142);
        NativeUi.Label(_body.transform, UiText.T(
            $"Фонд: {UiText.Money(season.Allocation)} · распределено: {UiText.Money(season.Distributed)} · удержано из-за пропусков: {UiText.Money(season.Forfeited)}.",
            $"Pool: {UiText.Money(season.Allocation)} · distributed: {UiText.Money(season.Distributed)} · forfeited for missed events: {UiText.Money(season.Forfeited)}."), _font, 19, 40);

        if (hasReceipt)
            NativeUi.Label(_body.transform, UiText.T("Выплачено из бюджета клуба: ", "Paid to the club budget: ") + UiText.Money(paid), _font, 23, 42);
        else if (CircuitIncentivePolicy.IsPayoutWindow(today, year))
            NativeUi.Label(_body.transform, UiText.T("Окно выплаты открыто до 31 марта. Начисление появится в бюджете клуба автоматически.",
                "Payout window is open through March 31. The club budget will receive the award automatically."), _font, 20, 48);
        else if (today.Year == year)
            NativeUi.Label(_body.transform, UiText.T($"Проекция сезона {year}; расчёт будет закрыт после окончания года, выплата — в I квартале {year + 1}.",
                $"Season {year} projection; the season closes after year-end and pays in Q1 {year + 1}."), _font, 20, 48);
        else
            NativeUi.Label(_body.transform, UiText.T("Окно выплаты закрыто. В нативном бюджете клуба не найдена запись о премии за этот сезон.",
                "The payout window is closed. No native club-budget receipt was found for this season."), _font, 20, 48);

        if (user == null || (user.EventsAttended == 0 && user.EventsSkipped == 0))
            NativeUi.Label(_body.transform, UiText.T("У клуба пока нет зарегистрированных приглашений или сыгранных событий Circuit в выбранном сезоне.",
                "No saved Circuit invitations or played events were found for this club in the selected season."), _font, 22, 48);
        else
        {
            var resultLabel = hasReceipt
                ? UiText.T("Фактическая выплата", "Paid")
                : CircuitIncentivePolicy.IsPayoutWindow(today, year)
                    ? UiText.T("Ожидаемая выплата", "Estimated payout")
                    : UiText.T("Расчётная доля; запись о выплате не найдена", "Calculated share; no receipt found");
            var resultAmount = hasReceipt ? paid : user.Payout;
            NativeUi.Label(_body.transform, UiText.T(
                $"Ваш клуб: событий {user.EventsAttended}; пропуски {user.EventsSkipped}/{CircuitIncentivePolicy.MaxAnnualDeclines} за год, {user.RollingDeclines}/{user.RollingDeclineLimit} за два; очки V {user.ViewershipPoints:0.##}; вклад {user.ContributionPoints:0.##}; место {user.AwardRank?.ToString(UiText.Culture) ?? UiText.T("вне топ-16", "outside top 16")}; {resultLabel}: {UiText.Money(resultAmount)}.",
                $"Your club: {user.EventsAttended} events; declines {user.EventsSkipped}/{CircuitIncentivePolicy.MaxAnnualDeclines} this year, {user.RollingDeclines}/{user.RollingDeclineLimit} over two years; V {user.ViewershipPoints:0.##}; contribution {user.ContributionPoints:0.##}; rank {user.AwardRank?.ToString(UiText.Culture) ?? "outside top 16"}; {resultLabel}: {UiText.Money(resultAmount)}."), _font, 20, 60);
        }

        var scrollObject = NativeUi.Rect("CircuitStandingsScroll", _body.transform);
        var scrollLayout = scrollObject.AddComponent<LayoutElement>();
        scrollLayout.minHeight = 120;
        scrollLayout.flexibleHeight = 1;
        var scroll = scrollObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.scrollSensitivity = 40;
        var viewport = NativeUi.Rect("Viewport", scrollObject.transform);
        NativeUi.Stretch(viewport);
        viewport.AddComponent<Image>().color = new Color(0, 0, 0, .001f);
        viewport.AddComponent<RectMask2D>();
        var content = NativeUi.Column(viewport.transform, "CircuitStandings", 0, 8);
        var contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(1, 1);
        contentRect.pivot = new Vector2(.5f, 1);
        contentRect.offsetMin = Vector2.zero;
        contentRect.offsetMax = Vector2.zero;
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRect;

        var rows = season.Standings.Where(row => row.EventsAttended > 0 || row.EventsSkipped > 0).ToArray();
        if (rows.Length == 0)
            NativeUi.Label(content.transform, UiText.T("В выбранном сезоне приглашённых и участвовавших клубов нет.",
                "No invited or attending clubs were found for this season."), _font, 21, 64);
        foreach (var row in rows)
        {
            var item = NativeUi.Column(content.transform, "ClubStanding", 10, 3);
            NativeUi.Height(item, 76);
            item.AddComponent<Image>().color = row.ClubId == userId ? new Color(.18f, .27f, .36f, 1) : new Color(.15f, .18f, .24f, 1);
            var position = row.AwardRank?.ToString(UiText.Culture) ?? (row.Eligible ? "—" : UiText.T("нет допуска", "ineligible"));
            NativeUi.Label(item.transform, $"{position}. {row.Name}", _font, 20, 32);
            NativeUi.Label(item.transform, UiText.T(
                $"События {row.EventsAttended} · пропуски {row.EventsSkipped}/2 за год, {row.RollingDeclines}/{row.RollingDeclineLimit} за два · V {row.ViewershipPoints:0.##} · вклад {row.ContributionPoints:0.##} · расчётная доля {UiText.Money(row.Payout)}",
                $"Events {row.EventsAttended} · declines {row.EventsSkipped}/2 this year, {row.RollingDeclines}/{row.RollingDeclineLimit} over two years · V {row.ViewershipPoints:0.##} · contribution {row.ContributionPoints:0.##} · calculated share {UiText.Money(row.Payout)}"), _font, 17, 35);
        }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents))]
internal static class AnnualCircuitPayoutPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix()
    {
#if DUALROSTER_TESTING
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        try { AnnualCircuitIncentive.ProcessGameDate(new DateTime(GlobalValues.CurrentDate.Ticks)); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Annual Circuit check failed: {e.Message}"); }
#if DUALROSTER_TESTING
        finally { AnnualCircuitIncentive.DailyPayoutMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000 / System.Diagnostics.Stopwatch.Frequency; }
#endif
    }
}

[HarmonyPatch(typeof(SlotController), nameof(SlotController.ResetGameData))]
internal static class AnnualCircuitCareerResetPatch
{
    private static void Prefix() => AnnualCircuitIncentive.ResetDailyPayout();
}

[HarmonyPatch]
internal static class AnnualCircuitHistoryUpdatePatch
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(DataTournament), nameof(DataTournament.Finish));
        yield return AccessTools.Method(typeof(DataTournament), nameof(DataTournament.RestoreLostFinish));
    }

    private static void Postfix(DataTournament __instance) => AnnualCircuitIncentive.HistoricalTournamentCompleted(__instance);
}
