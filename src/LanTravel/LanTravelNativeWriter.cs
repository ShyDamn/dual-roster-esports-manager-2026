using System.Security.Cryptography;
using System.Text;
using HarmonyLib;

namespace DualRoster;

internal static class LanTravelNativeWriter
{
    internal static LanTravelEstimate? Estimate(DataTournament tournament, LanTravelProfile? profile)
    {
        if (tournament == null || profile == null || !tournament.IsLan) return null;
        var engine = FinancesEventEngine.Instance;
        if (engine == null) return null;
        var options = EconomySettings.Current.Travel;
        var flights = options.ForecastBusinessClass ? engine._businessTicketsPrice : engine._firstTicketsPrice;
        var hotel = options.ForecastFiveStarHotel ? engine._fiveHotelPrice : engine._fourHotelPrice;
        return LanTravelEstimator.Estimate(new LanTravelEstimateRequest(
            tournament.Id,
            tournament.Name,
            tournament.Name,
            new DateTime(tournament.DateStart.Ticks),
            new DateTime(tournament.DateEnd.Ticks),
            flights,
            hotel,
            profile,
            profile.RosterPlayersCovered,
            profile.SupportTravelersCovered,
            profile.HotelRoomCapacity));
    }

    internal static LanTravelPostingResult? ProcessDue(DataTournament tournament, DataTeam team, bool dryRun = false, DateTime? dateOverride = null)
    {
        if (tournament == null || team == null || !tournament.IsLan || !Rules.IsPlayerTeam(team)
            || !Rules.Registered(tournament, team)) return null;
        if (dateOverride.HasValue && !dryRun && !Plugin.TestMode)
            throw new InvalidOperationException("A non-live date override is available only in the isolated test copy.");

        var today = (dateOverride ?? new DateTime(GlobalValues.CurrentDate.Ticks)).Date;
        var start = new DateTime(tournament.DateStart.Ticks).Date;
        var selection = LanTravelProfileStore.Assignment(tournament.Id);
        if (selection == null && today > start) return null;
        if (!LanTravelProfileStore.TryResolve(tournament.Id, tournament.Name, tournament.Name,
                out var profile, out var assignedAt) || profile == null) return null;
        if (selection == null)
        {
            if (!dryRun && !LanTravelProfileStore.TryAssign(tournament.Id, profile.Id, today)) return null;
            assignedAt = today;
        }

        var estimate = Estimate(tournament, profile);
        var engine = FinancesEventEngine.Instance;
        var ledger = DataFinances.LedgerOfUserSquad(team);
        if (estimate == null || engine == null || ledger == null) return null;
        var wallet = team.IsAcademy ? "academy" : "main";
        var spend = LinkedSpend(ledger, wallet, tournament, team, profile);
        var writer = new NativeLedgerWriter(engine, ledger, wallet, tournament);
        return LanTravelPostingPolicy.ProcessDue(estimate, today, assignedAt, wallet, spend, writer, dryRun);
    }

    internal static void CreditBookedTravel(DataTournament tournament, DataTeam team, DateTime today)
    {
        if (!Rules.Registered(tournament, team) || !LanTravelProfileStore.TryResolve(tournament.Id, tournament.Name, tournament.Name,
                out var profile, out var assignedAt) || profile == null) return;
        var estimate = Estimate(tournament, profile);
        var engine = FinancesEventEngine.Instance;
        var ledger = DataFinances.LedgerOfUserSquad(team);
        if (estimate == null || engine == null || ledger == null) return;

        var wallet = team.IsAcademy ? "academy" : "main";
        var spend = LinkedSpend(ledger, wallet, tournament, team, profile);
        var writer = new NativeLedgerWriter(engine, ledger, wallet, tournament);
        foreach (var credit in LanTravelPostingPolicy.PlanDue(estimate, today, assignedAt, wallet, spend))
            if (credit.IsCredit && credit.Amount <= int.MaxValue && !writer.Contains(credit.Marker)) writer.Post(credit);
    }

