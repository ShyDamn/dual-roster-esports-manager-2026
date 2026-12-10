using DualRoster.Shared;
using HarmonyLib;
using MenuItems = Il2CppSystem.Collections.Generic.List<UserContextMenuItem>;

namespace DualRoster.LoanRecall;

internal static class NativeLoanRecall
{
    private const int SquadCapacity = 10;

    internal static UserContextMenuItem? MenuItem(DataPlayer? player)
    {
        if (OfferFor(player) is not { } offer) return null;
        return new UserContextMenuItem
        {
            Label = UiText.T($"Отозвать из аренды · ${offer.Fee:N0}", $"Recall from loan · ${offer.Fee:N0}"),
            Enabled = true,
            IsDestructive = true,
            OnClick = (Action)(() => Open(offer))
        };
    }

    private static RecallOffer? OfferFor(DataPlayer? player)
    {
        if (player is not { Retired: false, Contract: { IsContract: true, TypeContract: TypeContract.LOAN } contract } ||
            string.IsNullOrEmpty(player.TeamId) || contract.EndDate.Ticks <= GlobalValues.CurrentDate.Ticks) return null;
        var ownerId = LoanEngine.ResolveLoanParentId(contract);
        if (string.IsNullOrEmpty(ownerId) || ownerId == player.TeamId ||
            DataTeams.Get(ownerId) is not { IsDisbanded: false } owner || !Rules.IsPlayerTeam(owner)) return null;

        var fee = LoanCompensation.Fee(contract.LoanEarlyReturnPenaltySum(), player.Salary,
            contract.EndDate.Ticks - GlobalValues.CurrentDate.Ticks);
        return new RecallOffer(SlotController.CurrentSlot, player.Id, owner.Id, player.TeamId,
            contract.StartDate.Ticks, contract.EndDate.Ticks, fee);
    }

    private static void Open(RecallOffer offer)
    {
        if (Resolve(offer, out var recall) is { } issue)
        {
            Notify(issue);
            return;
        }
        var text = UiText.T(
            $"Вернуть {recall!.Player.Nick} из {recall.Borrower.Name} в {recall.Owner.Name}? Компенсация клубу составит ${offer.Fee:N0} из трансферного бюджета.",
            $"Recall {recall!.Player.Nick} from {recall.Borrower.Name} to {recall.Owner.Name}? The club will receive ${offer.Fee:N0} from your transfer budget.");
        PopupCreator.Instance.ShowConfirmation(Title(), text, (Action)(() => Confirm(offer)));
    }

    private static void Confirm(RecallOffer offer)
    {
        if (Resolve(offer, out var recall) is { } issue)
        {
            Notify(issue);
            return;
        }

        if (!LoanEngine.ProcessLoanReturn(recall!.Player) || recall.Player.TeamId != offer.OwnerId ||
            recall.Player.Contract?.TypeContract == TypeContract.LOAN)
        {
            Notify(UiText.T("Игра не смогла вернуть игрока. Проверь состав и попробуй ещё раз.",
                "The game could not return this player. Check the roster and try again."));
            return;
        }

        var reference = UiText.T($"Досрочный отзыв из аренды · {recall.Player.Nick}",
            $"Early loan recall · {recall.Player.Nick}");
        Post(recall.Finances, recall.OwnerLedger, -offer.Fee, reference);
        if (recall.BorrowerLedger != null)
            Post(recall.Finances, recall.BorrowerLedger, offer.Fee, reference);
        else
            recall.Borrower.TransferBudget += offer.Fee;
        PopupCreator.Instance.ShowNotification(Title(), UiText.T(
            $"{recall.Player.Nick} вернулся в {recall.Owner.Name}. Выплачено ${offer.Fee:N0}.",
            $"{recall.Player.Nick} returned to {recall.Owner.Name}. Compensation paid: ${offer.Fee:N0}."));
    }

