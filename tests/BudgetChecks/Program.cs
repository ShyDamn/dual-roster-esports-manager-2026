using DualRoster.ClubManagement;

var today = new DateTime(2027, 1, 30);
var contract = new PayrollContract(today.AddYears(-1), new DateTime(2027, 3, 1), 15_000);
var payroll = contract.Paydays(today, today.AddDays(90), 1).ToArray();
Assert(payroll.Length == 1 && payroll[0].Date == new DateTime(2027, 2, 1), "No wage bill after the contract ends");
var forecast = new BudgetProjection(today, 20_000, payroll.Concat(new[]
{
    new BudgetCommitment(today, -20_000, BudgetCommitmentKind.Travel),
    new BudgetCommitment(today.AddDays(31), -10_000, BudgetCommitmentKind.Travel),
    new BudgetCommitment(today.AddDays(91), -30_000, BudgetCommitmentKind.Travel)
}));
Assert(forecast.At(30).Closing == 5_000, "Only future payroll before day 31");
Assert(forecast.At(60).Closing == -5_000 && forecast.At(90).Travel == 10_000, "Travel lands in the correct horizon");
Assert(forecast.FirstDeficit == today.AddDays(31), "First day the balance goes negative");
Assert(new BudgetProjection(today, -1, Array.Empty<BudgetCommitment>()).FirstDeficit == today, "Already in deficit");
var reimbursed = new BudgetProjection(today, 7000, new[]
{
    new BudgetCommitment(today.AddDays(3), -8000, BudgetCommitmentKind.Travel),
    new BudgetCommitment(today.AddDays(37), 6000, BudgetCommitmentKind.TravelReimbursement)
});
Assert(reimbursed.At(30).Closing == -1000 && reimbursed.At(30).Reimbursements == 0, "Reimbursement is not available to pay the advance");
Assert(reimbursed.At(60).Closing == 5000 && reimbursed.At(60).Travel == 8000 && reimbursed.At(60).Reimbursements == 6000,
    "Advance and repayment remain separate cash flows");
Assert(reimbursed.FirstDeficit == today.AddDays(3), "Later reimbursement does not hide the early liquidity gap");
Console.WriteLine("Budget projection checks passed.");

static void Assert(bool result, string message)
{
    if (!result) throw new InvalidOperationException(message);
}
