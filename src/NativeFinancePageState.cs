namespace DualRoster;

internal enum NativeFinancePage { Reports, Forecast, Circuit, Travel }

internal sealed class NativeFinancePageState
{
    internal NativeFinancePage Page { get; private set; } = NativeFinancePage.Reports;
    internal ReportScope Scope { get; private set; } = ReportScope.Club;
    internal bool MonthOnly { get; private set; }
    internal int CircuitYear { get; private set; }

    internal NativeFinancePageState() : this(DateTime.Now.Year, DateTime.Now.Year) { }

    internal NativeFinancePageState(int currentYear, int? circuitYear = null)
    {
        ValidateYear(currentYear, nameof(currentYear));
        CircuitYear = circuitYear ?? currentYear;
        ValidateYear(CircuitYear, nameof(circuitYear));
    }

    internal void SelectPage(NativeFinancePage page)
    {
        if (!Enum.IsDefined(page)) throw new ArgumentOutOfRangeException(nameof(page));
        Page = page;
    }

    internal void SelectScope(ReportScope scope)
    {
        if (!Enum.IsDefined(scope)) throw new ArgumentOutOfRangeException(nameof(scope));
        Scope = scope;
    }

    internal void SelectMonthOnly(bool monthOnly) => MonthOnly = monthOnly;

    internal void SelectCircuitYear(int year)
    {
        ValidateYear(year, nameof(year));
        CircuitYear = year;
    }

    private static void ValidateYear(int year, string parameterName)
    {
        if (year < 1900 || year > 9998) throw new ArgumentOutOfRangeException(parameterName);
    }
}