    internal static IReadOnlyList<LanTravelForecastInput>? Forecast(DataTournament tournament, DataTeam team, DateTime today)
    {
        if (tournament == null || team == null || !tournament.IsLan || !Rules.IsPlayerTeam(team)
            || !Rules.Registered(tournament, team)) return null;
        var todayDate = today.Date;
        var start = new DateTime(tournament.DateStart.Ticks).Date;
        if (!LanTravelProfileStore.TryResolve(tournament.Id, tournament.Name, tournament.Name,
                out var profile, out var assignedAt) || profile == null) return null;
        if (LanTravelProfileStore.Assignment(tournament.Id) == null)
        {
            if (todayDate > start) return null;
            assignedAt = todayDate;
        }
        if (assignedAt > start) return Array.Empty<LanTravelForecastInput>();

        var estimate = Estimate(tournament, profile);
        var ledger = DataFinances.LedgerOfUserSquad(team);
        if (estimate == null || ledger == null) return null;
        var wallet = team.IsAcademy ? "academy" : "main";
        var actual = LinkedSpend(ledger, wallet, tournament, team, profile);
        var hasFlightExpense = HasLinkedExpense(ledger, wallet, tournament.Id, FinanceType.TICKETS);
        var hasHotelExpense = HasLinkedExpense(ledger, wallet, tournament.Id, FinanceType.HOTEL);
        var through = todayDate.AddDays(90);
        var result = new List<LanTravelForecastInput>();

        foreach (var input in estimate.ForecastInputs(useAdvanceEstimate: false))
        {
            if (input.DueDate.Date < todayDate || input.DueDate.Date > through) continue;
            if (assignedAt > input.DueDate.Date && input.Kind is LanTravelForecastKind.Visa or LanTravelForecastKind.Other) continue;
            switch (input.Kind)
            {
                case LanTravelForecastKind.Flights:
                    if (!hasFlightExpense) result.Add(input);
                    break;
                case LanTravelForecastKind.Hotel:
                    if (!hasHotelExpense) result.Add(input);
                    break;
                case LanTravelForecastKind.Visa:
                    AddExpenseIfUnposted(input, LanTravelLedgerCategory.Visa);
                    break;
                case LanTravelForecastKind.Other:
                    AddExpenseIfUnposted(input, LanTravelLedgerCategory.Other);
                    break;
                case LanTravelForecastKind.FlightReimbursement:
                    AddCredit(actual.Flights, estimate.Base.Flights, hasFlightExpense, profile.FlightReimbursementPercent,
                        LanTravelLedgerCategory.FlightReimbursement);
                    break;
                case LanTravelForecastKind.HotelProvided:
                    AddCredit(actual.Hotel, estimate.Base.Hotel, hasHotelExpense, profile.HotelProvidedPercent,
                        LanTravelLedgerCategory.HotelProvided);
                    break;
            }
        }
        return result;

        void AddExpenseIfUnposted(LanTravelForecastInput input, LanTravelLedgerCategory category)
        {
            var marker = LanTravelPostingPolicy.TransactionMarker(wallet, tournament.Id, profile.Id, category, input.DueDate);
            if (!HasMarker(ledger, marker)) result.Add(input);
        }

        void AddCredit(long actualAmount, long estimatedAmount, bool bookingExists, int percent, LanTravelLedgerCategory category)
        {
            var bookingDate = category == LanTravelLedgerCategory.FlightReimbursement
                ? estimate.Base.FlightsDueDate : estimate.Base.HotelDueDate;
            var amountBase = actualAmount > 0 ? actualAmount
                : bookingExists || bookingDate.Date < todayDate ? 0 : estimatedAmount;
            var amount = Percentage(amountBase, percent);
            if (amount <= 0) return;
            var dueDate = estimate.Base.ReimbursementDueDate;
            var marker = LanTravelPostingPolicy.TransactionMarker(wallet, tournament.Id, profile.Id, category, dueDate);
            if (HasMarker(ledger, marker)) return;
            var kind = category == LanTravelLedgerCategory.HotelProvided
                ? LanTravelForecastKind.HotelProvided : LanTravelForecastKind.FlightReimbursement;
            result.Add(new(dueDate, amount, kind));
        }
    }

