using DualRoster.LoanRecall;

static void Check(bool passes, string message)
{
    if (!passes) throw new InvalidOperationException(message);
    Console.WriteLine($"PASS: {message}");
}

var month = TimeSpan.FromDays(30).Ticks;
Check(LoanCompensation.Fee(3_765, 10_000, month) == 3_765, "the native contract fee takes precedence");
Check(LoanCompensation.Fee(0, 9_000, TimeSpan.FromDays(10.5).Ticks) == 3_300, "the fee for a free loan prorates remaining days");
Check(LoanCompensation.Fee(0, 9_000, month * 6) == 9_000, "fallback compensation is capped at a month's wages");
Check(LoanCompensation.Fee(0, 0, month) == 500, "a no-fee, no-wage loan still has recall compensation");
Check(LoanCompensation.Fee(3_765, 10_000, 0) == 0, "a loan at its natural end has no early recall fee");
Check(LoanCompensation.Fee(0, int.MaxValue, long.MaxValue) == int.MaxValue, "long loans and large salaries stay within native money limits");
Console.WriteLine("6 LOAN RECALL POLICY CHECKS PASSED");
