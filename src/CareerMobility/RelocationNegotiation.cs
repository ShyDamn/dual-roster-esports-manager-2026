using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster.CareerMobility;

internal sealed record RelocationNegotiation(string CandidateId, string BuyerId, MobilityBarrier Barrier)
{
    internal static RelocationNegotiation? For(ContractOffer? offer)
    {
        var barrier = CareerMobilityRules.BarrierForOffer(offer);
        return offer != null && CountryMobilityPolicy.WagePremium(barrier) > 0
            ? new RelocationNegotiation(offer.UserId, offer.TeamInput, barrier) : null;
    }
}

[HarmonyPatch(typeof(OfferResponseEngine), nameof(OfferResponseEngine.CreateSigningContractEmail))]
internal static class RelocationContractResponsePatch
{
    [ThreadStatic] internal static RelocationNegotiation? Current;

    private static void Prefix(ContractOffer contractOffer, out RelocationNegotiation? __state)
    {
        __state = Current;
        Current = RelocationNegotiation.For(contractOffer);
    }

    private static Exception? Finalizer(RelocationNegotiation? __state, Exception? __exception)
    {
        Current = __state;
        return __exception;
    }
}

[HarmonyPatch(typeof(DataUser), nameof(DataUser.ComputeWage), typeof(string), typeof(bool))]
internal static class RelocationWageReferencePatch
{
#if DUALROSTER_TESTING
    internal static Action<int, int>? ObserveWageForTest;
#endif

    private static void Postfix(DataUser __instance, string buyerTeamId, ref int __result)
    {
        if (RelocationContractResponsePatch.Current is not { } negotiation ||
            __instance.Id != negotiation.CandidateId || buyerTeamId != negotiation.BuyerId) return;
        var adjusted = CountryMobilityPolicy.NegotiationWage(__result, negotiation.Barrier);
#if DUALROSTER_TESTING
        ObserveWageForTest?.Invoke(__result, adjusted);
#endif
        __result = adjusted;
    }
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.BuildContractOfferEmailBody))]
internal static class RelocationContractNoticePatch
{
    private static void Postfix(ContractOffer offer, ref string __result)
    {
        var barrier = CareerMobilityRules.BarrierForOffer(offer);
        var percent = CountryMobilityPolicy.WagePremium(barrier);
        if (percent == 0) return;
        __result += "\n\n" + UiText.T(
            $"Условия переезда повышают зарплатный ориентир в переговорах на {percent}%.",
            $"Relocation requirements raise the wage benchmark in negotiations by {percent}%.");
    }
}