    internal static string BookingMarker(DataTournament tournament, DataTeam team, FinanceType type, LanTravelProfile profile)
    {
        if (tournament == null || team == null || profile == null || type is not (FinanceType.TICKETS or FinanceType.HOTEL))
            throw new ArgumentException("A LAN event, player wallet, profile and travel finance type are required.");
        var wallet = team.IsAcademy ? "academy" : "main";
        var eventToken = LanTravelPostingPolicy.EventToken(tournament.Id);
        var profileToken = LanTravelPostingPolicy.ProfileToken(profile.Id);
        var raw = $"{wallet}|{eventToken}|{type}|{profileToken}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
        return $"DRLANBOOK|{wallet}|{type}|{eventToken}|{profileToken}|{hash}";
    }

    private static LanTravelActualSpend LinkedSpend(
        BudgetLedger ledger,
        string wallet,
        DataTournament tournament,
        DataTeam team,
        LanTravelProfile profile)
    {
        var transactions = ledger.Transactions;
        if (transactions == null) return new(0, 0);
        long flights = 0, hotel = 0;
        var ticketMarker = BookingMarker(tournament, team, FinanceType.TICKETS, profile);
        var hotelMarker = BookingMarker(tournament, team, FinanceType.HOTEL, profile);
        for (var i = 0; i < transactions.Count; i++)
        {
            var transaction = transactions[i];
            if (transaction.Amount >= 0 || transaction.Description.StartsWith("DRLAN|", StringComparison.Ordinal)
                || FinanceJournal.Lookup(wallet, transaction)?.Id != tournament.Id) continue;
            var amount = -(long)transaction.Amount;
            if (transaction.TypeTransaction == FinanceType.TICKETS
                && transaction.Description.StartsWith(ticketMarker, StringComparison.Ordinal))
                flights = AddBounded(flights, amount);
            else if (transaction.TypeTransaction == FinanceType.HOTEL
                && transaction.Description.StartsWith(hotelMarker, StringComparison.Ordinal))
                hotel = AddBounded(hotel, amount);
        }
        return new(flights, hotel);
    }

    private static bool HasLinkedExpense(BudgetLedger ledger, string wallet, string tournamentId, FinanceType type)
    {
        var transactions = ledger.Transactions;
        if (transactions == null) return false;
        for (var i = 0; i < transactions.Count; i++)
        {
            var transaction = transactions[i];
            if (transaction.TypeTransaction == type && transaction.Amount < 0
                && !transaction.Description.StartsWith("DRLAN|", StringComparison.Ordinal)
                && FinanceJournal.Lookup(wallet, transaction)?.Id == tournamentId) return true;
        }
        return false;
    }

    private static bool HasMarker(BudgetLedger ledger, string marker)
    {
        var transactions = ledger.Transactions;
        if (transactions == null) return false;
        for (var i = 0; i < transactions.Count; i++)
            if (transactions[i].Description == marker) return true;
        return false;
    }

    private static long Percentage(long amount, int percentage) =>
        (long)Math.Round((decimal)amount * percentage / 100, MidpointRounding.AwayFromZero);

    private static long AddBounded(long current, long amount) =>
        current > long.MaxValue - amount ? long.MaxValue : current + amount;

    private sealed class NativeLedgerWriter : ILanTravelLedgerWriter
    {
        private readonly FinancesEventEngine _engine;
        private readonly BudgetLedger _ledger;
        private readonly string _wallet;
        private readonly DataTournament _tournament;

