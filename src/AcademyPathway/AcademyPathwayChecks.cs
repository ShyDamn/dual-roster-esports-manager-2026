#if DUALROSTER_TESTING
using System.Text.Json;
using DualRoster.ClubManagement;
using UnityEngine;

namespace DualRoster.AcademyPathway;

internal static class AcademyPathwayChecks
{
    private static string EvidencePath => Path.Combine(MessagePackStorage.PATH, "academy-pathway-expected.json");
    private sealed record Expected(string Candidate, string Promoted, string Buyer, string[] Starters, string Coach, int SellerBalance, int BuyerBalance);

    internal static void Run()
    {
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        FeatureChecks.Check(academy != null, "academy pipeline fixture has an academy");
        FeatureChecks.Check(DualRoster.NativeAcademyAccessPolicy.CanManageAcademy(main.Id, main.Id, academy.Id),
            "native academy actions are available on the player's own main squad");
        FeatureChecks.Check(DualRoster.NativeAcademyAccessPolicy.CanManageAcademy(academy.Id, main.Id, academy.Id),
            "native academy actions are available after GoToAcademy selects the owned academy page");
        FeatureChecks.Check(!DualRoster.NativeAcademyAccessPolicy.CanManageAcademy("rival", main.Id, academy.Id),
            "native academy actions are hidden on another club's squad");
        FeatureChecks.Check(!DualRoster.NativeAcademyAccessPolicy.CanManageAcademy(main.Id, main.Id, null),
            "native academy actions require an academy that belongs to the club");
        FeatureChecks.Check(DualRoster.NativeAcademyAccessPolicy.CanOpenYouthReport(true, main.Id) &&
            !DualRoster.NativeAcademyAccessPolicy.CanOpenYouthReport(false, main.Id) &&
            !DualRoster.NativeAcademyAccessPolicy.CanOpenYouthReport(true, null),
            "youth report is restricted to the player scouting tab and career");
        FeatureChecks.FreeRosters(main, academy);
        var candidates = DataPlayers.List;
        var count = candidates.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        var youth = Enumerable.Range(0, count).Select(i => candidates[i]).First(p => Recruitment.Eligible(p, academy));
        FeatureChecks.Check(Recruitment.Open(academy) == null, "opens intake in the native career");
        FeatureChecks.Check(Recruitment.Applicants(academy, PathwayBook.Read(academy)!).Count > 0, "intake finds existing eligible game players");
        FeatureChecks.Check(Recruitment.Invite(academy, youth) == null && Recruitment.Invite(academy, youth) != null, "invites a free prospect exactly once");
        var trial = PathwayBook.Read(academy)!.Trials.Single();
        FeatureChecks.Check(trial.PlayerId == youth.Id && trial.State(AcademyOperations.Today, true) == TrialState.InProgress, "active trial state is stored per career");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(14);
        FeatureChecks.Check(trial.State(AcademyOperations.Today, true) == TrialState.Ready, "trial matures only after 14 days");
        FeatureChecks.Check(Recruitment.OpenContract(academy, youth, () => { }) == null, "completed trial reaches the game's contract popup");
        var contractPopup = Resources.FindObjectsOfTypeAll<ContractOfferPopup>()
            .FirstOrDefault(popup => popup != null && popup.gameObject.activeInHierarchy && popup._user?.Id == youth.Id);
        FeatureChecks.Check(contractPopup?.IsAcademyDestinationChosen() == true, "native contract popup selects the academy as the destination");

        var reserve = Enumerable.Range(0, count).Select(i => candidates[i]).First(p => p != null && p.Id != youth.Id && !p.Retired &&
            string.IsNullOrEmpty(p.TeamId) && MarketBook.MayJoinByGender(p, main) == MarketVerdict.Allowed);
        var academyPlayers = AcademyMarket.Starters(academy).Select(x => x.Id).ToArray();
        academy.AddUser(reserve);
        reserve.Contract.IsContract = true;
        reserve.Contract.EndDate = GlobalValues.CurrentDate.AddYears(1);
        reserve.Contract.Salary = 1000;
        Active(reserve);
        academy.MainSquad = NativeIds(academyPlayers);
        DataFinances.Club.WageBudget = Math.Max(DataFinances.Club.WageBudget, 1000);
        var mainStarters = AcademyMarket.Starters(main).Select(x => x.Id).ToArray();
        var promotion = AcademyMarket.Promote(academy, main, reserve);
        FeatureChecks.Check(promotion == null && reserve.TeamId == main.Id && reserve.Contract.Salary == 1000,
            "promotion transfers the actual player and contract: " + promotion);
        FeatureChecks.Check(AcademyMarket.Starters(main).Select(x => x.Id).SequenceEqual(mainStarters), "promotion preserves the starting five");

        var coach = AcademyMarket.Coach(academy) ?? DataStaffs.GetByRoleAndTeam(StaffRole.Coach, main.Id);
        if (coach == null) DataStaffs.TryGetFreeByRole(StaffRole.Coach, out coach);
        FeatureChecks.Check(coach != null, "fixture can assign an academy coach");
        if (coach.TeamId != academy.Id)
        {
            if (!string.IsNullOrEmpty(coach.TeamId)) DataTeams.Get(coach.TeamId)?.RemoveUser(coach);
            academy.AddUser(coach);
        }
        coach.Contract.IsContract = true;
        coach.Contract.EndDate = GlobalValues.CurrentDate.AddYears(1);
        Active(coach);
        foreach (var player in AcademyMarket.Starters(academy))
        {
            player.Contract.IsContract = true;
            Active(player);
        }
        var listError = AcademyMarket.List(academy);
        FeatureChecks.Check(listError == null, "native starter valuations produce a bundle listing: " + listError);
        var listing = PathwayBook.Read(academy)!.Listing!;
        FeatureChecks.Check(AcademyMarket.Offers(academy, listing).Count == 0, "listing has a one-week market window before offers");
        GlobalValues.CurrentDate = GlobalValues.CurrentDate.AddDays(7);
        var teams = DataTeams.List;
        var teamCount = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        var buyer = Enumerable.Range(0, teamCount).Select(i => teams[i]).First(x => x != null && x.FullSquad?.Count == 5 &&
            !Rules.IsPlayerTeam(x) && !x.IsAcademy && !x.IsDisbanded && x.IsFemale == academy.IsFemale &&
            !DataTournaments.TryGetTeamActiveTournament(x.Id, out _) && MarketBook.MayDealWhilePlaying(x.Id) == MarketVerdict.Allowed);
        var ownCoach = AcademyMarket.Coach(buyer);
        if (ownCoach != null) buyer.RemoveUser(ownCoach);
        buyer.TransferBudget = Math.Max(listing.Price, buyer.TransferBudget);
        buyer.WageBudget = 50_000_000;
        var sale = new BundleOffer(listing, buyer);
        var sellerBefore = DataFinances.Academy.TotalBudget;
        var buyerBefore = buyer.TransferBudget;
        var saleError = AcademyMarket.Accept(academy, sale);
        FeatureChecks.Check(saleError == null, "accepts an eligible bundle offer: " + saleError);
        FeatureChecks.Check(listing.Players.All(id => DataPlayers.Get(id).TeamId == buyer.Id) && coach.TeamId == buyer.Id &&
            AcademyMarket.Starters(buyer).Select(x => x.Id).SequenceEqual(listing.Players), "buyer acquires the actual five and their coach");
        FeatureChecks.Check(DataFinances.Academy.TotalBudget == sellerBefore + listing.Price &&
            buyer.TransferBudget == buyerBefore - listing.Price && AcademyMarket.IsSettled(listing), "bundle fee is a balanced native transaction");
        FeatureChecks.Check(AcademyMarket.Accept(academy, sale) != null && DataFinances.Academy.TotalBudget == sellerBefore + listing.Price,
            "sale is idempotent on retry");
        File.WriteAllText(EvidencePath, JsonSerializer.Serialize(new Expected(youth.Id, reserve.Id, buyer.Id, listing.Players, coach.Id,
            DataFinances.Academy.TotalBudget, buyer.TransferBudget)));
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Plugin.Logger.LogInfo("ACADEMY PATHWAY CHECKS PASSED");
    }

