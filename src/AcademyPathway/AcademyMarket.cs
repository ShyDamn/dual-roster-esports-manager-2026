using DualRoster.ClubManagement;
using DualRoster.RosterRules;
using DualRoster.Shared;
using PlayerIds = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.AcademyPathway;

internal sealed record BundleOffer(AcademyListing Listing, DataTeam Buyer);

internal static class AcademyMarket
{
    private const int MinimumStarters = 5;
    // ContractEngine.CheckFullSquad uses ten players in the supported game build.
    private const int MaximumSquad = 10;

    internal static string? PromotionBlock(DataTeam academy, DataTeam main, DataPlayer player)
    {
        if (!main.IsOwnAcademyTeam(academy) || player.TeamId != academy.Id || !CanMove(player))
            return UiText.T("Игрок недоступен для повышения.", "The player is unavailable for promotion.");
        if (academy.FullSquad.Count <= MinimumStarters)
            return UiText.T("В академии должны остаться пять игроков.", "Five players must remain in the academy.");
        if (main.FullSquad.Count >= MaximumSquad)
            return UiText.T("Заявка основы заполнена.", "The main roster is full.");
        if (TournamentRosterRuleService.AnyCommittedEventBlocks(academy, player.Id))
            return UiText.T("Игрок закреплён в турнирной заявке академии.", "The player is locked into an academy tournament entry.");
        if (!CanChangeRoster(main) || !CanChangeRoster(academy))
            return UiText.T("Повышение доступно после завершения турниров обоих составов.", "Promotion is available after both rosters finish their events.");
        if (DataFinances.Club.WageBudget < player.Contract.Salary)
            return UiText.T("Фонда зарплаты основы не хватает.", "The main roster wage budget is insufficient.");
        return null;
    }

    internal static string? Promote(DataTeam academy, DataTeam main, DataPlayer player)
    {
        var block = PromotionBlock(academy, main, player);
        if (block != null) return block;
        var source = new SquadSnapshot(academy);
        var destination = new SquadSnapshot(main);
        try
        {
            Move(academy, main, player);
            if (destination.Starters.Count >= MinimumStarters)
            {
                main.MainSquad = destination.Starters;
                main.RaiseMainSquadChanged();
            }
            return null;
        }
        catch
        {
            Restore(academy, main, player);
            source.Restore(academy);
            destination.Restore(main);
            throw;
        }
    }

    internal static DataPlayer[] Starters(DataTeam academy)
    {
        var native = academy.GetMainSquadPlayers();
        return Enumerable.Range(0, native.Count).Select(i => native[i]).Where(x => x != null).ToArray();
    }

    internal static DataStaff? Coach(DataTeam academy) => DataStaffs.GetByRoleAndTeam(StaffRole.Coach, academy.Id);

    internal static string? List(DataTeam academy)
    {
        var state = PathwayBook.Read(academy);
        if (state == null) return Recruitment.StorageError;
        if (state.Listing is { } active && active.ExpiresOn >= AcademyOperations.Today && !IsSettled(active))
            return UiText.T("Пятёрка уже выставлена на продажу.", "There is already an active roster listing.");
        if (!CanChangeRoster(academy))
            return UiText.T("Сначала завершите текущий турнир академии.", "The academy must finish its current event first.");
        var players = Starters(academy);
        var coach = Coach(academy);
        if (coach == null || !CanMove(coach) || players.Length != MinimumStarters || players.Any(x => !CanMove(x)))
            return UiText.T("Для продажи нужны пять игроков и тренер с действующими контрактами.", "A sale needs five contracted starters and a contracted coach.");
        if (players.Any(x => TournamentRosterRuleService.AnyCommittedEventBlocks(academy, x.Id)))
            return UiText.T("Состав закреплён в турнирной заявке.", "The roster is locked into a tournament entry.");
        var nativeEstimate = (long)RosterBuyout.CalculatePrice(academy) + Math.Max(0, coach.TransferCost);
        if (nativeEstimate <= 0 || nativeEstimate > int.MaxValue)
            return UiText.T("Штатная оценка состава недоступна.", "The native roster valuation is unavailable.");
        var listing = new AcademyListing(Guid.NewGuid().ToString("N"), academy.Id, players.Select(x => x.Id).ToArray(), coach.Id,
            (int)nativeEstimate, AcademyOperations.Today);
        return PathwayBook.Write(state with { Listing = listing }) ? null : Recruitment.StorageError;
    }

    internal static string? Withdraw(DataTeam academy)
    {
        var state = PathwayBook.Read(academy);
        if (state == null) return Recruitment.StorageError;
        if (state.Listing is { } listing && IsSettled(listing)) return null;
        return PathwayBook.Write(state with { Listing = null }) ? null : Recruitment.StorageError;
    }

    internal static bool IsSettled(AcademyListing listing)
    {
        var transactions = DataFinances.Academy?.Transactions;
        if (transactions == null) return false;
        for (var i = transactions.Count - 1; i >= 0; i--)
            if (transactions[i].Description == SaleReference(listing) && transactions[i].Amount == listing.Price) return true;
        return false;
    }

    internal static IReadOnlyList<BundleOffer> Offers(DataTeam academy, AcademyListing listing)
    {
        if (!TryMembers(academy, listing, out var players, out var coach)) return Array.Empty<BundleOffer>();
        var teams = DataTeams.List;
        var count = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        return Enumerable.Range(0, count).Select(i => teams[i]).Where(team => CanBuy(listing, team, players, coach))
            .OrderByDescending(team => team.ERS).ThenBy(team => team.Id, StringComparer.Ordinal)
            .Take(4).Select(team => new BundleOffer(listing, team)).ToArray();
    }

