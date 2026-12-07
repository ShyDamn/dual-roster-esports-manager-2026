using System.Globalization;
using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster.StaffMarket;

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.ResolveOpeningFee))]
internal static class StaffOpeningFeePatch
{
    private static bool Prefix(DataUser user, TypeContract dealType, ref int __result)
    {
        if (dealType != TypeContract.FULLTIME || NativeStaffTerms.AsStaff(user) is not { } staff ||
            !NativeStaffTerms.HasExternalEmployer(staff)) return true;
        __result = NativeStaffTerms.AskingFee(staff, GlobalValues.CurrentDate);
        return false;
    }
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.Init))]
internal static class StaffPurchaseInitialFeePatch
{
    private static void Postfix(TransferOfferPopup __instance)
    {
        if (__instance._feeTxt == null || __instance._typeContract != TypeContract.FULLTIME ||
            NativeStaffTerms.AsStaff(__instance._user) is not { } staff ||
            !NativeStaffTerms.HasExternalEmployer(staff)) return;
        var fee = NativeStaffTerms.AskingFee(staff, GlobalValues.CurrentDate);
        __instance._fee = fee;
        __instance._feeTxt.SetTextWithoutNotify(fee.ToString(CultureInfo.InvariantCulture));
    }
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.RefreshDealWarning))]
internal static class StaffOfferPriceLabelPatch
{
    [HarmonyPriority(Priority.High)]
    private static void Postfix(TransferOfferPopup __instance)
    {
        if (__instance._tournamentWarningTxt == null || __instance._tournamentWarningContainer == null ||
            NativeStaffTerms.AsStaff(__instance._user) is not { } staff) return;

        var line = GetLine(__instance, staff);
        if (line == null) return;
        var existing = __instance._tournamentWarningContainer.activeSelf ? __instance._tournamentWarningTxt.text : "";
        if (!string.Equals(existing, line, StringComparison.Ordinal) &&
            !(existing?.EndsWith("\n" + line, StringComparison.Ordinal) ?? false))
            __instance._tournamentWarningTxt.text = string.IsNullOrWhiteSpace(existing) ? line : $"{existing}\n{line}";
        __instance._tournamentWarningContainer.SetActive(true);
    }

    private static string? GetLine(TransferOfferPopup popup, DataStaff staff)
    {
        if ((popup._isListingMode || popup._isUserSeller) && NativeStaffTerms.SaleHoldEnd(staff) is { } hold)
            return NativeStaffTerms.HoldMessage(hold);
        if (popup._isListingMode || popup._isUserSeller || popup._typeContract != TypeContract.FULLTIME ||
            !NativeStaffTerms.HasExternalEmployer(staff)) return null;

        var day = GlobalValues.CurrentDate;
        if (StaffLoyalty.ClubRefusesToPart(staff, day))
            return UiText.T("Клуб сейчас отказывается отпускать сотрудника.", "The club is unwilling to release this staff member.");
        var offer = popup._offer;
        var fee = offer is { CounterOffer: > 0 } && OfferResponseEngine.IsSellerQuoteBinding(offer.CounterOfferDate, day)
            ? offer.CounterOffer : NativeStaffTerms.AskingFee(staff, day);
        return UiText.T($"Клуб просит {UiText.Money(fee)} за выкуп.", $"The club is asking {UiText.Money(fee)} for the buyout.");
    }
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.CreateTransferOffer))]
internal static class StaffSubmittedQuotePatch
{
    private readonly record struct QuoteSubmission(int ExistingCount, int Ask, string UserId);

    private static void Prefix(DataUser player, TypeContract typeContract, int fee, out QuoteSubmission __state)
    {
        __state = default;
        if (typeContract != TypeContract.FULLTIME || NativeStaffTerms.AsStaff(player) is not { } staff ||
            !NativeStaffTerms.HasExternalEmployer(staff)) return;
        var day = GlobalValues.CurrentDate;
        if (StaffLoyalty.ClubRefusesToPart(staff, day)) return;
        var ask = NativeStaffTerms.AskingFee(staff, day);
        if (ask <= 0 || fee < ask || DataOffers.TransferOffers == null) return;
        __state = new QuoteSubmission(DataOffers.TransferOffers.Count, ask, staff.Id);
    }

    private static void Postfix(int fee, QuoteSubmission __state)
    {
        if (__state.Ask <= 0 || DataOffers.TransferOffers == null) return;
        var offers = DataOffers.TransferOffers;
        for (var index = __state.ExistingCount; index < offers.Count; index++)
        {
            var offer = offers[index];
            if (offer is not { CounterOffer: 0 } || offer.UserId != __state.UserId ||
                offer.TransferPrice != fee || !NativeStaffTerms.IsOwned(offer.TeamInput)) continue;
            // Keep the terms in the native binding-quote fields so the normal
            // seller acceptance and budget settlement consume the same fee.
            offer.CounterOffer = __state.Ask;
            offer.CounterOfferDate = GlobalValues.CurrentDate;
        }
    }
}

[HarmonyPatch(typeof(EmailTransferContent), nameof(EmailTransferContent.Init))]
internal static class StaffTransferEmailFeePatch
{
    private static void Postfix(EmailTransferContent __instance, ContractOffer offer)
    {
        if (__instance._fee == null || offer == null || NativeStaffTerms.AsStaff(offer.ResolveUser()) == null) return;
        var counter = NativeStaffTerms.IsOwned(offer.TeamInput) && offer.IsActiveNegolations && offer.Points < 5 &&
            offer.CounterOffer > offer.TransferPrice &&
            OfferResponseEngine.IsSellerQuoteBinding(offer.CounterOfferDate, GlobalValues.CurrentDate);
        var fee = UiText.Money(counter ? offer.CounterOffer : offer.TransferPrice);
        __instance._fee.text = counter ? UiText.T($"Запрос клуба: {fee}", $"Club asking price: {fee}")
            : UiText.T($"Сумма трансфера: {fee}", $"Transfer fee: {fee}");
    }
}

[HarmonyPatch(typeof(ContractOfferPopup), nameof(ContractOfferPopup.InitAfterTransfer))]
internal static class StaffContractTransferFeePatch
{
    private static void Postfix(ContractOfferPopup __instance, TransferOfferContent email)
    {
        var offer = email?.ContractData;
        if (offer == null || NativeStaffTerms.AsStaff(offer.ResolveUser()) == null || __instance._typeContractTxt == null)
            return;
        var fee = UiText.Money(offer.TransferPrice);
        __instance._typeContractTxt.text += UiText.T($" · выкуп {fee}", $" · buyout {fee}");
    }
}

[HarmonyPatch(typeof(ContractOfferPopup), nameof(ContractOfferPopup.Init))]
internal static class StaffFreeHiringFeePatch
{
    private static void Postfix(ContractOfferPopup __instance, DataUser player)
    {
        if (NativeStaffTerms.AsStaff(player) == null || !ContractOfferPopup.IsFreeAgent(player) ||
            __instance._typeContractTxt == null) return;
        __instance._typeContractTxt.text += UiText.T(" · без выкупа", " · free transfer");
    }
}
