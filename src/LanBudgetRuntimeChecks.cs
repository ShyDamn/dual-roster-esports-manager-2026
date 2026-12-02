#if DUALROSTER_TESTING
using DualRoster.ClubManagement;

namespace DualRoster;

internal static class LanBudgetRuntimeChecks
{
    internal static void Run()
    {
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        FeatureChecks.Check(academy != null, "LAN terms fixture has an academy");
        FeatureChecks.FreeRosters(main, academy);
        var current = GlobalValues.CurrentDate;
        var events = DataTournaments.GetByDateRange(current.AddDays(5), current.AddDays(50), null);
        var tournament = Enumerable.Range(0, events.Count).Select(i => events[i]).FirstOrDefault(t =>
            t != null && t.IsLan && t.DateStart.Ticks > current.Ticks && t.DateEnd.Ticks < current.AddDays(80).Ticks &&
            t.State is TournamentState.Upcoming or TournamentState.Registration);
        FeatureChecks.Check(tournament != null, "LAN terms fixture selects a future scheduled tour");
        tournament.State = TournamentState.Qualification;
        tournament.AddParticipant(academy.Id);
        var profile = LanTravelProfileCatalog.BlastPremier2026;
        var date = new DateTime(current.Ticks).Date;
        FeatureChecks.Check(LanTravelProfileStore.TryAssign(tournament.Id, profile.Id, date), "assign organizer terms before departure");
        var due = new DateTime(tournament.DateEnd.Ticks).Date.AddDays(profile.ReimbursementDelayDays);
        var estimate = LanTravelNativeWriter.Forecast(tournament, academy, date);
        FeatureChecks.Check(estimate != null && estimate.Count(x => x.DueDate == due &&
            x.Kind is LanTravelForecastKind.FlightReimbursement or LanTravelForecastKind.HotelProvided) == 2,
            "the forecast shows both estimated repayments before either booking");

        var engine = FinancesEventEngine.Instance;
        var ledger = DataFinances.Academy;
        var mainBalance = DataFinances.Club.TotalBudget;
        var originalBalance = ledger.TotalBudget;
        var flightGross = TravelEconomy.AdjustNativeExpense(tournament, academy, FinanceType.TICKETS, -engine._businessTicketsPrice, profile);
        var hotelGross = TravelEconomy.AdjustNativeExpense(tournament, academy, FinanceType.HOTEL, -engine._fourHotelPrice, profile);
        FeatureChecks.Check(flightGross < -engine._businessTicketsPrice && hotelGross < -engine._fourHotelPrice,
            "gross native travel quotes include the extra travelers and their hotel rooms");
        Travel.CheckingEvents = true;
        Travel.CurrentTournament = tournament;
        try
        {
            engine.BuyTickets(true, academy);
            engine.FiveStarHotel(false, academy);
        }
        finally
        {
            Travel.CheckingEvents = false;
            Travel.CurrentTournament = null;
        }
        FeatureChecks.Check(!LanTravelProfileStore.TryAssign(tournament.Id, LanTravelProfileCatalog.LegacyProfileId, date),
            "terms are locked by a native booking");
        var marker = LanTravelNativeWriter.BookingMarker(tournament, academy, FinanceType.TICKETS, profile);
        var entries = ledger.Transactions;
        FeatureChecks.Check(Enumerable.Range(0, entries.Count).Select(i => entries[i]).Any(t => t.Amount == flightGross &&
            t.Description.StartsWith(marker, StringComparison.Ordinal) && FinanceJournal.Lookup("academy", t)?.Id == tournament.Id),
            "normal game booking posts the gross fare with event attribution and organizer proof");
        FeatureChecks.Check(ledger.TotalBudget == originalBalance + flightGross + hotelGross && DataFinances.Club.TotalBudget == mainBalance,
            "native booking debits only the academy wallet");
        var forecast = ClubBudgetForecast.Build(ReportScope.Academy, date).Total.At(90);
        FeatureChecks.Check(forecast.Reimbursements == -(long)flightGross - hotelGross,
            "90-day forecast uses the actual recorded advance on its reimbursement date");
        GlobalValues.CurrentDate = new Il2CppSystem.DateTime(due.Ticks);
        tournament.State = TournamentState.Finished;
        var first = LanTravelNativeWriter.ProcessDue(tournament, academy);
        var second = LanTravelNativeWriter.ProcessDue(tournament, academy);
        FeatureChecks.Check(first?.Posted.Count(x => x.IsCredit) == 2 && second?.Posted.Count == 0 &&
            ledger.TotalBudget == originalBalance && DataFinances.Club.TotalBudget == mainBalance,
            "recorded flight and hotel advances settle once in the academy wallet");
        Plugin.Logger.LogInfo("LAN BUDGET CHECKS PASSED");
    }
}
#endif