    internal static void Reload()
    {
        var expected = JsonSerializer.Deserialize<Expected>(File.ReadAllText(EvidencePath))!;
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        var book = PathwayBook.Read(academy);
        FeatureChecks.Check(book?.Trials.Single().PlayerId == expected.Candidate && book.Listing != null && AcademyMarket.IsSettled(book.Listing),
            "the trial and native sale receipt survive reload");
        FeatureChecks.Check(DataPlayers.Get(expected.Promoted).TeamId == main.Id &&
            expected.Starters.All(id => DataPlayers.Get(id).TeamId == expected.Buyer) &&
            DataStaffs.Get(expected.Coach).TeamId == expected.Buyer, "promotion, five players, and coach keep their new teams");
        FeatureChecks.Check(DataFinances.Academy.TotalBudget == expected.SellerBalance &&
            DataTeams.Get(expected.Buyer).TransferBudget == expected.BuyerBalance, "both balances survive reload without a second payment");
        Plugin.Logger.LogInfo("ACADEMY PATHWAY RELOAD PASSED");
    }

    private static void Active(DataUser user) => user.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);

    private static Il2CppSystem.Collections.Generic.List<string> NativeIds(IEnumerable<string> ids)
    {
        var list = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var id in ids) list.Add(id);
        return list;
    }
}
#endif
