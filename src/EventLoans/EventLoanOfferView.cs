using System.Globalization;
using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DualRoster.EventLoans;

internal sealed class EventLoanOfferView
{
    private const int PageSize = 6;
    private static EventLoanOfferView? _current;
    private readonly TransferOfferPopup _popup;
    private readonly Button _choose;
    private readonly TMP_Text _label;
    private GameObject? _picker;
    private string? _eventId;

    private EventLoanOfferView(TransferOfferPopup popup)
    {
        _popup = popup;
        _choose = NativeUi.Button(popup._loanDurationContainer.transform, "", popup._loanDurationTxt.textComponent.font, Open, height: 28);
        _choose.gameObject.name = "DualRosterEventLoanChoice";
        var rect = _choose.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(1, .5f);
        rect.anchorMax = new Vector2(1, .5f);
        rect.pivot = new Vector2(0, .5f);
        rect.anchoredPosition = new Vector2(8, 0);
        rect.sizeDelta = new Vector2(195, 28);
        _label = _choose.GetComponentInChildren<TMP_Text>();
        _eventId = EventLoanBook.Active()?.Find(popup._offer)?.EventId;
        UpdateLabel();
    }

    internal static void Init(TransferOfferPopup popup)
    {
        _current?.Dispose();
        _current = null;
        if (popup._isListingMode || popup._user?.TryCast<DataPlayer>() == null || popup._loanDurationContainer == null ||
            popup._loanDurationTxt?.textComponent?.font == null) return;
        if (EventLoanBook.Active() == null) return;
        _current = new(popup);
    }

    internal static EventLoanOfferView? For(TransferOfferPopup popup) =>
        _current is { } view && view._popup.Pointer == popup.Pointer ? view : null;

    private void Dispose()
    {
        Close();
        if (_choose != null)
        {
            _choose.gameObject.SetActive(false);
            Object.Destroy(_choose.gameObject);
        }
    }

    private DataTeam? Borrower()
    {
        var ourTeam = GlobalValues.DataTeam;
        return _popup._isUserSeller
            ? DataTeams.Get(_popup._offer?.TeamInput)
            : _popup.IsAcademyDestinationChosen() ? ourTeam?.GetAcademyTeam() : ourTeam;
    }

    private void Open()
    {
        try
        {
            if (Borrower() is not { } borrower || _popup._user?.TryCast<DataPlayer>() is not { } player) return;
            var choices = NativeEventLoan.Options(player, borrower, _popup._date.Ticks);
            Show(choices, 0);
        }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }

    private void Show(DataTournament[] choices, int page)
    {
        Close();
        _picker = NativeUi.Overlay(_popup.transform, "DualRosterLoanEventPicker", out var font);
        _picker.AddComponent<NativePageScope>();
        var panel = NativeUi.Column(_picker.transform, "TournamentLoanOptions", padding: 20, gap: 8);
        var panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = panelRect.pivot = new Vector2(.5f, .5f);
        panelRect.sizeDelta = new Vector2(670, 444);
        panel.AddComponent<Image>().color = new Color(.09f, .11f, .16f, 1);
        NativeUi.Label(panel.transform, UiText.T("Срок аренды", "Loan duration"), font, 27, 34);
        NativeUi.Button(panel.transform, UiText.T("Обычный срок в месяцах", "Standard monthly term"), font,
            () => Select(null), height: 36);
        if (choices.Length == 0)
            NativeUi.Label(panel.transform, UiText.T("Нет подходящих турниров, на которые заявилась команда.",
                "The borrowing team has no eligible events booked."), font, 18, 55);
        foreach (var tournament in choices.Skip(page * PageSize).Take(PageSize))
        {
            var day = tournament.DateEnd.ToString("dd.MM.yyyy");
            var title = UiText.T($"До конца {tournament.Name} · {day}", $"Through {tournament.Name} · {day}");
            NativeUi.Button(panel.transform, title, font, () => Select(tournament), height: 37);
        }
        var actions = NativeUi.Row(panel.transform, "EventLoanPickerActions", 36);
        if (page > 0)
            NativeUi.Button(actions.transform, UiText.T("Назад", "Previous"), font, () => Show(choices, page - 1), height: 36);
        if ((page + 1) * PageSize < choices.Length)
            NativeUi.Button(actions.transform, UiText.T("Далее", "Next"), font, () => Show(choices, page + 1), height: 36);
        NativeUi.Button(actions.transform, UiText.T("Закрыть", "Close"), font, Close, height: 36);
    }

