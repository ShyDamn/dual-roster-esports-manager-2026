using DualRoster.Identity;
using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.SponsorObligations;

internal sealed class SponsorObligationsPanel
{
    internal const string RootName = "DualRosterSponsorObligations";
    private readonly GameObject _root;
    private readonly TMP_FontAsset _font;
    private GameObject? _body;
    private bool _academy;
    private string? _selectedObligation;
    private readonly HashSet<string> _selectedPlayers = new(StringComparer.Ordinal);
    private string? _message;

    private SponsorObligationsPanel(Transform parent)
    {
        _root = NativeUi.InPage(parent, RootName, out _font);
        Render();
    }

    internal static void Show(Transform parent)
    {
        if (parent.Find(RootName)?.gameObject.activeSelf != true) _ = new SponsorObligationsPanel(parent);
    }

    private void Render()
    {
        if (_body != null)
        {
            _body.SetActive(false);
            UnityEngine.Object.Destroy(_body);
        }
        _body = NativeUi.Column(_root.transform, "SponsorObligationsBody", gap: 10);
        NativeUi.Stretch(_body, 24, 24, 24, 20);

        var heading = NativeUi.Row(_body.transform, "Heading");
        heading.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        NativeUi.Label(heading.transform, UiText.T("Договорные обязательства спонсора", "Sponsor obligations"), _font, 28);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, Close);
        close.GetComponent<LayoutElement>().preferredWidth = 150;
        close.GetComponent<LayoutElement>().flexibleWidth = 0;

        var main = GlobalValues.DataTeam;
        if (main == null)
        {
            NativeUi.Label(_body.transform, UiText.T("Нет активного клуба.", "No active club."), _font);
            return;
        }
        var academy = main.GetAcademyTeam();
        var tabs = NativeUi.Row(_body.transform, "RosterTabs");
        NativeUi.Button(tabs.transform, UiText.Main, _font, () => SelectRoster(false), !_academy);
        if (academy != null) NativeUi.Button(tabs.transform, UiText.Academy, _font, () => SelectRoster(true), _academy);
        var team = _academy ? academy : main;
        if (team == null)
        {
            NativeUi.Label(_body.transform, UiText.T("Академии нет.", "There is no academy."), _font);
            return;
        }

        var message = _message;
        if (message != null) NativeUi.Label(_body.transform, message, _font, 19, 42);
        var campaign = SponsorObligationsService.ActiveCampaign(team, out var error);
        if (error != null)
        {
            NativeUi.Label(_body.transform, UiText.T("Ошибка данных: ", "Data error: ") + error, _font, 18, 56);
            return;
        }

