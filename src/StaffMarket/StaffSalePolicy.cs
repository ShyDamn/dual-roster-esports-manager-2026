namespace DualRoster.StaffMarket;

internal readonly record struct StaffArrival(string Destination, string? Seller, int Fee, DateTime Date);

internal static class StaffSalePolicy
{
    internal const int FreeSigningHoldDays = 90;

    internal static DateTime? FreeSigningHoldEnd(IEnumerable<StaffArrival> history, string clubId, DateTime today)
    {
        StaffArrival? latest = null;
        foreach (var arrival in history)
            if (arrival.Date > DateTime.MinValue && arrival.Date.Date <= today.Date &&
                arrival.Destination == clubId && arrival.Seller != clubId &&
                (latest == null || arrival.Date >= latest.Value.Date))
                latest = arrival;

        if (latest is not { Fee: 0 } free || !string.IsNullOrWhiteSpace(free.Seller) ||
            (today.Date - free.Date.Date).TotalDays >= FreeSigningHoldDays ||
            free.Date.Date > DateTime.MaxValue.Date.AddDays(-FreeSigningHoldDays)) return null;
        return free.Date.Date.AddDays(FreeSigningHoldDays);
    }
}