        internal NativeLedgerWriter(FinancesEventEngine engine, BudgetLedger ledger, string wallet, DataTournament tournament)
        {
            _engine = engine;
            _ledger = ledger;
            _wallet = wallet;
            _tournament = tournament;
        }

        public bool Contains(string exactDescription)
        {
            var transactions = _ledger.Transactions;
            if (transactions == null) return false;
            for (var i = 0; i < transactions.Count; i++)
            {
                var transaction = transactions[i];
                if (transaction.Description == exactDescription && MatchesType(transaction)) return true;
            }
            return false;
        }

        public void Post(LanTravelPosting posting)
        {
            var amount = posting.IsCredit ? posting.Amount : -posting.Amount;
            if (amount is < int.MinValue or > int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(posting), "Native finance operations accept a signed 32-bit amount.");
            var type = NativeType(posting.Category);
            var previous = FinanceJournal.CurrentEvent;
            FinanceJournal.CurrentEvent = new(_tournament.Id, _tournament.Name, _tournament.DateEnd.ToString("yyyy-MM"));
            try { _engine.FinanceOperation((int)amount, type, posting.Marker, _ledger); }
            finally { FinanceJournal.CurrentEvent = previous; }
        }

        private bool MatchesType(DataTransaction transaction) => transaction.TypeTransaction == NativeTypeFromMarker(transaction.Description);

        private FinanceType NativeTypeFromMarker(string description) =>
            description.Contains("|HotelProvided|", StringComparison.Ordinal) ? FinanceType.HOTEL : FinanceType.TICKETS;

        private static FinanceType NativeType(LanTravelLedgerCategory category) =>
            category == LanTravelLedgerCategory.HotelProvided ? FinanceType.HOTEL : FinanceType.TICKETS;
    }

#if DUALROSTER_TESTING
    internal sealed record TestFixtureResult(
        string Wallet,
        int FirstPassCredits,
        int RepeatPassNewCredits,
        bool AllTransactionsLinkedToEvent,
        bool OtherWalletUnchanged,
        bool ForecastContainsCredits);

    internal static TestFixtureResult RunIsolatedRegisteredLanFixture(DataTournament tournament, DataTeam team, string profileId)
    {
        if (!Plugin.TestMode) throw new InvalidOperationException("LAN travel ledger fixture requires a marked isolated test copy.");
        if (tournament == null || team == null || !tournament.IsLan || !Rules.Registered(tournament, team))
            throw new ArgumentException("Select an actual registered LAN roster in the isolated test copy.");
        var profile = LanTravelProfileResolver.ResolveSelected(profileId, LanTravelProfileStore.Profiles)
            ?? throw new ArgumentException("Select a saved travel profile.", nameof(profileId));
        if (profile.FlightReimbursementPercent == 0 && profile.HotelProvidedPercent == 0)
            throw new InvalidOperationException("Choose a profile with at least one travel credit to validate settlement.");
        var start = new DateTime(tournament.DateStart.Ticks).Date;
        var due = new DateTime(tournament.DateEnd.Ticks).Date.AddDays(profile.ReimbursementDelayDays);
        if (new DateTime(GlobalValues.CurrentDate.Ticks).Date != due)
            throw new InvalidOperationException("Advance the isolated test copy to the profile reimbursement date before running this fixture.");
        if (!LanTravelProfileStore.TryAssign(tournament.Id, profile.Id, start.AddDays(-1)))
            throw new InvalidOperationException("Could not save the fixture profile in the isolated test copy.");

        var estimate = Estimate(tournament, profile) ?? throw new InvalidOperationException("Native travel quotes are unavailable.");
        var engine = FinancesEventEngine.Instance ?? throw new InvalidOperationException("Native finance engine is unavailable.");
        var ledger = DataFinances.LedgerOfUserSquad(team) ?? throw new InvalidOperationException("Native wallet is unavailable.");
        var wallet = team.IsAcademy ? "academy" : "main";
        var otherLedger = team.IsAcademy ? DataFinances.Club : DataFinances.Academy;
        var otherBefore = otherLedger?.Transactions?.Count ?? 0;
        var previous = FinanceJournal.CurrentEvent;
        FinanceJournal.CurrentEvent = new(tournament.Id, tournament.Name, tournament.DateEnd.ToString("yyyy-MM"));
        try
        {
            BookForFixture(engine, ledger, tournament, team, profile, FinanceType.TICKETS, estimate.Base.Flights);
            BookForFixture(engine, ledger, tournament, team, profile, FinanceType.HOTEL, estimate.Base.Hotel);
        }
        finally { FinanceJournal.CurrentEvent = previous; }

        var forecast = Forecast(tournament, team, due.AddDays(-1));
        var hasForecastCredit = forecast?.Any(x => x.Amount > 0) == true;
        var first = ProcessDue(tournament, team) ?? throw new InvalidOperationException("Native credit pass did not run.");
        var second = ProcessDue(tournament, team) ?? throw new InvalidOperationException("Repeated native credit pass did not run.");
        var tagged = first.Posted.All(x => HasNativeProof(ledger, wallet, tournament, x.Marker));
        var otherUnchanged = (otherLedger?.Transactions?.Count ?? 0) == otherBefore;
        var creditCount = first.Posted.Count(x => x.IsCredit);
        if (creditCount == 0 || !tagged || !otherUnchanged || second.Posted.Count != 0 || !hasForecastCredit)
            throw new InvalidOperationException("LAN travel ledger fixture failed its wallet, forecast, event attribution or idempotency check.");
        return new(wallet, creditCount, second.Posted.Count(x => x.IsCredit), tagged, otherUnchanged, hasForecastCredit);
    }