        if (campaign == null) RenderOffer(_body.transform, team);
        else RenderCampaign(_body.transform, team, campaign);
    }

    private void RenderOffer(Transform parent, DataTeam team)
    {
        var terms = SponsorObligationsService.OfferPreview(team);
        NativeUi.Label(parent, UiText.T($"Предложение: {terms.SponsorName}", $"Offer: {terms.SponsorName}"), _font, 25, 46);
        NativeUi.Label(parent, terms.UsesNativeSponsor
            ? UiText.T("Название взято из действующего native-договора клуба. Новый договор отдельно от пассивного дохода и заданий.",
                "Name comes from the club's signed in-game sponsor. This campaign stays separate from passive income and sponsor quests.")
            : UiText.T("Дополнительная примерная кампания Northstar Gear: штатный доход клуба не меняется.",
                "Optional Northstar Gear campaign: the club's native sponsor income remains unchanged."), _font, 18, 55);
        NativeUi.Label(parent, UiText.T("Срок 30 дней; ещё 7 дней на перенос просроченных активностей. Выплата начисляется только за фактическое выполнение.",
            "Thirty-day term with a seven-day grace period for rescheduled deliveries. Payments require verified completion."), _font, 18, 50);

        foreach (var obligation in terms.Obligations)
            NativeUi.Label(parent, OfferLine(obligation), _font, 18, 46);
        NativeUi.Label(parent, UiText.T(
            $"Пропуск после льготного срока: до {UiText.Money(terms.MissedPenalty)} за пункт, общий предел {UiText.Money(terms.PenaltyCap)} и не выше остатка маркетингового кошелька.",
            $"Missed after grace: up to {UiText.Money(terms.MissedPenalty)} per item, capped at {UiText.Money(terms.PenaltyCap)} and available marketing funds."), _font, 18, 50);
        NativeUi.Label(parent, UiText.T("Медиадень и интервью занимают игровой день у выбранных игроков и пропускают их обычную тренировку.",
            "Media day and interview occupy one in-game day for selected players, replacing their normal training."), _font, 18, 46);
        NativeUi.Button(parent, UiText.T("Принять кампанию", "Accept campaign"), _font, () =>
        {
            _message = SponsorObligationsService.Accept(team) ?? UiText.T("Кампания подписана. Выбери обязательство и назначь свободный день.",
                "Campaign signed. Choose a deliverable and book a free day.");
            _selectedObligation = null;
            _selectedPlayers.Clear();
            Render();
        }, primary: true);
    }

    private void RenderCampaign(Transform parent, DataTeam team, SponsorCampaignRecord campaign)
    {
        var terms = campaign.Terms;
        NativeUi.Label(parent, UiText.T($"{terms.SponsorName} · до {terms.EndsOn:dd.MM.yyyy}", $"{terms.SponsorName} · through {terms.EndsOn:yyyy-MM-dd}"), _font, 24, 46);
        NativeUi.Label(parent, terms.UsesNativeSponsor
            ? UiText.T("Основа: подписанный игровой спонсор. Этот договор не меняет его выплаты и задания.",
                "Basis: the roster's signed in-game sponsor. This campaign does not change its income or quests.")
            : UiText.T("Опциональная кампания Northstar Gear. Native sponsor record не меняется.",
                "Optional Northstar Gear campaign. The native sponsor record is unchanged."), _font, 17, 40);

        var obligationTabs = NativeUi.Row(parent, "Deliverables");
        foreach (var obligation in terms.Obligations)
        {
            var state = campaign.Progress.FirstOrDefault(item => item.ObligationId == obligation.Id);
            var title = UiText.T(KindRussian(obligation.Kind), KindEnglish(obligation.Kind));
            NativeUi.Button(obligationTabs.transform, $"{title} · {StatusLabel(state)}",
                _font, () => SelectObligation(obligation.Id), obligation.Id == _selectedObligation, height: 60);
        }

        var selected = terms.Obligations.FirstOrDefault(item => item.Id == _selectedObligation)
            ?? terms.Obligations.FirstOrDefault(item => campaign.Progress.Any(state => state.ObligationId == item.Id &&
                (state.Status is SponsorDeliverableStatus.Pending or SponsorDeliverableStatus.Scheduled)))
            ?? terms.Obligations[0];
        var progress = campaign.Progress.FirstOrDefault(item => item.ObligationId == selected.Id)
            ?? SponsorObligationProgress.Pending(selected.Id);
        _selectedObligation = selected.Id;
        RenderDeliverable(parent, team, campaign, selected, progress);

        var forecast = SponsorObligationsForecast.Build(team, SponsorObligationsService.Today, 90);
        NativeUi.Label(parent, UiText.T(
            $"Прогноз 90 дней · условная выплата {UiText.Money(forecast.ConditionalCredit)} · потенциальный штраф до {UiText.Money(forecast.MaximumPenalty)} · забронировано дней {forecast.ReservedRosterDays}.",
            $"90-day forecast · conditional credit {UiText.Money(forecast.ConditionalCredit)} · potential penalty up to {UiText.Money(forecast.MaximumPenalty)} · booked roster days {forecast.ReservedRosterDays}."), _font, 17, 42);
        NativeUi.Label(parent, UiText.T("Это условные строки договора; в кошелёк и базовый cash forecast они попадают только после фактической проводки.",
            "These are contingent contract lines; wallet and baseline cash forecast change only after a posted transaction."), _font, 16, 38);
    }

    private void RenderDeliverable(Transform parent, DataTeam team, SponsorCampaignRecord campaign,
        SponsorDeliverableTerms obligation, SponsorObligationProgress progress)
    {
        var today = SponsorObligationsService.Today;
        NativeUi.Label(parent, OfferLine(obligation), _font, 18, 48);
        if (progress.Status == SponsorDeliverableStatus.Completed)
        {
            NativeUi.Label(parent, UiText.T($"Выполнено {progress.CompletedOn:dd.MM.yyyy}; выплата {UiText.Money(progress.SettledCredit)}.",
                $"Completed {progress.CompletedOn:yyyy-MM-dd}; paid {UiText.Money(progress.SettledCredit)}."), _font, 19, 44);
            return;
        }
        if (progress.Status == SponsorDeliverableStatus.Missed)
        {
            NativeUi.Label(parent, UiText.T($"Пропущено; удержано {UiText.Money(progress.SettledPenalty)}.",
                $"Missed; penalty posted {UiText.Money(progress.SettledPenalty)}."), _font, 19, 44);
            return;
        }
        if (obligation.Kind == SponsorDeliverableKind.JerseyExposure)
        {
            var eligibleDays = progress.ExposureDays.Count(day => day.PlayerIds.Distinct(StringComparer.Ordinal).Count() >= obligation.RequiredPlayers);
            NativeUi.Label(parent, UiText.T($"Официальные match-days: {eligibleDays}/{obligation.RequiredMatchDays}; в каждом нужны 5 активных игроков.",
                $"Official match-days: {eligibleDays}/{obligation.RequiredMatchDays}; each needs five active starters."), _font, 19, 44);
            NativeUi.Label(parent, UiText.T("Экспозиция учитывается автоматически по подтверждённым игровым дням турнира и сохранённому составу.",
                "Exposure is counted automatically from confirmed tournament days and the recorded starting roster."), _font, 17, 42);
            return;
        }

        var nextFree = SponsorObligationsService.NextFreeDay(team, obligation, progress);
        if (progress.ScheduledOn != null)
            NativeUi.Label(parent, UiText.T($"Забронировано: {progress.ScheduledOn.Value:dd.MM.yyyy}.", $"Booked for {progress.ScheduledOn.Value:yyyy-MM-dd}."), _font, 18, 40);
        if (today > obligation.DueOn.Date)
            NativeUi.Label(parent, UiText.T($"Просрочка: удержание {UiText.Money(obligation.LatePenalty)} из выплаты; переназначить можно до {obligation.GraceEndsOn:dd.MM.yyyy}.",
                $"Late delivery reduces payment by {UiText.Money(obligation.LatePenalty)}; reschedule by {obligation.GraceEndsOn:yyyy-MM-dd}."), _font, 17, 42);

        if (progress.ScheduledOn?.Date == today)
        {
            RenderPlayerPicker(parent, team);
            var required = obligation.RequiredPlayers;
            NativeUi.Label(parent, UiText.T($"Выбрано {SelectedCount(team)}/{required} нужных игроков; участники потратят один тренировочный день.",
                $"Selected {SelectedCount(team)}/{required} required players; attendees spend one training day."), _font, 17, 40);
            NativeUi.Button(parent, UiText.T("Провести сегодня · списать день тренировки участников", "Run today · use attendees' training day"), _font, () =>
            {
                var players = CurrentPlayers(team).Where(player => _selectedPlayers.Contains(player.Id)).ToArray();
                _message = SponsorObligationsService.PerformActivity(team, obligation.Id, players)
                    ?? UiText.T("Активность записана. Участники заняли этот игровой день.", "Activity recorded. The selected players used this in-game day.");
                _selectedPlayers.Clear();
                Render();
            }, primary: true);
        }

        if (nextFree != null && progress.ScheduledOn?.Date != nextFree.Value.Date)
        {
            var label = progress.Status == SponsorDeliverableStatus.Scheduled
                ? UiText.T($"Переназначить на {nextFree.Value:dd.MM.yyyy}", $"Reschedule to {nextFree.Value:yyyy-MM-dd}")
                : UiText.T($"Назначить на {nextFree.Value:dd.MM.yyyy}", $"Book {nextFree.Value:yyyy-MM-dd}");
            NativeUi.Button(parent, label, _font, () =>
            {
                _message = SponsorObligationsService.Schedule(team, obligation.Id, nextFree.Value)
                    ?? UiText.T("Дата забронирована.", "Date booked.");
                _selectedPlayers.Clear();
                Render();
            });
        }
        else if (progress.Status == SponsorDeliverableStatus.Pending || progress.ScheduledOn?.Date != today)
        {
            NativeUi.Label(parent, UiText.T("Свободной даты до льготного срока нет.", "No free date remains before the grace period."), _font, 17, 38);
        }
    }

    private void RenderPlayerPicker(Transform parent, DataTeam team)
    {
        var players = CurrentPlayers(team);
        var row = NativeUi.Row(parent, "Attendees", 58);
        foreach (var player in players)
        {
            var name = IdentityAliasRuntime.PlayerNick(player);
            NativeUi.Button(row.transform, name, _font, () => TogglePlayer(player.Id), _selectedPlayers.Contains(player.Id), height: 58);
        }
    }

    private DataPlayer[] CurrentPlayers(DataTeam team)
    {
        var roster = team.GetMainSquadPlayers();
        if (roster == null) return Array.Empty<DataPlayer>();
        var result = new List<DataPlayer>();
        for (var index = 0; index < roster.Count; index++)
        {
            var player = roster[index];
            if (player?.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active && !string.IsNullOrWhiteSpace(player.Id))
                result.Add(player);
        }
        return result.ToArray();
    }

    private int SelectedCount(DataTeam team) =>
        CurrentPlayers(team).Count(player => _selectedPlayers.Contains(player.Id));

    private string OfferLine(SponsorDeliverableTerms obligation)
    {
        var kind = UiText.T(KindRussian(obligation.Kind), KindEnglish(obligation.Kind));
        var players = UiText.T($"{obligation.RequiredPlayers} игроков", $"{obligation.RequiredPlayers} players");
        var matches = obligation.RequiredMatchDays > 0
            ? UiText.T($" · {obligation.RequiredMatchDays} матч-дня", $" · {obligation.RequiredMatchDays} match-days")
            : "";
        var due = UiText.T(obligation.DueOn.ToString("dd.MM.yyyy"), obligation.DueOn.ToString("yyyy-MM-dd"));
        return UiText.T(
            $"{kind} · до {due} · {players}{matches} · выплата {UiText.Money(obligation.Reward)} · поздно −{UiText.Money(obligation.LatePenalty)}",
            $"{kind} · due {due} · {players}{matches} · reward {UiText.Money(obligation.Reward)} · late −{UiText.Money(obligation.LatePenalty)}");
    }

    private string StatusLabel(SponsorObligationProgress? progress) => progress?.Status switch
    {
        SponsorDeliverableStatus.Scheduled => UiText.T("дата назначена", "booked"),
        SponsorDeliverableStatus.Completed => UiText.T("готово", "complete"),
        SponsorDeliverableStatus.Missed => UiText.T("пропущено", "missed"),
        _ => UiText.T("ожидает", "pending")
    };

    private static string KindRussian(SponsorDeliverableKind kind) => kind switch
    {
        SponsorDeliverableKind.MediaDay => "Медиадень",
        SponsorDeliverableKind.Interview => "Интервью игрока",
        _ => "Экспозиция формы"
    };

    private static string KindEnglish(SponsorDeliverableKind kind) => kind switch
    {
        SponsorDeliverableKind.MediaDay => "Media day",
        SponsorDeliverableKind.Interview => "Player interview",
        _ => "Jersey exposure"
    };

    private void SelectRoster(bool academy)
    {
        _academy = academy;
        _selectedObligation = null;
        _selectedPlayers.Clear();
        _message = null;
        Render();
    }

    private void SelectObligation(string id)
    {
        _selectedObligation = id;
        _selectedPlayers.Clear();
        _message = null;
        Render();
    }

    private void TogglePlayer(string playerId)
    {
        if (!_selectedPlayers.Add(playerId)) _selectedPlayers.Remove(playerId);
        _message = null;
        Render();
    }

    private void Close()
    {
        _root.SetActive(false);
        UnityEngine.Object.Destroy(_root);
    }
}
