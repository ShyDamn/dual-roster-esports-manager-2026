#if DUALROSTER_TESTING
using DualRoster.CareerMobility;

namespace DualRoster.EventLoans;

internal static class EventLoanNativeChecks
{
    internal static void Run()
    {
        var borrower = GlobalValues.DataTeam;
        var arrival = GlobalValues.CurrentDate.AddDays(11);
        var player = BorrowablePlayer(borrower);
        var ownerId = player.TeamId;
        var tournament = DataTournaments.GetByDateRange(arrival, arrival.AddDays(55), null)
            .ToArray().First(t => t.Participants != null &&
                t.State is TournamentState.Upcoming or TournamentState.Registration &&
                t.DateStart.Ticks >= arrival.Ticks && t.DateEnd.Ticks < player.Contract.EndDate.Ticks);
        if (!tournament.Participants.ContainsKey(borrower.Id))
            tournament.Participants.Add(borrower.Id, new TeamTournamentState
            {
                TeamId = borrower.Id, EntryState = TournamentEntryState.Registered, IsActive = true
            });

        var ledger = DataFinances.LedgerOfUserSquad(borrower);
        ledger.TransferBudget = 1_000_000;
        PopupCreator.Instance.ShowTransferOffer(player);
        var popup = PopupCreator.Instance._popupTransferOffer;
        popup._typeContract = TypeContract.LOAN;
        popup._loanDurationContainer.SetActive(true);
        popup._date = arrival;
        var view = EventLoanOfferView.For(popup);
        FeatureChecks.Check(view != null, "tournament loan choice is attached to the native transfer popup");
        FeatureChecks.Check(NativeEventLoan.Options(player, borrower, arrival.Ticks).Any(item => item.Id == tournament.Id),
            "the native popup can select a tournament the borrower entered");
        view!.Select(tournament);
        popup._fee = 30_000;
        popup._feeTxt.SetTextWithoutNotify("30000");
        popup.CreateOffer();

        var offer = DataOffers.TransferOffers.ToArray().LastOrDefault(item =>
            item.TypeContract == TypeContract.LOAN && item.UserId == player.Id && item.TeamInput == borrower.Id);
        FeatureChecks.Check(offer != null, "the popup submits a native loan offer");
        var book = EventLoanBook.Active();
        var term = book?.Find(offer);
        FeatureChecks.Check(term?.EventId == tournament.Id, "the submitted offer ID is bound to the selected native tournament ID");
        var due = new DateTime(tournament.DateEnd.Ticks).Date.AddDays(1);
        FeatureChecks.Check(offer.GetLoanEndDate().Ticks == due.Ticks, "native loan offer quotes the day after the final");

        offer.TransferDate = GlobalValues.CurrentDate;
        player.Contract.NewContract(offer);
        FeatureChecks.Check(player.TeamId == borrower.Id && player.Contract.TypeContract == TypeContract.LOAN &&
            player.Contract.EndDate.Ticks == due.Ticks, "native contract moves the player and uses the tournament finish");
        var signed = book!.Find(offer);
        FeatureChecks.Check(signed is { SignedStart: > 0 }, "native activation binds the exact signed contract");
        var sidecar = Path.Combine(MessagePackStorage.PATH, SlotController.CurrentSlot, "DualRoster",
            $"event-loans-{GlobalValues.WorldSeed}.json");
        FeatureChecks.Check(EventLoanFile.Read(sidecar)[offer.Id] == signed, "the signed tournament loan is readable from disk");

        var balance = ledger.TransferBudget;
        var transactions = ledger.Transactions.Count;
        tournament.State = TournamentState.Finished;
        NativeEventLoan.Renew(signed!);
        FeatureChecks.Check(player.TeamId == ownerId && player.Contract.TypeContract != TypeContract.LOAN,
            "finishing the tournament returns the player through the native loan engine");
        NativeEventLoan.Renew(signed!);
        FeatureChecks.Check(player.TeamId == ownerId && ledger.TransferBudget == balance && ledger.Transactions.Count == transactions,
            "simulating the same finish twice neither moves the player twice nor posts additional fees");
        Plugin.Logger.LogInfo("EVENT LOAN NATIVE CHECKS PASSED");
    }

    private static DataPlayer BorrowablePlayer(DataTeam borrower)
    {
        var teams = DataTeams.List;
        var teamCount = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        return Enumerable.Range(0, teamCount).Select(index => teams[index])
            .Where(team => team is { IsDisbanded: false, IsAcademy: false } && !Rules.IsPlayerTeam(team) &&
                MarketBook.MayDealWhilePlaying(team.Id) == MarketVerdict.Allowed)
            .OrderByDescending(team => team.Country == borrower.Country)
            .SelectMany(team => team.GetAllPlayers().ToArray())
            .First(player => player is { Retired: false, Contract: { IsContract: true, TypeContract: not TypeContract.LOAN } contract } &&
                contract.EndDate.Ticks > GlobalValues.CurrentDate.AddMonths(8).Ticks &&
                !ContractEngine.RefusesRecentSigning(player) && !DataOffers.HasActiveNegotiations(player) &&
                !CareerMobilityRules.RefusesMove(player, borrower));
    }
}
#endif