    private static void BookForFixture(FinancesEventEngine engine, BudgetLedger ledger, DataTournament tournament,
        DataTeam team, LanTravelProfile profile, FinanceType type, long amount)
    {
        if (amount <= 0 || amount > int.MaxValue) throw new InvalidOperationException("Fixture quote is outside native finance limits.");
        var marker = BookingMarker(tournament, team, type, profile);
        if (ContainsDescription(ledger, marker)) return;
        engine.FinanceOperation(-(int)amount, type, marker, ledger);
    }

    private static bool ContainsDescription(BudgetLedger ledger, string description)
    {
        var transactions = ledger.Transactions;
        if (transactions == null) return false;
        for (var i = 0; i < transactions.Count; i++) if (transactions[i].Description.StartsWith(description, StringComparison.Ordinal)) return true;
        return false;
    }

    private static bool HasNativeProof(BudgetLedger ledger, string wallet, DataTournament tournament, string description)
    {
        var transactions = ledger.Transactions;
        if (transactions == null) return false;
        for (var i = 0; i < transactions.Count; i++)
        {
            var transaction = transactions[i];
            if (transaction.Description == description && FinanceJournal.Lookup(wallet, transaction)?.Id == tournament.Id) return true;
        }
        return false;
    }
#endif
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents))]
internal static class LegacyLanBookingCreditsPatch
{
    private static void Postfix()
    {
        var main = GlobalValues.DataTeam;
        if (main == null) return;
        try
        {
            var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
            var academy = main.GetAcademyTeam();
            foreach (var tournamentId in LanTravelProfileStore.AssignedTournamentIds())
            {
                var tournament = DataTournaments.Get(tournamentId);
                if (tournament == null || !tournament.IsLan || tournament.DateStart.Ticks > GlobalValues.CurrentDate.Ticks) continue;
                LanTravelNativeWriter.CreditBookedTravel(tournament, main, today);
                if (academy != null) LanTravelNativeWriter.CreditBookedTravel(tournament, academy, today);
            }
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"Legacy LAN reimbursement skipped: {error.Message}"); }
    }
}
