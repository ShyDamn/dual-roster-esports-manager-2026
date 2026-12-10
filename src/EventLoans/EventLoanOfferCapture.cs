using HarmonyLib;

namespace DualRoster.EventLoans;

internal sealed class EventLoanOfferCapture
{
    private readonly EventLoanTerm _draft;
    private readonly ContractOffer? _previous;
    private readonly HashSet<OfferVersion> _transfers;
    private readonly HashSet<OfferVersion> _contracts;
    private readonly HashSet<OfferVersion> _booked;
    private readonly bool _standardTerm;

    internal EventLoanOfferCapture(EventLoanTerm draft, ContractOffer? previous, bool standardTerm = false)
    {
        _draft = draft;
        _previous = previous;
        _standardTerm = standardTerm;
        _transfers = Capture(DataOffers.TransferOffers);
        _contracts = Capture(DataOffers.ContractOffers);
        _booked = Capture(DataOffers.ContractTransfers);
    }

    internal bool Save()
    {
        var book = EventLoanBook.Active();
        if (book == null) return false;
        var created = Match(DataOffers.ContractTransfers, _booked) ?? Match(DataOffers.ContractOffers, _contracts) ??
            Match(DataOffers.TransferOffers, _transfers);
        if (created == null) return true;
        if (_standardTerm) return created.Id != _previous?.Id || book.Remove(_previous);
        var term = _draft with { OfferId = created.Id, Arrival = created.TransferDate.Ticks };
        return book.Save(term);
    }

    private HashSet<OfferVersion> Capture(Il2CppSystem.Collections.Generic.List<ContractOffer>? offers)
    {
        var versions = new HashSet<OfferVersion>();
        if (offers == null) return versions;
        foreach (var offer in offers)
            if (offer is { TypeContract: TypeContract.LOAN } && offer.UserId == _draft.PlayerId)
                versions.Add(OfferVersion.From(offer));
        return versions;
    }

    private ContractOffer? Match(Il2CppSystem.Collections.Generic.List<ContractOffer>? offers, HashSet<OfferVersion> before)
    {
        if (offers == null) return null;
        for (var index = offers.Count - 1; index >= 0; index--)
        {
            var offer = offers[index];
            if (offer is not { TypeContract: TypeContract.LOAN, Id.Length: > 0 } ||
                offer.UserId != _draft.PlayerId || !_standardTerm && offer.TransferDate.Ticks >= _draft.AgreedReturn ||
                EventLoanBook.EffectiveBorrower(offer) != _draft.BorrowerId || before.Contains(OfferVersion.From(offer))) continue;
            if (EventLoanBook.EffectiveOwner(offer) == _draft.OwnerId) return offer;
        }
        return null;
    }

    internal static EventLoanOfferCapture? Follow(ContractOffer? offer) =>
        EventLoanBook.Active()?.Find(offer) is { SignedStart: 0 } term ? new(term, offer) : null;

    private readonly record struct OfferVersion(string Id, long Created, long Arrival, int Round, int Points, int Fee, int Duration)
    {
        internal static OfferVersion From(ContractOffer offer) => new(offer.Id, offer.CreateDate.Ticks,
            offer.TransferDate.Ticks, offer.RoundNumber, offer.Points, offer.TransferPrice, offer.LoanDuration);
    }
}

[HarmonyPatch(typeof(ContractOfferPopup), nameof(ContractOfferPopup.CreateOffer))]
internal static class EventLoanContractNegotiationPatch
{
    private static void Prefix(ContractOfferPopup __instance, out EventLoanOfferCapture? __state)
    {
        __state = null;
        try { __state = EventLoanOfferCapture.Follow(__instance._offer); }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }

    private static void Postfix(EventLoanOfferCapture? __state)
    {
        if (__state == null) return;
        try { if (!__state.Save()) EventLoanOfferView.WarnSave(); }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }
}

[HarmonyPatch(typeof(TransferEmailActions), nameof(TransferEmailActions.Confirm))]
internal static class EventLoanAcceptPatch
{
    private static void Prefix(TransferEmailActions __instance, out EventLoanOfferCapture? __state)
    {
        __state = null;
        try { __state = EventLoanOfferCapture.Follow(__instance.Content?.ContractData); }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }

    private static void Postfix(EventLoanOfferCapture? __state)
    {
        if (__state == null) return;
        try { if (!__state.Save()) EventLoanOfferView.WarnSave(); }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }
}