    private static string? Resolve(RecallOffer offer, out Recall? recall)
    {
        recall = null;
        var player = DataPlayers.Get(offer.PlayerId);
        if (OfferFor(player) != offer || DataTeams.Get(offer.OwnerId) is not { } owner ||
            DataTeams.Get(offer.BorrowerId) is not { IsDisbanded: false } borrower)
            return UiText.T("Аренда или её условия изменились. Открой меню игрока заново.",
                "The loan or its terms changed. Reopen the player's menu.");
        if (owner.FullSquad.Count >= SquadCapacity)
            return UiText.T("Освободи место в составе, чтобы вернуть игрока.", "Free a roster slot to recall the player.");
        if (DataOffers.HasAgreedPendingDeal(player))
            return UiText.T("По игроку уже согласована сделка. Дождись её завершения.", "A deal for this player is already agreed.");
        if (LoanEngine.ReturnHeldByTournament(player) != null || LoanEngine.ReturnHeldByPreMajorFreeze(player) ||
            MarketBook.MayDealWhilePlaying(owner.Id) != MarketVerdict.Allowed ||
            MarketBook.MayDealWhilePlaying(borrower.Id) != MarketVerdict.Allowed)
            return UiText.T("Состав заблокирован турниром. Повтори отзыв после его окончания.",
                "A tournament has locked a roster. Try again after the event.");

        var ownerLedger = DataFinances.LedgerOfUserSquad(owner);
        var borrowerLedger = Rules.IsPlayerTeam(borrower) ? DataFinances.LedgerOfUserSquad(borrower) : null;
        var finances = FinancesEventEngine.Instance;
        if (finances == null || ownerLedger?.Transactions == null ||
            (Rules.IsPlayerTeam(borrower) && borrowerLedger?.Transactions == null))
            return UiText.T("Трансферный бюджет недоступен.", "The transfer budget is unavailable.");
        if (ownerLedger.TransferBudget < offer.Fee)
            return UiText.T("В трансферном бюджете не хватает средств.", "There is not enough in the transfer budget.");
        if ((long)(borrowerLedger?.TransferBudget ?? borrower.TransferBudget) + offer.Fee > int.MaxValue)
            return UiText.T("Компенсация превышает лимит бюджета клуба.", "The compensation exceeds the club's budget limit.");

        recall = new Recall(player!, owner, borrower, ownerLedger, borrowerLedger, finances);
        return null;
    }

    private static void Post(FinancesEventEngine finances, BudgetLedger ledger, int amount, string reference)
    {
        if (finances.GetBudgetTypeByFinance(FinanceType.LOAN) == BudgetType.TRANSFER)
        {
            finances.FinanceOperation(amount, FinanceType.LOAN, reference, ledger);
            return;
        }
        var transaction = new DataTransaction(amount, FinanceType.LOAN, BudgetType.TRANSFER, reference, ledger.Transactions);
        ledger.Add(BudgetType.TRANSFER, amount);
        ledger.Transactions.Add(transaction);
    }

    private static string Title() => UiText.T("Отзыв из аренды", "Loan recall");
    private static void Notify(string message) => PopupCreator.Instance.ShowInfoPopup(Title(), message);

    private sealed record RecallOffer(string Slot, string PlayerId, string OwnerId, string BorrowerId, long Start, long End, int Fee);
    private sealed record Recall(DataPlayer Player, DataTeam Owner, DataTeam Borrower, BudgetLedger OwnerLedger,
        BudgetLedger? BorrowerLedger, FinancesEventEngine Finances);
}

[HarmonyPatch(typeof(UserContextMenuBuilder), nameof(UserContextMenuBuilder.BuildItems))]
internal static class LoanRecallContextMenuPatch
{
    private static void Postfix(DataUser __0, MenuItems __result)
    {
        if (__result == null) return;
        try
        {
            if (NativeLoanRecall.MenuItem(__0?.TryCast<DataPlayer>()) is { } item)
                __result.Add(item);
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"Loan recall menu item was unavailable: {error.Message}");
        }
    }
}
