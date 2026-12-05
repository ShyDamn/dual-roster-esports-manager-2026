#if DUALROSTER_TESTING
namespace DualRoster;

internal static class NativeFinanceChecks
{
    internal static void Run()
    {
        var state = new NativeFinancePageState();
        Check(state.Page == NativeFinancePage.Reports, "Finance opens on tournament reports.");
        Check(state.Scope == ReportScope.Club, "Finance starts with the combined club budget.");

        state.SelectScope(ReportScope.Academy);
        state.SelectMonthOnly(true);
        state.SelectPage(NativeFinancePage.Forecast);
        Check(state.Page == NativeFinancePage.Forecast && state.Scope == ReportScope.Academy,
            "Forecast uses the selected academy budget.");

        state.SelectPage(NativeFinancePage.Circuit);
        Check(state.Page == NativeFinancePage.Circuit && state.Scope == ReportScope.Academy,
            "Circuit navigation keeps the roster selection.");

        state.SelectCircuitYear(2025);
        state.SelectPage(NativeFinancePage.Reports);
        Check(state.Page == NativeFinancePage.Reports && state.MonthOnly && state.Scope == ReportScope.Academy,
            "Returning to reports preserves the roster and month filters.");
        Check(state.CircuitYear == 2025, "Circuit season selection remains available after navigation.");

        state.SelectScope(ReportScope.Main);
        state.SelectPage(NativeFinancePage.Travel);
        Check(state.Page == NativeFinancePage.Travel && state.Scope == ReportScope.Main,
            "LAN travel opens from the main roster finance context.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
#endif
