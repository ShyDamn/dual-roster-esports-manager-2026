using DualRoster.Shared;

namespace DualRoster.StaffMarket;

internal static class NativeStaffTerms
{
    internal static DataStaff? AsStaff(DataUser? user) => user?.TryCast<DataStaff>();

    internal static bool IsOwned(string? teamId) =>
        !string.IsNullOrEmpty(teamId) && Rules.IsPlayerTeam(DataTeams.Get(teamId));

    internal static bool HasExternalEmployer(DataStaff staff) => !string.IsNullOrEmpty(staff.TeamId) &&
        !IsOwned(staff.TeamId) && DataTeams.Get(staff.TeamId) != null;

    internal static int AskingFee(DataStaff staff, Il2CppSystem.DateTime today) =>
        staff.Contract is { IsContract: true } contract && contract.EndDate.Ticks > today.Ticks
            ? Math.Max(0, StaffLoyalty.BuyoutCost(staff, today)) : 0;

    internal static DateTime? SaleHoldEnd(DataStaff? staff)
    {
        if (staff?.Contract is not { IsContract: true, History: { } history } || !IsOwned(staff.TeamId))
            return null;
        return StaffSalePolicy.FreeSigningHoldEnd(ReadArrivals(history), staff.TeamId,
            new DateTime(GlobalValues.CurrentDate.Ticks));
    }

    internal static DateTime? SellerHoldEnd(ContractOffer? offer) =>
        offer is { } && IsOwned(offer.TeamOutput) && !IsOwned(offer.TeamInput) &&
        AsStaff(offer.ResolveUser()) is { } staff && staff.TeamId == offer.TeamOutput ? SaleHoldEnd(staff) : null;

    internal static string HoldMessage(DateTime date) => UiText.T(
        $"После найма свободного агента продажа доступна с {date:dd.MM.yyyy}.",
        $"A free-agent hire can be sold from {date:yyyy-MM-dd}.");

    internal static void ShowHold(DateTime date) => PopupCreator.Instance?.ShowInfoPopup(
        UiText.T("Трансфер сотрудника", "Staff transfer"), HoldMessage(date));

    private static IEnumerable<StaffArrival> ReadArrivals(Il2CppSystem.Collections.Generic.List<ContractOffer> history)
    {
        for (var i = 0; i < history.Count; i++)
            if (history[i] is { TypeContract: TypeContract.FULLTIME } offer)
                yield return new StaffArrival(MemberContract.ResolveDestinationTeamId(offer), offer.TeamOutput,
                    offer.TransferPrice, new DateTime(offer.TransferDate.Ticks));
    }
}
