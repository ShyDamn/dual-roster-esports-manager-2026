using DualRoster.Circuit;
using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

internal static class NativeFinanceCircuitView
{
    internal static void Render(Transform parent, TMP_FontAsset font, int year, Action<int> selectYear)
    {
        var view = NativeUi.Column(parent, "NativeFinanceCircuitView", 0, 10);
        NativeUi.Label(view.transform, UiText.T("Годовой клубный контур", "Annual club circuit"), font, 26, 48);

        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var years = NativeUi.Row(view.transform, "NativeFinanceCircuitSeasons", 42);
        foreach (var seasonYear in new[] { today.Year - 1, today.Year })
        {
            var capturedYear = seasonYear;
            NativeUi.Button(years.transform, UiText.T($"Сезон {seasonYear}", $"Season {seasonYear}"), font,
                () => selectYear(capturedYear), capturedYear == year);
        }

        var season = AnnualCircuitIncentive.BuildSeason(year, today);
        var clubId = AnnualCircuitIncentive.ClubId(GlobalValues.DataTeam);
        var club = season.Standings.FirstOrDefault(row => row.ClubId == clubId);
        var paid = AnnualCircuitIncentive.PaidAmount(year, DataFinances.Club);
        var receipt = AnnualCircuitIncentive.HasReceipt(year, DataFinances.Club);

        NativeUi.Label(view.transform, UiText.T(
            "Внутриигровой контур Dual Roster. Он рассчитывает клубную премию по сыгранным событиям и аудитории сохранённой карьеры.",
            "The in-game Dual Roster circuit calculates club awards from played events and audience recorded in the saved career."), font, 18, 62);
        NativeUi.Label(view.transform, UiText.T(
            $"Фонд: {UiText.Money(season.Allocation)} · распределено: {UiText.Money(season.Distributed)} · удержано за пропуски: {UiText.Money(season.Forfeited)}",
            $"Pool: {UiText.Money(season.Allocation)} · distributed: {UiText.Money(season.Distributed)} · withheld for missed events: {UiText.Money(season.Forfeited)}"), font, 20, 42);

        RenderClubSummary(view.transform, font, today, year, club, paid, receipt);
        RenderStandings(view.transform, font, season, clubId);
    }

    private static void RenderClubSummary(Transform parent, TMP_FontAsset font, DateTime today, int year,
        CircuitStanding? club, long paid, bool receipt)
    {
        if (receipt)
        {
            NativeUi.Label(parent,
                UiText.T("Выплачено в бюджет клуба: ", "Paid to club budget: ") + UiText.Money(paid), font, 22, 44);
        }
        else if (CircuitIncentivePolicy.IsPayoutWindow(today, year))
        {
            NativeUi.Label(parent, UiText.T(
                "Окно выплаты открыто до 31 марта. Премия появится в бюджете клуба автоматически.",
                "The payout window is open through March 31. The award is posted to the club budget automatically."), font, 20, 52);
        }
        else if (today.Year == year)
        {
            NativeUi.Label(parent, UiText.T(
                $"Проекция сезона {year}; итоговый расчёт закроется после окончания года.",
                $"Season {year} projection; the final calculation closes after year-end."), font, 20, 50);
        }
        else
        {
            NativeUi.Label(parent, UiText.T(
                "Окно выплаты закрыто, запись о премии в бюджете клуба не найдена.",
                "The payout window is closed and no award receipt was found in the club budget."), font, 20, 50);
        }

        if (club == null || (club.EventsAttended == 0 && club.EventsSkipped == 0))
        {
            NativeUi.Label(parent, UiText.T(
                "В выбранном сезоне нет сохранённых приглашений или сыгранных событий клуба.",
                "No saved invitations or played club events were found for this season."), font, 20, 50);
            return;
        }

        var resultName = receipt
            ? UiText.T("выплачено", "paid")
            : CircuitIncentivePolicy.IsPayoutWindow(today, year)
                ? UiText.T("ожидаемая премия", "estimated award")
                : UiText.T("расчётная доля", "calculated share");
        var amount = receipt ? paid : club.Payout;
        var rank = club.AwardRank?.ToString(UiText.Culture) ?? UiText.T("вне топ-16", "outside top 16");
        NativeUi.Label(parent, UiText.T(
            $"Ваш клуб: событий {club.EventsAttended}; пропуски {club.EventsSkipped}/{CircuitIncentivePolicy.MaxAnnualDeclines} за год, {club.RollingDeclines}/{club.RollingDeclineLimit} за два; очки аудитории {club.ViewershipPoints:0.##}; вклад {club.ContributionPoints:0.##}; место {rank}; {resultName}: {UiText.Money(amount)}.",
            $"Your club: {club.EventsAttended} events; declines {club.EventsSkipped}/{CircuitIncentivePolicy.MaxAnnualDeclines} this year, {club.RollingDeclines}/{club.RollingDeclineLimit} over two years; audience points {club.ViewershipPoints:0.##}; contribution {club.ContributionPoints:0.##}; rank {rank}; {resultName}: {UiText.Money(amount)}."), font, 19, 66);
    }