    internal void Select(DataTournament? tournament)
    {
        _eventId = tournament?.Id;
        if (tournament != null)
        {
            var due = new DateTime(tournament.DateEnd.Ticks).Date.AddDays(1);
            var months = EventLoanDeadline.NativeMonths(new DateTime(_popup._date.Ticks), due, ContractOffer.MinLoanMonths,
                ContractOffer.MaxLoanMonths);
            _popup._loanDuration = months;
            _popup._loanDurationTxt.SetTextWithoutNotify(months.ToString(CultureInfo.InvariantCulture));
            _popup.SyncLoanFeeToDuration();
        }
        UpdateLabel();
        Close();
    }

    private void UpdateLabel()
    {
        var chosen = string.IsNullOrEmpty(_eventId) ? null : DataTournaments.Get(_eventId);
        _label.text = chosen == null ? UiText.T("До конца турнира…", "Through a tournament…") :
            UiText.T($"До конца · {chosen.Name}", $"Through · {chosen.Name}");
        _choose.gameObject.SetActive(!_popup._isListingMode);
    }

    private void Close()
    {
        if (_picker == null) return;
        var root = _picker;
        _picker = null;
        root.SetActive(false);
        Object.Destroy(root);
    }

    internal bool Prepare(out EventLoanOfferCapture? capture)
    {
        capture = null;
        if (_popup._isListingMode || _popup._typeContract != TypeContract.LOAN) return true;
        if (string.IsNullOrEmpty(_eventId))
        {
            if (EventLoanBook.Active()?.Find(_popup._offer) is { SignedStart: 0 } saved)
                capture = new(saved, _popup._offer, standardTerm: true);
            return true;
        }
        if (Borrower() is not { } borrower || _popup._user?.TryCast<DataPlayer>() is not { } player ||
            DataTournaments.Get(_eventId) is not { } tournament ||
            !NativeEventLoan.IsSelectable(player, tournament, borrower, _popup._date.Ticks))
        {
            Warn(UiText.T("Турнир больше не подходит для этого предложения. Выбери другой турнир или обычный срок.",
                "This event no longer fits the offer. Choose another event or a standard term."));
            return false;
        }
        var returnDay = new DateTime(tournament.DateEnd.Ticks).Date.AddDays(1);
        var months = EventLoanDeadline.NativeMonths(new DateTime(_popup._date.Ticks), returnDay,
            ContractOffer.MinLoanMonths, ContractOffer.MaxLoanMonths);
        if (months != _popup._loanDuration)
        {
            Select(tournament);
            Warn(UiText.T("Срок и базовая цена обновились. Проверь сумму перед отправкой.",
                "The duration and base price changed. Check the fee before sending."));
            return false;
        }
        capture = new(new("", player.Id, player.TeamId, borrower.Id, tournament.Id, NativeEventLoan.Today.Ticks,
            _popup._date.Ticks, returnDay.Ticks, player.Contract.EndDate.Ticks, 0), _popup._offer);
        return true;
    }

    internal static void WarnSave() => Warn(UiText.T("Игра отправила предложение, но сохранить привязку к турниру не получилось.",
        "The game sent the offer, but the tournament terms could not be saved."));

    private static void Warn(string reason) =>
        PopupCreator.Instance.ShowInfoPopup(UiText.T("Аренда до конца турнира", "Tournament loan"), reason);
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.Init))]
internal static class EventLoanOfferStartPatch
{
    internal static void Postfix(TransferOfferPopup __instance)
    {
        try { EventLoanOfferView.Init(__instance); }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.InitByOffer))]
internal static class EventLoanOfferReopenPatch
{
    private static void Postfix(TransferOfferPopup __instance) => EventLoanOfferStartPatch.Postfix(__instance);
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.InitForListing))]
internal static class EventLoanOfferListingPatch
{
    private static void Postfix(TransferOfferPopup __instance) => EventLoanOfferStartPatch.Postfix(__instance);
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.CreateOffer))]
internal static class EventLoanOfferSubmitPatch
{
    internal static bool Prefix(TransferOfferPopup __instance, out EventLoanOfferCapture? __state)
    {
        __state = null;
        try { return EventLoanOfferView.For(__instance)?.Prepare(out __state) ?? true; }
        catch (Exception error)
        {
            NativeEventLoan.Report(error);
            return false;
        }
    }

    internal static void Postfix(EventLoanOfferCapture? __state)
    {
        if (__state == null) return;
        try { if (!__state.Save()) EventLoanOfferView.WarnSave(); }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }
}

[HarmonyPatch(typeof(TransferOfferPopup), nameof(TransferOfferPopup.SendAsSellerConfirmed))]
internal static class EventLoanSellerConfirmPatch
{
    private static bool Prefix(TransferOfferPopup __instance, out EventLoanOfferCapture? __state) =>
        EventLoanOfferSubmitPatch.Prefix(__instance, out __state);

    private static void Postfix(EventLoanOfferCapture? __state) => EventLoanOfferSubmitPatch.Postfix(__state);
}
