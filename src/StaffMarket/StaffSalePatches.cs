using HarmonyLib;

namespace DualRoster.StaffMarket;

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.ListUserOnTransferList))]
internal static class StaffNewSaleListingPatch
{
    private static bool Prefix(DataUser user, ref bool __result)
    {
        if (NativeStaffTerms.SaleHoldEnd(NativeStaffTerms.AsStaff(user)) == null) return true;
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.CreateAIOfferToUserStaff))]
internal static class StaffBuyerApproachPatch
{
    private static bool Prefix(DataStaff staff) => NativeStaffTerms.SaleHoldEnd(staff) == null;
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.CreateOffer))]
internal static class StaffSellerSubmitPatch
{
    private static bool Prefix(TransferOfferPopup __instance)
    {
        if ((!__instance._isListingMode && !__instance._isUserSeller) ||
            NativeStaffTerms.SaleHoldEnd(NativeStaffTerms.AsStaff(__instance._user)) is not { } date) return true;
        NativeStaffTerms.ShowHold(date);
        return false;
    }
}

[HarmonyPatch(typeof(TransferEmailActions), nameof(TransferEmailActions.Confirm))]
internal static class StaffExistingSellerOfferPatch
{
    private static bool Prefix(TransferEmailActions __instance)
    {
        if (NativeStaffTerms.SellerHoldEnd(__instance.Content?.ContractData) is not { } date) return true;
        NativeStaffTerms.ShowHold(date);
        return false;
    }
}
