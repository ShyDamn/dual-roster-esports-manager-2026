using HarmonyLib;

namespace DualRoster.CareerMobility;

internal static class PendingMobilityOffers
{
    internal static bool CanConfirm(ContractOffer? offer, DataEmail? email)
    {
        if (!CareerMobilityRules.RefusesOffer(offer)) return true;
        ContractEngine.Instance.DeactivatedOffer(offer);
        if (email != null)
        {
            DataEmails.Deactivate(email);
            email.BodyAfterContent = CareerMobilityRules.Refusal;
        }
        return false;
    }
}

[HarmonyPatch(typeof(ContractEmailActions), nameof(ContractEmailActions.Confirm))]
internal static class ContractMailMobilityPatch
{
    private static bool Prefix(ContractEmailActions __instance)
    {
        var content = __instance.Content;
        return PendingMobilityOffers.CanConfirm(content?.ContractData, content?.Email);
    }
}

[HarmonyPatch(typeof(TransferEmailActions), nameof(TransferEmailActions.Confirm))]
internal static class TransferMailMobilityPatch
{
    private static bool Prefix(TransferEmailActions __instance)
    {
        var content = __instance.Content;
        return PendingMobilityOffers.CanConfirm(content?.ContractData, content?.Email);
    }
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.AddToTransfer))]
internal static class QueueMobilityPatch
{
    // Do not touch already queued deals, which the game processes through TickDueTransfers.
    private static bool Prefix(ContractOffer offer) => PendingMobilityOffers.CanConfirm(offer, null);
}
