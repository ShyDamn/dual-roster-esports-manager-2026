#if DUALROSTER_TESTING
namespace DualRoster.LoanRecall;

internal static class LoanRecallNativeChecks
{
    private const string Recall = "Отозвать из аренды";

    internal static void Run()
    {
        var owner = FindOwner();
        var borrower = FindBorrower();
        var player = StartLoan(owner, borrower);
        var ledger = DataFinances.LedgerOfUserSquad(owner);
        ledger.TransferBudget = 1_000_000;
        var items = UserContextMenuBuilder.BuildItems(player).ToArray();
        var recall = items.SingleOrDefault(item => item.Enabled &&
            (item.Label.StartsWith(Recall, StringComparison.Ordinal) || item.Label.StartsWith("Recall from loan", StringComparison.Ordinal)));
        FeatureChecks.Check(recall != null && recall.Label.Contains('$'),
            "the native player context menu quotes compensation for the outgoing loan recall");

        var ownerBefore = ledger.TransferBudget;
        var borrowerBefore = borrower.TransferBudget;
        var transactionCount = ledger.Transactions.Count;
        var popup = PopupCreator.Instance._popupYesNo;
        recall!.OnClick.Invoke();
        FeatureChecks.Check(popup.gameObject.activeInHierarchy && player.TeamId == borrower.Id &&
            ledger.TransferBudget == ownerBefore && popup._description.text.Contains('$'),
            "the recall quote shows compensation and waits without charging or returning the player");

        // The balance may change after the popup was opened. Confirm against the current budget.
        ledger.TransferBudget = 0;
        popup.ClickButtonYes();
        FeatureChecks.Check(player.TeamId == borrower.Id && ledger.TransferBudget == 0 &&
            ledger.Transactions.Count == transactionCount, "an unfunded confirmation cannot return or charge for the loan");
        ledger.TransferBudget = ownerBefore;
        recall.OnClick.Invoke();
        popup.ClickButtonYes();

        var charged = ownerBefore - ledger.TransferBudget;
        FeatureChecks.Check(charged > 0 && borrower.TransferBudget - borrowerBefore == charged &&
            ledger.Transactions.Count == transactionCount + 1 &&
            ledger.Transactions[transactionCount].Amount == -charged, "the owner pays one transfer-budget expense and the borrower receives it");
        FeatureChecks.Check(player.TeamId == owner.Id && player.Contract.TypeContract != TypeContract.LOAN &&
            owner.FullSquad.Contains(player.Id) && !borrower.FullSquad.Contains(player.Id),
            "the native return moves the player back to the contracting squad");
        recall.OnClick.Invoke();
        FeatureChecks.Check(ledger.TransferBudget == ownerBefore - charged && ledger.Transactions.Count == transactionCount + 1,
            "an old menu action cannot pay for the same recall twice");
        Plugin.Logger.LogInfo("LOAN RECALL NATIVE CHECKS PASSED");
    }

    private static DataTeam FindOwner()
    {
        var main = GlobalValues.DataTeam;
        var teams = new[] { main, main.GetAcademyTeam() }.Where(team => team != null).ToArray();
        Plugin.Logger.LogInfo($"LOAN RECALL FIXTURE: {GlobalValues.CurrentDate.ToString("yyyy-MM-dd")}; " +
            string.Join(", ", teams.Select(team => $"{team.Id}={MarketBook.MayDealWhilePlaying(team.Id)}")));
        return teams.First(team =>
            team.GetAllPlayers().ToArray().Any(player => player.Contract is { IsContract: true, TypeContract: not TypeContract.LOAN }) &&
            MarketBook.MayDealWhilePlaying(team.Id) == MarketVerdict.Allowed && !DataTournaments.IsInCoreFreeze(team.Id));
    }

    private static DataTeam FindBorrower()
    {
        var teams = DataTeams.List;
        var count = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        return Enumerable.Range(0, count).Select(index => teams[index]).First(team => team != null && !team.IsDisbanded &&
            !Rules.IsPlayerTeam(team) && team.FullSquad.Count is > 4 and < 10 && !DataTournaments.IsInCoreFreeze(team.Id) &&
            MarketBook.MayDealWhilePlaying(team.Id) == MarketVerdict.Allowed);
    }

    private static DataPlayer StartLoan(DataTeam owner, DataTeam borrower)
    {
        var candidate = owner.GetAllPlayers().ToArray().First(player =>
            player.Contract is { IsContract: true, TypeContract: not TypeContract.LOAN } &&
            !DataOffers.HasAgreedPendingDeal(player));
        var offer = new ContractOffer(GlobalValues.CurrentDate, 12, candidate, borrower.Id,
            Math.Max(candidate.Salary, 2_000), 30_000, TypeContract.LOAN, 6) { TeamOutput = owner.Id };
        candidate.Contract.NewContract(offer);
        FeatureChecks.Check(candidate.TeamId == borrower.Id && candidate.Contract.LoanParentTeamId == owner.Id,
            "the isolated fixture contains a native outgoing player loan");
        return candidate;
    }
}
#endif
