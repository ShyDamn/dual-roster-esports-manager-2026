using HarmonyLib;

namespace DualRoster.CareerMobility;

[HarmonyPatch(typeof(MarketBook), nameof(MarketBook.MayManagerSignForeigner))]
internal static class ManagerCountryRecruitmentPatch
{
    private static void Postfix(DataUser man, ref MarketVerdict __result)
    {
        if (__result == MarketVerdict.Allowed && CareerMobilityRules.RefusesMove(man, GlobalValues.DataTeam))
            __result = MarketVerdict.ForeignPlayer;
    }
}

[HarmonyPatch(typeof(MarketBook), nameof(MarketBook.MayJoinByGender))]
internal static class AiCountryRecruitmentPatch
{
    private static void Postfix(DataUser man, DataTeam club, ref MarketVerdict __result)
    {
        if (__result == MarketVerdict.Allowed && CareerMobilityRules.RefusesMove(man, club))
            __result = MarketVerdict.ForeignPlayer;
    }
}

[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.ShouldStaffRefuseOnPrestige))]
internal static class AiFreeStaffMobilityPatch
{
    private static void Postfix(DataStaff staff, DataTeam buyerTeam, ref bool __result) =>
        __result |= CareerMobilityRules.RefusesMove(staff, buyerTeam);
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.CreateAIOfferToUserStaff))]
internal static class AiStaffBidMobilityPatch
{
    private static bool Prefix(DataTeam buyerTeam, DataStaff staff) =>
        !CareerMobilityRules.RefusesMove(staff, buyerTeam);
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.CreateAIOfferToUserPlayer))]
internal static class AiPlayerBidMobilityPatch
{
    private static bool Prefix(DataTeam buyerTeam, DataPlayer player) =>
        !CareerMobilityRules.RefusesMove(player, buyerTeam);
}
