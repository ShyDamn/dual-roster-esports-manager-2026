using DualRoster.Shared;
using DualRoster.SponsorObligations;
using TMPro;
using UnityEngine;

namespace DualRoster.ClubManagement;

internal static class ClubBudgetForecast
{
    internal static void Render(Transform parent, TMP_FontAsset font, ReportScope scope)
    {
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var (total, wallets) = Build(scope, today);
        NativeUi.Label(parent, UiText.T("Остаток сегодня  ", "Cash today  ") + UiText.Money(total.Opening), font, 27, 52);
        var columns = NativeUi.Row(parent, "ForecastColumns");
        foreach (var title in new[] { UiText.T("Горизонт", "Horizon"), UiText.T("Зарплаты", "Payroll"),
                     UiText.T("Поездки", "Travel"), UiText.T("Возвраты за поездки", "Travel reimbursements"), UiText.T("Остаток", "Closing cash") })
            NativeUi.Label(columns.transform, title, font, 20);
        foreach (var days in new[] { 30, 60, 90 })
        {
            var point = total.At(days);
            var row = NativeUi.Row(parent, "ForecastCheckpoint", 58);
            NativeUi.Label(row.transform, UiText.T($"+{days} дней · {point.Date:dd.MM.yyyy}", $"+{days} days · {point.Date:yyyy-MM-dd}"), font, 21);
            foreach (var amount in new[] { point.Payroll, point.Travel, point.Reimbursements, point.Closing })
                NativeUi.Label(row.transform, UiText.Money(amount), font, 21);
        }
        foreach (var wallet in wallets)
        {
            var when = wallet.Projection.FirstDeficit;
            if (when != null)
                NativeUi.Label(parent, UiText.T($"{wallet.Name} · дефицит c {when:dd.MM.yyyy}", $"{wallet.Name} · deficit from {when:yyyy-MM-dd}"), font, 19, 36);
        }
        NativeUi.Label(parent, UiText.T(
            "В прогнозе действующие контракты, заявленные LAN и расчётные возмещения по условиям поездки. Переводы организаторов учитываются в день ожидаемого возврата.",
            "Includes active contracts, registered LANs, and estimated travel reimbursements on the date they are expected."), font, 18, 76);
        var main = GlobalValues.DataTeam;
        if (scope != ReportScope.Academy) RenderSponsorExposure(parent, font, main, UiText.Main, today);
        if (scope != ReportScope.Main) RenderSponsorExposure(parent, font, main?.GetAcademyTeam(), UiText.Academy, today);
    }

    private static void RenderSponsorExposure(Transform parent, TMP_FontAsset font, DataTeam? team, string roster, DateTime today)
    {
        if (team == null) return;
        var sponsor = SponsorObligationsForecast.Build(team, today);
        if (sponsor.PendingDeliverables == 0 && sponsor.ConditionalCredit == 0 && sponsor.MaximumPenalty == 0) return;
        var upside = UiText.Money(sponsor.ConditionalCredit);
        var downside = UiText.Money(sponsor.MaximumPenalty);
        NativeUi.Label(parent, UiText.T(
            $"{roster} · {sponsor.CampaignName} · возможная выплата {upside} · риск штрафа до {downside}. Суммы условные.",
            $"{roster} · {sponsor.CampaignName} · conditional credit {upside} · maximum penalty {downside}."), font, 18, 52);
    }

    internal static (BudgetProjection Total, (string Name, BudgetProjection Projection)[] Wallets) Build(ReportScope scope, DateTime today)
    {
        var main = GlobalValues.DataTeam;
        var wallets = new List<(string, BudgetProjection)>();
        var clubCommitments = new List<BudgetCommitment>();
        long balance = 0;
        if (scope != ReportScope.Academy) AddWallet(UiText.Main, main, DataFinances.Club);
        if (scope != ReportScope.Main) AddWallet(UiText.Academy, main?.GetAcademyTeam(), DataFinances.Academy);
        return (new BudgetProjection(today, balance, clubCommitments), wallets.ToArray());

        void AddWallet(string name, DataTeam? team, BudgetLedger? ledger)
        {
            if (team == null || ledger == null) return;
            var commitments = Commitments(team, today).ToArray();
            clubCommitments.AddRange(commitments);
            balance += ledger.TotalBudget;
            wallets.Add((name, new BudgetProjection(today, ledger.TotalBudget, commitments)));
        }
    }

    private static IEnumerable<BudgetCommitment> Commitments(DataTeam team, DateTime today)
    {
        var through = today.AddDays(90);
        var nativeEnd = new Il2CppSystem.DateTime(through.Ticks);
        var roster = team.IsAcademy ? team.GetAllMembers() : UserEventEngine.GetFirstTeamPayroll(team);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in roster)
        {
            var contract = member?.Contract;
            if (member == null || !seen.Add(member.Id) || contract?.IsContract != true) continue;
            var payment = new PayrollContract(new DateTime(contract.StartDate.Ticks), new DateTime(contract.EndDate.Ticks), contract.Salary);
            foreach (var due in payment.Paydays(today, through, 1)) yield return due;
        }
        var tournaments = DataTournaments.GetByDateRange(
            new Il2CppSystem.DateTime(today.AddDays(-365).Ticks), nativeEnd.AddDays(90), null);
        foreach (var tournament in tournaments)
        {
            if (tournament == null || !tournament.IsLan || !Rules.Registered(tournament, team)) continue;
            var terms = LanTravelNativeWriter.Forecast(tournament, team, today);
            if (terms != null)
            {
                foreach (var input in terms)
                    yield return new BudgetCommitment(input.DueDate, input.Amount,
                        input.Amount > 0 ? BudgetCommitmentKind.TravelReimbursement : BudgetCommitmentKind.Travel);
                continue;
            }
            if (tournament.State == TournamentState.Finished) continue;
            var date = new DateTime(tournament.DateStart.Ticks).Date;
            if (date > through) continue;
            var due = date > today ? date : today.AddDays(1);
            var (flights, hotel) = TravelEconomy.EstimateNativeTravelCosts(tournament, team);
            if (flights + hotel > 0) yield return new BudgetCommitment(due, -(flights + hotel), BudgetCommitmentKind.Travel);
        }
    }

}
