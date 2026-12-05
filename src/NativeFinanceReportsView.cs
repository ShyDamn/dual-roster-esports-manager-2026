using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

internal static class NativeFinanceReportsView
{
    internal static void Render(Transform parent, TMP_FontAsset font, ReportScope scope, bool monthOnly,
        Action<bool> selectMonth)
    {
        var view = NativeUi.Column(parent, "NativeFinanceReportsView", 0, 10);
        var period = NativeUi.Row(view.transform, "NativeFinanceReportPeriod", 42);
        NativeUi.Button(period.transform, UiText.T("Вся история операций", "All recorded history"), font,
            () => selectMonth(false), !monthOnly);
        NativeUi.Button(period.transform, UiText.T("Текущий месяц", "This month"), font,
            () => selectMonth(true), monthOnly);

        var report = FinanceReport.Build(scope, monthOnly);
        NativeUi.Label(view.transform,
            UiText.T("Баланс выбранных бюджетов: ", "Selected budget balance: ") + UiText.Money(report.Balance), font, 24, 44);
        NativeUi.Label(view.transform,
            UiText.T("Итог турнирных операций за период: ", "Net tournament transactions for this period: ") + UiText.Money(report.Net), font, 21, 40);
        NativeUi.Label(view.transform, UiText.T(
            "Наклейки связаны с турниром только при совпадении истории начислений с бюджетом. Старые операции без надёжной связи показаны отдельно.",
            "Sticker revenue is linked to a tournament only when payout history reconciles with the budget. Older transactions without a reliable link are listed separately."), font, 18, 58);

        var scrollObject = NativeUi.Rect("NativeFinanceReportsScroll", view.transform);
        var scrollLayout = scrollObject.AddComponent<LayoutElement>();
        scrollLayout.minHeight = 150;
        scrollLayout.flexibleHeight = 1;
        var scroll = scrollObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.scrollSensitivity = 40;
        var viewport = NativeUi.Rect("Viewport", scrollObject.transform);
        NativeUi.Stretch(viewport);
        viewport.AddComponent<Image>().color = new Color(0, 0, 0, .001f);
        viewport.AddComponent<RectMask2D>();
        var content = NativeUi.Column(viewport.transform, "NativeFinanceReportEvents", 0, 12);
        var contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1);
        contentRect.anchorMax = new Vector2(1, 1);
        contentRect.pivot = new Vector2(.5f, 1);
        contentRect.offsetMin = Vector2.zero;
        contentRect.offsetMax = Vector2.zero;
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = contentRect;

        var rows = report.Events.Values.OrderBy(row => row.Id == "unlinked")
            .ThenByDescending(row => row.Edition, StringComparer.Ordinal)
            .ThenBy(row => row.Name, StringComparer.CurrentCulture).ToArray();
        if (rows.Length == 0)
            NativeUi.Label(content.transform,
                UiText.T("За выбранный период турнирных операций нет.", "No tournament transactions were found for this period."), font, 21, 72);
        foreach (var row in rows) RenderEventCard(content.transform, font, row);
    }

    private static void RenderEventCard(Transform parent, TMP_FontAsset font, TournamentMoney row)
    {
        var card = NativeUi.Column(parent, "NativeFinanceReportEvent", 12, 4);
        NativeUi.Height(card, 152);
        card.AddComponent<Image>().color = new Color(.15f, .18f, .24f, 1);
        NativeUi.Label(card.transform, row.Name + (row.Edition == "" ? "" : " · " + row.Edition), font, 23, 40);
        var values = NativeUi.Row(card.transform, "NativeFinanceReportValues", 42);
        foreach (var value in new[]
        {
            (UiText.T("Призовые", "Prizes"), row.Prize),
            (UiText.T("Наклейки", "Stickers"), row.Stickers),
            (UiText.T("Билеты", "Flights"), row.Tickets),
            (UiText.T("Отель", "Hotel"), row.Hotel)
        })
            NativeUi.Label(values.transform, value.Item1 + ": " + UiText.Money(value.Item2), font, 20, 42);
        NativeUi.Label(card.transform, UiText.T("Итог: ", "Net: ") + UiText.Money(row.Net), font, 21, 30);
    }
}
