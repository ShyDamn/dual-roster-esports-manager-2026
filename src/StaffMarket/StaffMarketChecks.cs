#if DUALROSTER_TESTING
using System.Globalization;
using DualRoster.Shared;

namespace DualRoster.StaffMarket;

internal static class StaffMarketChecks
{
    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "staff market check uses an isolated native save");
        CheckResaleHold();
        CheckNativeQuote();
        Plugin.Logger.LogInfo("STAFF MARKET NATIVE CHECKS PASSED");
    }

    private static void CheckResaleHold()
    {
        var club = GlobalValues.DataTeam;
        var today = GlobalValues.CurrentDate;
        var free = DataStaffs.Get("Kuben");
        var paid = DataStaffs.Get("nawrot");
        FeatureChecks.Check(club.Id == "Phantom" && free?.TeamId == club.Id && paid?.TeamId == club.Id,
            "the copied Phantom career supplies a free signing and a paid acquisition");
        var freeArrival = free!.Contract.History[0];
        var boughtArrival = paid!.Contract.History[0];
        FeatureChecks.Check(string.IsNullOrEmpty(freeArrival.TeamOutput) && freeArrival.TransferPrice == 0 &&
            !string.IsNullOrEmpty(boughtArrival.TeamOutput) && boughtArrival.TransferPrice > 0,
            "the copied contracts retain different acquisition sources");
        var savedFreeDate = freeArrival.TransferDate;
        var savedBoughtDate = boughtArrival.TransferDate;
        try
        {
            freeArrival.TransferDate = boughtArrival.TransferDate = today.AddDays(-30);
            FeatureChecks.Check(NativeStaffTerms.SaleHoldEnd(free) == new DateTime(today.Ticks).Date.AddDays(60) &&
                NativeStaffTerms.SaleHoldEnd(paid) == null, "the sale hold applies only to the recent native free-agent hire");
            FeatureChecks.Check(!TransferOfferPopup.ListUserOnTransferList(free, 50_000, TypeContract.FULLTIME, today.AddDays(4), 0),
                "the native transfer list rejects a one-month free-agent flip");
            var offersBefore = DataOffers.TransferOffers.Count;
            ContractEngine.Instance.CreateAIOfferToUserStaff(DataTeams.Get(boughtArrival.TeamOutput), free, 50_000);
            FeatureChecks.Check(DataOffers.TransferOffers.Count == offersBefore, "the native AI buyer cannot make an early buyout offer");
            freeArrival.TransferDate = today.AddDays(-90);
            FeatureChecks.Check(NativeStaffTerms.SaleHoldEnd(free) == null &&
                TransferOfferPopup.ListUserOnTransferList(free, 25_000, TypeContract.FULLTIME, today.AddDays(4), 0),
                "ordinary native listing resumes after the hold");
        }
        finally
        {
            freeArrival.TransferDate = savedFreeDate;
            boughtArrival.TransferDate = savedBoughtDate;
        }
    }

    private static void CheckNativeQuote()
    {
        var day = GlobalValues.CurrentDate;
        var roster = DataStaffs.List;
        var count = roster.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataStaff>>().Count;
        var staff = Enumerable.Range(0, count).Select(index => roster[index]).First(candidate => candidate != null &&
            CountrySpellings.SameCountry(candidate.Country, "Poland") && NativeStaffTerms.HasExternalEmployer(candidate) &&
            candidate.Contract is { IsContract: true } contract && contract.StartDate.Ticks < day.AddDays(-90).Ticks &&
            contract.EndDate.Ticks > day.AddDays(30).Ticks && !StaffLoyalty.ClubRefusesToPart(candidate, day) &&
            NativeStaffTerms.AskingFee(candidate, day) > 0 && !DataOffers.HasActiveNegotiations(candidate));
        var asking = NativeStaffTerms.AskingFee(staff, day);
        FeatureChecks.Check(TransferOfferPopup.ResolveOpeningFee(staff, TypeContract.FULLTIME, 0, null!) == asking,
            "the purchase opens at the exact native seller ask");

        var popup = PopupCreator.Instance._popupTransferOffer;
        popup.gameObject.SetActive(true);
        popup.Init(staff, null!);
        popup.RefreshDealWarning();
        FeatureChecks.Check(popup._feeTxt.text == asking.ToString(CultureInfo.InvariantCulture) &&
            popup._tournamentWarningContainer.activeSelf && popup._tournamentWarningTxt.text.Contains(UiText.Money(asking)),
            "the stock purchase shows and prefills the exact fee before confirmation");
        var pendingBefore = DataOffers.TransferOffers.Count;
        ContractEngine.Instance.CreateTransferOffer(staff, TypeContract.FULLTIME, 0, asking, day.AddDays(7));
        var pending = DataOffers.TransferOffers;
        var quote = Enumerable.Range(pendingBefore, pending.Count - pendingBefore).Select(index => pending[index])
            .SingleOrDefault(offer => offer.UserId == staff.Id);
        FeatureChecks.Check(quote != null && quote.TransferPrice == asking && quote.CounterOffer == asking &&
            quote.CounterOfferDate.Ticks == day.Ticks, "the native offer stores the displayed amount as a binding seller quote");
        OfferResponseEngine.CreateSigningTransferEmail(ContractEngine.Instance, quote!);
        FeatureChecks.Check(quote!.TransferPrice == asking && quote.Points >= 5 && quote.IsActiveNegolations,
            "the native seller approves the displayed fee and carries it forward to personal terms");
        var contract = PopupCreator.Instance._popupContractOffer;
        contract.gameObject.SetActive(true);
        contract.InitAfterTransfer(new TransferOfferContent(quote));
        FeatureChecks.Check(contract._typeContractTxt.text.Contains(UiText.Money(asking)),
            "the final native contract screen repeats the approved buyout");
        Plugin.Logger.LogInfo($"NATIVE STAFF BUYOUT: {asking}; staff={staff.Id}; club={staff.TeamId}.");
    }
}
#endif
