namespace DualRoster.LoanRecall;

internal static class LoanCompensation
{
    private const int MinimumFee = 500;
    private const int MonthlyDays = 30;

    internal static int Fee(int nativeFee, int monthlySalary, long remainingTicks)
    {
        if (remainingTicks <= 0) return 0;
        if (nativeFee > 0) return nativeFee;
        var days = 1 + (remainingTicks - 1) / TimeSpan.TicksPerDay;
        var paidDays = Math.Min(MonthlyDays, days);
        var salaryShare = ((long)Math.Max(0, monthlySalary) * paidDays + MonthlyDays - 1) / MonthlyDays;
        return (int)Math.Max(MinimumFee, salaryShare);
    }
}