    internal static string? Accept(DataTeam academy, BundleOffer offer)
    {
        var listing = PathwayBook.Read(academy)?.Listing;
        if (listing == null || listing.Id != offer.Listing.Id || !TryMembers(academy, listing, out var players, out var coach)
            || !CanBuy(listing, offer.Buyer, players, coach))
            return UiText.T("Условия предложения изменились. Обнови список покупателей.", "Offer conditions changed. Refresh the buyer list.");
        var ledger = DataFinances.Academy;
        var finances = FinancesEventEngine.Instance;
        if (ledger == null || finances == null)
            return UiText.T("Кошелёк академии недоступен.", "The academy wallet is unavailable.");
        var basket = finances.GetBudgetTypeByFinance(FinanceType.ACADEMY_TRANSFER);
        if ((long)ledger.Get(basket) + listing.Price > int.MaxValue || (long)ledger.TotalBudget + listing.Price > int.MaxValue)
            return UiText.T("Эта сумма превышает лимит бюджета.", "The payment exceeds the native wallet limit.");

        var buyer = offer.Buyer;
        var source = new SquadSnapshot(academy);
        var target = new SquadSnapshot(buyer);
        var buyerBudget = buyer.TransferBudget;
        var members = players.Cast<DataUser>().Append(coach).ToArray();
        var moved = new List<DataUser>(members.Length);
        try
        {
            foreach (var user in members)
            {
                moved.Add(user);
                Move(academy, buyer, user);
            }
            var lineup = new PlayerIds();
            foreach (var id in listing.Players) lineup.Add(id);
            buyer.MainSquad = lineup;
            buyer.RaiseMainSquadChanged();
            buyer.TransferBudget = buyerBudget - listing.Price;
            finances.FinanceOperation(listing.Price, FinanceType.ACADEMY_TRANSFER, SaleReference(listing), ledger);
            if (!IsSettled(listing)) throw new InvalidOperationException("Academy sale did not post a native receipt.");
            return null;
        }
        catch
        {
            if (IsSettled(listing)) return null;
            buyer.TransferBudget = buyerBudget;
            foreach (var user in moved.AsEnumerable().Reverse()) Restore(academy, buyer, user);
            source.Restore(academy);
            target.Restore(buyer);
            throw;
        }
    }

    private static bool TryMembers(DataTeam academy, AcademyListing listing, out DataPlayer[] players, out DataStaff coach)
    {
        players = Starters(academy);
        coach = Coach(academy)!;
        return academy.Id == listing.TeamId && listing.CanReceiveOffers(AcademyOperations.Today) && !IsSettled(listing) &&
            CanChangeRoster(academy) && coach != null && CanMove(coach) &&
            players.All(x => CanMove(x) && !TournamentRosterRuleService.AnyCommittedEventBlocks(academy, x.Id)) &&
            listing.HasIdenticalMembers(players.Select(p => p.Id), coach.Id);
    }

    private static bool CanBuy(AcademyListing listing, DataTeam? buyer, DataPlayer[] players, DataStaff coach)
    {
        if (buyer == null || buyer.IsAcademy || buyer.IsDisbanded || Rules.IsPlayerTeam(buyer) || buyer.FullSquad == null || buyer.MainSquad == null ||
            buyer.FullSquad.Count + players.Length > MaximumSquad || buyer.TransferBudget < listing.Price ||
            DataStaffs.GetByRoleAndTeam(StaffRole.Coach, buyer.Id) != null || !CanChangeRoster(buyer)) return false;
        return buyer.WageBudget >= players.Sum(p => (long)p.Contract.Salary) + coach.Contract.Salary &&
            players.All(p => MarketBook.MayJoinByGender(p, buyer) == MarketVerdict.Allowed) &&
            MarketBook.MayTakeCoreGroupBeforeBigEvent(buyer, buyer.MainSquad.Cast<Il2CppSystem.Collections.Generic.IEnumerable<string>>()) == MarketVerdict.Allowed;
    }

    private static bool CanChangeRoster(DataTeam team) => !DataTournaments.TryGetTeamActiveTournament(team.Id, out _) &&
        MarketBook.MayDealWhilePlaying(team.Id) == MarketVerdict.Allowed;

    private static bool CanMove(DataUser user) => user.Contract?.IsContract == true && !ContractEngine.IsOnLoan(user) &&
        user is not DataPlayer { Retired: true } && user.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active && !DataOffers.HasAgreedPendingDeal(user);

    private static string SaleReference(AcademyListing listing) => "Dual Roster · Academy roster sale · " + listing.Id;

    private static void Move(DataTeam from, DataTeam to, DataUser user)
    {
        from.RemoveUser(user);
        to.AddUser(user);
        if (user.TeamId != to.Id) throw new InvalidOperationException($"The native roster move failed for {user.Id}.");
    }

    private static void Restore(DataTeam from, DataTeam to, DataUser user)
    {
        if (user.TeamId == to.Id) to.RemoveUser(user);
        if (user.TeamId != from.Id) from.AddUser(user);
    }

    private sealed class SquadSnapshot
    {
        internal PlayerIds Starters { get; }

        internal SquadSnapshot(DataTeam team)
        {
            Starters = new PlayerIds();
            foreach (var id in team.MainSquad) Starters.Add(id);
        }

        internal void Restore(DataTeam team)
        {
            team.MainSquad = Starters;
            team.RaiseMainSquadChanged();
        }
    }
}
