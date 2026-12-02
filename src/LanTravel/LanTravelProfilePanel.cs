using System.Globalization;
using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

internal static class LanTravelProfilePanel
{
    private static GameObject? _root;
    private static GameObject? _body;
    private static Transform? _parent;
    private static TMP_FontAsset? _font;
    private static LanTravelProfile? _draft;
    private static readonly Dictionary<string, TMP_InputField> Inputs = new(StringComparer.Ordinal);
    private static string _message = "";

    internal static void Show(Transform parent)
    {
        if (parent == null) return;
        if (_root != null && _parent != parent)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
            _body = null;
        }
        if (_root == null)
        {
            _root = NativeUi.Overlay(parent, "DualRosterLanTravel", out var font);
            _font = font;
            _root.GetComponent<Canvas>().sortingOrder = 203;
        }
        _root.SetActive(true);
        _parent = parent;
        Render();
    }

    private static void Close()
    {
        _draft = null;
        _message = "";
        Inputs.Clear();
        _root?.SetActive(false);
    }

    private static void Render()
    {
        if (_parent == null || _font == null) return;
        if (_body != null) UnityEngine.Object.Destroy(_body);
        _body = NativeUi.Column(_root!.transform, "LanTravelProfilePanel", 0, 10);
        NativeUi.Stretch(_body, 64, 48, 64, 48);
        Inputs.Clear();
        var heading = NativeUi.Row(_body.transform, "TravelHeading", 50);
        NativeUi.Label(heading.transform, UiText.T("Поездки на LAN", "LAN travel"), _font, 27);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, Close);
        close.GetComponent<LayoutElement>().preferredWidth = 180;
        close.GetComponent<LayoutElement>().flexibleWidth = 0;
        var viewport = NativeUi.Rect("TravelViewport", _body.transform);
        var viewportLayout = viewport.AddComponent<LayoutElement>(); viewportLayout.minHeight = 260; viewportLayout.flexibleHeight = 1;
        viewport.AddComponent<Image>().color = new Color(.06f, .08f, .11f, .98f);
        viewport.AddComponent<RectMask2D>();
        var scroll = viewport.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.scrollSensitivity = 40;
        var content = NativeUi.Column(viewport.transform, "TravelContent", 8, 8);
        var contentRect = content.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0, 1); contentRect.anchorMax = Vector2.one;
        contentRect.pivot = new Vector2(.5f, 1); contentRect.anchoredPosition = Vector2.zero; contentRect.sizeDelta = Vector2.zero;
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport.GetComponent<RectTransform>(); scroll.content = contentRect;

        if (_draft != null)
        {
            RenderEditor(content.transform, _draft);
            return;
        }

        NativeUi.Button(content.transform, UiText.T("Добавить профиль", "Add profile"), _font,
            () => { _draft = LanTravelProfileStore.NewCustomProfile("Custom organizer"); Render(); });

        NativeUi.Label(content.transform,
            UiText.T("Цены и даты платежей — оценки. Профиль BLAST основан на документе WIP; визы не покрываются.",
                "Prices and payment dates are estimates. The BLAST profile uses a WIP handbook; visas are excluded."),
            _font, 19, 54);
        if (_message != "") NativeUi.Label(content.transform, _message, _font, 18, 38);
        RenderProfiles(content.transform);
        RenderEvents(content.transform);
    }

    private static void RenderProfiles(Transform parent)
    {
        var profiles = LanTravelProfileStore.Profiles;
        if (profiles.Count == 0) return;
        NativeUi.Label(parent, UiText.T("Профили организаторов", "Organizer profiles"), _font!, 21, 36);
        foreach (var profile in profiles)
        {
            var row = NativeUi.Row(parent, "TravelProfile", 44);
            NativeUi.Label(row.transform, profile.DisplayName, _font!, 19);
            if (!LanTravelProfileCatalog.BuiltIns.Any(x => x.Id == profile.Id))
            {
                var edit = NativeUi.Button(row.transform,
                    LanTravelProfileStore.HasFinancialActivityForProfile(profile.Id)
                        ? UiText.T("Зафиксирован", "Locked") : UiText.T("Изменить", "Edit"),
                    _font!, () => { _draft = profile; Render(); });
                edit.interactable = !LanTravelProfileStore.HasFinancialActivityForProfile(profile.Id);
            }
        }
    }

    private static void RenderEvents(Transform parent)
    {
        NativeUi.Label(parent, UiText.T("Ближайшие LAN-события", "Upcoming LAN events"), _font!, 21, 36);
        var today = new DateTime(GlobalValues.CurrentDate.Ticks).Date;
        var through = today.AddDays(90);
        var tournaments = DataTournaments.GetByDateRange(
            new Il2CppSystem.DateTime(today.Ticks), new Il2CppSystem.DateTime(through.AddDays(1).Ticks), null);
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        var found = false;
        for (var i = 0; i < tournaments.Count; i++)
        {
            var tournament = tournaments[i];
            if (tournament == null || !tournament.IsLan || tournament.State == TournamentState.Finished) continue;
            var eventStart = new DateTime(tournament.DateStart.Ticks).Date;
            if (eventStart < today || eventStart > through) continue;
            var mainRegistered = main != null && Rules.Registered(tournament, main);
            var academyRegistered = academy != null && Rules.Registered(tournament, academy);
            if (!mainRegistered && !academyRegistered) continue;
            found = true;
            RenderEvent(parent, tournament, mainRegistered, academyRegistered, today);
        }
        if (!found)
            NativeUi.Label(parent, UiText.T("На ближайшие 90 дней зарегистрированных LAN-событий нет.",
                "No registered LAN events are scheduled in the next 90 days."), _font!, 19, 60);
    }

    private static void RenderEvent(Transform parent, DataTournament tournament, bool main, bool academy, DateTime today)
    {
        var card = NativeUi.Column(parent, "LanTravelEvent", 12, 6);
        var cardImage = card.GetComponent<Image>() ?? card.AddComponent<Image>();
        cardImage.color = new Color(.08f, .11f, .15f, .96f);
        var header = NativeUi.Row(card.transform, "EventHeading", 46);
        NativeUi.Label(header.transform,
            tournament.Name + " · " + new DateTime(tournament.DateStart.Ticks).ToString("dd.MM.yyyy"), _font!, 20);
        var wallets = main && academy ? UiText.T("Основа + академия", "Main + academy")
            : main ? UiText.Main : UiText.Academy;
        NativeUi.Label(card.transform, UiText.T("Участвуют: ", "Registered wallets: ") + wallets, _font!, 17, 32);

        var assignment = LanTravelProfileStore.Assignment(tournament.Id);
        var currentId = assignment?.ProfileId ?? AutoProfileId(tournament);
        var currentName = ProfileName(currentId);
        var selection = NativeUi.Row(card.transform, "ProfileSelection", 46);
        var choose = NativeUi.Button(selection.transform,
            UiText.T("Профиль: ", "Profile: ") + currentName + "  ›",
            _font!, () => CycleProfile(tournament, currentId, today));
        var locked = LanTravelProfileStore.HasFinancialActivity(tournament.Id);
        choose.interactable = !locked;
        if (locked) NativeUi.Label(card.transform, UiText.T("Профиль зафиксирован после бронирования или финансовой записи.",
            "Profile is locked after a booking or finance entry."), _font!, 16, 32);
        if (currentId != LanTravelProfileCatalog.LegacyProfileId)
        {
            var profile = LanTravelProfileResolver.ResolveSelected(currentId, LanTravelProfileStore.Profiles);
            if (profile != null) RenderEstimate(card.transform, tournament, profile);
        }
        else
            NativeUi.Label(card.transform, UiText.T("Для события действует игровой расчёт поездки без профиля организатора.",
                "The game's existing travel estimate remains active for this event."), _font!, 17, 38);
    }

    private static void CycleProfile(DataTournament tournament, string currentId, DateTime today)
    {
        var choices = new[] { LanTravelProfileCatalog.LegacyProfileId }.Concat(LanTravelProfileStore.Profiles.Select(x => x.Id)).ToArray();
        var currentIndex = Array.FindIndex(choices, x => string.Equals(x, currentId, StringComparison.OrdinalIgnoreCase));
        var next = choices[(currentIndex + 1 + choices.Length) % choices.Length];
        if (!LanTravelProfileStore.TryAssign(tournament.Id, next, today))
            _message = UiText.T("Не удалось сохранить выбор в этом сохранении.", "Could not save the selection for this career.");
        else _message = "";
        Render();
    }

    private static void RenderEstimate(Transform parent, DataTournament tournament, LanTravelProfile profile)
    {
        var estimate = LanTravelNativeWriter.Estimate(tournament, profile);
        if (estimate == null) return;
        NativeUi.Label(parent,
            UiText.T("Заранее: ", "Advance: ") + UiText.Money(estimate.Advance.NetCost)
            + " · " + UiText.T("базовый: ", "Base: ") + UiText.Money(estimate.Base.NetCost),
            _font!, 18, 38);
        NativeUi.Label(parent,
            UiText.T("Возврат перелёта: ", "Flight refund: ") + UiText.Money(estimate.Base.FlightReimbursement)
            + " · " + UiText.T("отель предоставлен: ", "Hotel provided: ") + UiText.Money(estimate.Base.HotelProvidedValue),
            _font!, 17, 38);
        NativeUi.Label(parent,
            UiText.T("Визы: ", "Visa: ") + OptionalEstimate(estimate.Base.Visa)
            + " · " + UiText.T("прочее: ", "Other: ") + OptionalEstimate(estimate.Base.Other),
            _font!, 17, 38);
        NativeUi.Label(parent,
            UiText.T("Заранее: ", "Advance due: ") + estimate.Advance.FlightsDueDate.ToString("dd.MM.yyyy")
            + " · " + UiText.T("базовый перелёт/отель: ", "Base flight/hotel: ") + estimate.Base.FlightsDueDate.ToString("dd.MM.yyyy"),
            _font!, 16, 34);
        NativeUi.Label(parent,
            UiText.T("Виза: ", "Visa: ") + estimate.Base.VisaDueDate.ToString("dd.MM.yyyy")
            + " · " + UiText.T("прочие расходы: ", "Other extras: ") + estimate.Base.OtherDueDate.ToString("dd.MM.yyyy")
            + " · " + UiText.T("возмещение: ", "Reimbursement: ") + estimate.Base.ReimbursementDueDate.ToString("dd.MM.yyyy"),
            _font!, 16, 38);
        var evidence = UiText.IsRussian ? profile.SourceEvidenceRussian : profile.SourceEvidence;
        var flightNote = UiText.IsRussian ? profile.FlightClassNoteRussian : profile.FlightClassNote;
        NativeUi.Label(parent, profile.SourceDocumentTitle + " · " + evidence + " " + flightNote, _font!, 16, 82);
        if (LanTravelProfileCatalog.HasTrustedSource(profile))
            NativeUi.Button(parent, UiText.T("Открыть источник", "Open source"), _font!, () => Application.OpenURL(profile.SourceUrl));
    }

    private static string AutoProfileId(DataTournament tournament)
    {
        foreach (var profile in LanTravelProfileStore.Profiles)
            if (LanTravelProfileResolver.ResolveExact(profile, tournament.Id, tournament.Name, tournament.Name) != null) return profile.Id;
        return LanTravelProfileCatalog.LegacyProfileId;
    }

    private static string ProfileName(string profileId) =>
        LanTravelProfileResolver.ResolveSelected(profileId, LanTravelProfileStore.Profiles)?.DisplayName
        ?? UiText.T("Старый расчёт", "Legacy estimate");

    private static string OptionalEstimate(long amount) => amount == 0
        ? UiText.T("не задана", "not configured") : UiText.Money(amount);

    private static void RenderEditor(Transform parent, LanTravelProfile profile)
    {
        var header = NativeUi.Row(parent, "EditorHeading", 46);
        NativeUi.Label(header.transform, UiText.T("Настройка оценки", "Estimate settings"), _font!, 24);
        NativeUi.Button(header.transform, UiText.T("Назад", "Back"), _font!, () => { _draft = null; _message = ""; Render(); });
        NativeUi.Label(parent,
            UiText.T("Все цены, скидки и сроки ниже — настраиваемые оценки; подтверждённые условия задаются текстом источника.",
                "Amounts, discounts, and dates below are estimates you configure; published terms remain in the source text."), _font!, 17, 56);
        var name = AddInput(parent, "name", UiText.T("Организатор", "Organizer"), profile.DisplayName);
        AddNumber(parent, "roster", UiText.T("Игроков", "Players"), profile.RosterPlayersCovered);
        AddNumber(parent, "support", UiText.T("Тренер и staff", "Coach and support"), profile.SupportTravelersCovered);
        AddNumber(parent, "rooms", UiText.T("Номеров", "Hotel rooms"), profile.HotelRooms);
        AddNumber(parent, "capacity", UiText.T("Мест в номере", "Beds per room"), profile.HotelRoomCapacity);
        AddNumber(parent, "flight", UiText.T("Возврат перелёта, %", "Flight reimbursement, %"), profile.FlightReimbursementPercent);
        AddNumber(parent, "hotel", UiText.T("Отель за счёт организатора, %", "Hotel provided, %"), profile.HotelProvidedPercent);
        AddNumber(parent, "advanceDiscount", UiText.T("Скидка за раннее бронирование перелёта, %", "Advance flight discount, %"), profile.AdvanceDiscountPercent);
        AddNumber(parent, "hotelDiscount", UiText.T("Скидка за раннее бронирование отеля, %", "Advance hotel discount, %"), profile.AdvanceHotelDiscountPercent);
        AddNumber(parent, "visa", UiText.T("Виза на человека", "Visa per traveler"), profile.VisaEstimatePerTraveler);
        AddNumber(parent, "other", UiText.T("Прочие расходы на человека", "Other extras per traveler"), profile.OtherEstimatePerTraveler);
        AddNumber(parent, "advanceDays", UiText.T("Заранее, дней до события", "Advance booking, days before"), profile.AdvanceBookingLeadDays);
        AddNumber(parent, "baseDays", UiText.T("Базовое бронирование, дней до события", "Base booking, days before"), profile.BaseBookingLeadDays);
        AddNumber(parent, "visaDays", UiText.T("Оплата визы, дней до события", "Visa due, days before"), profile.VisaDueDaysBeforeEvent);
        AddNumber(parent, "otherDays", UiText.T("Оплата прочего, дней до события", "Other due, days before"), profile.OtherDueDaysBeforeEvent);
        AddNumber(parent, "refundDays", UiText.T("Возврат после события, дней", "Reimbursement delay, days after"), profile.ReimbursementDelayDays);
        var save = NativeUi.Button(parent, UiText.T("Сохранить профиль", "Save profile"), _font!, () => SaveDraft(profile, name.text));
        NativeUi.Height(save.gameObject, 50);
    }

    private static TMP_InputField AddInput(Transform parent, string key, string label, string value)
    {
        var row = NativeUi.Row(parent, "Field_" + key, 46);
        NativeUi.Label(row.transform, label, _font!, 17, 42);
        var background = NativeUi.Rect("Input", row.transform);
        NativeUi.Height(background, 42);
        var image = background.AddComponent<Image>(); image.color = new Color(.13f, .17f, .22f, 1);
        var field = background.AddComponent<TMP_InputField>();
        field.targetGraphic = image;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.characterLimit = 120;
        field.textViewport = background.GetComponent<RectTransform>();
        var textObject = NativeUi.Rect("Text", background.transform);
        NativeUi.Stretch(textObject, 10, 2, 10, 2);
        var text = textObject.AddComponent<TextMeshProUGUI>();
        text.font = _font; text.fontSize = 18; text.color = Color.white; text.raycastTarget = true;
        text.enableWordWrapping = false; text.text = value;
        field.textComponent = text;
        var placeholderObject = NativeUi.Rect("Placeholder", background.transform);
        NativeUi.Stretch(placeholderObject, 10, 2, 10, 2);
        var placeholder = placeholderObject.AddComponent<TextMeshProUGUI>();
        placeholder.font = _font; placeholder.fontSize = 17; placeholder.color = new Color(.62f, .68f, .75f);
        placeholder.text = label; placeholder.raycastTarget = false;
        field.placeholder = placeholder;
        field.text = value;
        return field;
    }

    private static void AddNumber(Transform parent, string key, string label, int value) =>
        Inputs[key] = AddInput(parent, key, label, value.ToString(CultureInfo.InvariantCulture));

    private static void AddNumber(Transform parent, string key, string label, long value) =>
        Inputs[key] = AddInput(parent, key, label, value.ToString(CultureInfo.InvariantCulture));

    private static void SaveDraft(LanTravelProfile original, string name)
    {
        try
        {
            var candidate = original with
            {
                DisplayName = name.Trim(),
                RosterPlayersCovered = ReadInt("roster"),
                SupportTravelersCovered = ReadInt("support"),
                HotelRooms = ReadInt("rooms"),
                HotelRoomCapacity = ReadInt("capacity"),
                FlightReimbursementPercent = ReadInt("flight"),
                HotelProvidedPercent = ReadInt("hotel"),
                AdvanceDiscountPercent = ReadInt("advanceDiscount"),
                AdvanceHotelDiscountPercent = ReadInt("hotelDiscount"),
                VisaEstimatePerTraveler = ReadLong("visa"),
                OtherEstimatePerTraveler = ReadLong("other"),
                AdvanceBookingLeadDays = ReadInt("advanceDays"),
                BaseBookingLeadDays = ReadInt("baseDays"),
                VisaDueDaysBeforeEvent = ReadInt("visaDays"),
                OtherDueDaysBeforeEvent = ReadInt("otherDays"),
                ReimbursementDelayDays = ReadInt("refundDays"),
                HasApproximateValues = true
            };
            candidate.Validate();
            var exists = LanTravelProfileStore.Profiles.Any(x => x.Id == candidate.Id);
            var saved = exists ? LanTravelProfileStore.TryUpdateCustomProfile(candidate)
                : LanTravelProfileStore.TryAddCustomProfile(candidate);
            if (!saved) throw new InvalidOperationException("Could not save this profile in the current career.");
            _draft = null;
            _message = UiText.T("Профиль сохранён.", "Profile saved.");
        }
        catch (Exception)
        {
            _message = UiText.T("Проверьте поля: проценты 0–100, дни 0–365, суммы неотрицательные.",
                "Check the fields: percentages 0–100, days 0–365, amounts nonnegative.");
        }
        Render();
    }

    private static int ReadInt(string key)
    {
        if (!Inputs.TryGetValue(key, out var field)
            || !int.TryParse(field.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new FormatException("Enter a whole number.");
        return value;
    }

    private static long ReadLong(string key)
    {
        if (!Inputs.TryGetValue(key, out var field)
            || !long.TryParse(field.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new FormatException("Enter a whole number.");
        return value;
    }
}
