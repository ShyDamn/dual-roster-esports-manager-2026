namespace DualRoster.ClubManagement;

internal enum BudgetCommitmentKind { Payroll, Travel, TravelReimbursement }

internal readonly record struct BudgetCommitment(DateTime Date, long Amount, BudgetCommitmentKind Kind);

internal readonly record struct PayrollContract(DateTime Starts, DateTime Ends, int Salary)
{
    internal IEnumerable<BudgetCommitment> Paydays(DateTime asOf, DateTime through, int payday)
    {
        var month = new DateTime(asOf.Year, asOf.Month, 1);
        for (var date = month.AddDays(payday - 1); date <= through; date = date.AddMonths(1))
            if (Salary > 0 && date > asOf && date >= Starts.Date && date < Ends.Date)
                yield return new BudgetCommitment(date, -Salary, BudgetCommitmentKind.Payroll);
    }
}

internal readonly record struct BudgetCheckpoint(DateTime Date, long Closing, long Payroll, long Travel, long Reimbursements);

internal sealed class BudgetProjection
{
    private readonly DateTime _date;
    private readonly BudgetCommitment[] _commitments;
    internal long Opening { get; }
    internal DateTime? FirstDeficit { get; }

    internal BudgetProjection(DateTime date, long opening, IEnumerable<BudgetCommitment> commitments)
    {
        _date = date.Date;
        Opening = opening;
        _commitments = commitments.Where(x => x.Date.Date > _date && x.Date.Date <= _date.AddDays(90))
            .OrderBy(x => x.Date.Date).ToArray();
        var balance = opening;
        if (balance < 0) FirstDeficit = _date;
        foreach (var day in _commitments.GroupBy(x => x.Date.Date))
        {
            balance = checked(balance + day.Sum(x => x.Amount));
            if (balance >= 0) continue;
            FirstDeficit ??= day.Key;
            break;
        }
    }

    internal BudgetCheckpoint At(int days)
    {
        var end = _date.AddDays(days);
        var included = _commitments.TakeWhile(x => x.Date.Date <= end).ToArray();
        return new BudgetCheckpoint(end, checked(Opening + included.Sum(x => x.Amount)),
            -InCategory(BudgetCommitmentKind.Payroll), -InCategory(BudgetCommitmentKind.Travel),
            InCategory(BudgetCommitmentKind.TravelReimbursement));

        long InCategory(BudgetCommitmentKind kind) => included.Where(x => x.Kind == kind).Sum(x => x.Amount);
    }
}