    private static void RenderStandings(Transform parent, TMP_FontAsset font, CircuitSeason season, string clubId)
    {
        var scrollObject = NativeUi.Rect("NativeFinanceCircuitStandingsScroll", parent);
        var scrollLayout = scrollObject.AddComponent<LayoutElement>();
        scrollLayout.minHeight = 120;
        scrollLayout.flexibleHeight = 1;
        var scroll = scrollObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.scrollSensitivity = 40;

        var viewport = NativeUi.Rect("Viewport", scrollObject.transform);
        NativeUi.Stretch(viewport);
        viewport.AddComponent<Image>().color = new Color(0, 0, 0, .001f);
        viewport.AddComponent<RectMask2D>();

        var content = NativeUi.Column(viewport.transform, "NativeFinanceCircuitStandings", 0, 8);
        var contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(1, 1);
        contentRect.pivot = new Vector2(.5f, 1);
        contentRect.offsetMin = Vector2.zero;
        contentRect.offsetMax = Vector2.zero;
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRect;

        var standings = season.Standings.Where(row => row.EventsAttended > 0 || row.EventsSkipped > 0).ToArray();
        if (standings.Length == 0)
        {
            NativeUi.Label(content.transform,
                UiText.T("Приглашённых и участвовавших клубов пока нет.", "No invited or attending clubs were found."), font, 20, 64);
            return;
        }

        NativeUi.Label(content.transform, UiText.T("Таблица клубов", "Club standings"), font, 21, 36);
        foreach (var standing in standings)
        {
            var card = NativeUi.Column(content.transform, "NativeFinanceCircuitStanding", 10, 3);
            NativeUi.Height(card, 76);
            card.AddComponent<Image>().color = standing.ClubId == clubId
                ? new Color(.18f, .27f, .36f, 1)
                : new Color(.15f, .18f, .24f, 1);
            var rank = standing.AwardRank?.ToString(UiText.Culture)
                ?? (standing.Eligible ? "—" : UiText.T("нет допуска", "ineligible"));
            NativeUi.Label(card.transform, $"{rank}. {standing.Name}", font, 20, 32);
            NativeUi.Label(card.transform, UiText.T(
                $"События {standing.EventsAttended} · пропуски {standing.EventsSkipped}/2 за год, {standing.RollingDeclines}/{standing.RollingDeclineLimit} за два · аудитория {standing.ViewershipPoints:0.##} · вклад {standing.ContributionPoints:0.##} · доля {UiText.Money(standing.Payout)}",
                $"Events {standing.EventsAttended} · declines {standing.EventsSkipped}/2 this year, {standing.RollingDeclines}/{standing.RollingDeclineLimit} over two years · audience {standing.ViewershipPoints:0.##} · contribution {standing.ContributionPoints:0.##} · share {UiText.Money(standing.Payout)}"), font, 17, 35);
        }
    }
}
