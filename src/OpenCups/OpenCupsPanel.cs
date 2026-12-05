using DualRoster.ClubManagement;
using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.OpenCups;

internal sealed class OpenCupsPanel
{
    private enum Roster { Main, Academy }

    private readonly GameObject _root;
    private readonly TMP_FontAsset _font;
    private GameObject? _body;
    private Roster _roster;
    private string? _message;

    private OpenCupsPanel(Transform parent)
    {
        _root = NativeUi.InPage(parent, "DualRosterOpenCups", out _font);
        Render();
    }

    internal static void Show(Transform parent) => _ = new OpenCupsPanel(parent);

    private void Close()
    {
        _root.SetActive(false);
        UnityEngine.Object.Destroy(_root);
    }

    private void Render()
    {
        if (_body != null)
        {
            _body.SetActive(false);
            UnityEngine.Object.Destroy(_body);
        }
        _body = NativeUi.Column(_root.transform, "OpenCupsBody", gap: 9);
        NativeUi.Stretch(_body, 64, 48, 64, 48);

        var heading = NativeUi.Row(_body.transform, "Heading");
        heading.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        NativeUi.Label(heading.transform, UiText.T("Открытые кубки → Региональный финал → Pro League",
            "Open Cups → Regional Finals → Pro League"), _font, 27);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, Close);
        close.GetComponent<LayoutElement>().preferredWidth = 150;
        close.GetComponent<LayoutElement>().flexibleWidth = 0;

        NativeUi.Label(_body.transform, UiText.T(
            "Маршрут использует турниры календаря игры. В следующий этап проходит только чемпион; слот появляется до посева. Сохрани минимум 3 из стартовых 5 игроков.",
            "This path uses tournaments already in the game calendar. Only the champion advances; the slot is added before the draw. Keep at least 3 of the original 5 starters."), _font, 19, 58);

        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        var tabs = NativeUi.Row(_body.transform, "Roster");
        NativeUi.Button(tabs.transform, UiText.Main, _font, () => Select(Roster.Main), _roster == Roster.Main);
        var academyButton = NativeUi.Button(tabs.transform, UiText.Academy, _font, () => Select(Roster.Academy), _roster == Roster.Academy);
        academyButton.interactable = academy != null;
        if (_message != null) NativeUi.Label(_body.transform, _message, _font, 19, 46);

        var team = _roster == Roster.Main ? main : academy;
        if (team == null)
        {
            NativeUi.Label(_body.transform, UiText.T("У клуба пока нет академии.", "Your club does not have an academy yet."), _font, 21);
            return;
        }
        if (!OpenCupsStore.TryRead(out var paths))
        {
            NativeUi.Label(_body.transform, UiText.T("Не удалось открыть данные этой карьеры. Текущий маршрут не менялся.",
                "This career's path data could not be read. The existing data was left unchanged."), _font, 21, 54);
            return;
        }

        var path = paths.FirstOrDefault(x => x.TeamId == team.Id);
        if (path != null)
        {
            RenderPath(_body.transform, path);
            if (path.Status == OpenCupsStatus.Active) return;
        }
        RenderOffers(_body.transform, team);
    }

    private void Select(Roster roster)
    {
        _roster = roster;
        _message = null;
        Render();
    }

    private void RenderPath(Transform parent, OpenCupsPath path)
    {
        var current = DataTournaments.Get(path.CurrentEventId);
        var heading = path.Stage switch
        {
            OpenCupsStage.OpenCup => UiText.T("Этап 1 · Открытый кубок", "Stage 1 · Open Cup"),
            OpenCupsStage.RegionalFinal => UiText.T("Этап 2 · Региональный финал", "Stage 2 · Regional Finals"),
            _ => FinalStageLabel(current)
        };
        NativeUi.Label(parent, heading, _font, 23, 43);
        NativeUi.Label(parent, current == null
            ? UiText.T("Событие не найдено в календаре: ", "Tournament missing from the calendar: ") + path.CurrentEventId
            : $"{current.Name} · {new DateTime(current.DateStart.Ticks):dd.MM.yyyy}–{new DateTime(current.DateEnd.Ticks):dd.MM.yyyy}", _font, 20, 48);

        if (path.Status == OpenCupsStatus.Active && path.Reason == OpenCupsReason.WaitingForRegistration)
        {
            if (path.Stage == OpenCupsStage.OpenCup)
            {
                var registration = current == null
                    ? UiText.T("Кубок отсутствует в календаре.", "The Cup is missing from the calendar.")
                    : UiText.T($"дата регистрации {new DateTime(current.DateRegistration.Ticks):dd.MM.yyyy}",
                        $"registration date {new DateTime(current.DateRegistration.Ticks):dd.MM.yyyy}");
                NativeUi.Label(parent, UiText.T(
                    $"Маршрут запланирован. Заявка подастся автоматически при открытии регистрации: {registration}.",
                    $"Path scheduled. Entry will be submitted automatically when registration opens: {registration}."), _font, 20, 54);
                return;
            }
            var next = DataTournaments.Get(path.NextEventId);
            NativeUi.Label(parent, next == null
                ? UiText.T("Победа подтверждена, но следующий турнир исчез из календаря.", "The win is confirmed, but the next tournament is missing from the calendar.")
                : UiText.T($"Победа подтверждена. Ожидается регистрация в «{next.Name}» до посева · {new DateTime(next.DateRegistration.Ticks):dd.MM.yyyy}.",
                    $"Win confirmed. Waiting for registration in {next.Name} before the draw · {new DateTime(next.DateRegistration.Ticks):dd.MM.yyyy}."), _font, 20, 54);
            return;
        }
        if (path.Status == OpenCupsStatus.Active)
        {
            NativeUi.Label(parent, UiText.T("Заявка подана. Результат проверяется по завершённым матчам турнира.",
                "Entry submitted. The result is checked from completed tournament matches."), _font, 20, 48);
            return;
        }

        var outcome = (path.Status, path.Reason) switch
        {
            (OpenCupsStatus.Complete, _) => UiText.T("Маршрут завершён: состав сыграл Pro League / финальный этап.", "Path complete: the roster played the Pro League / final stage."),
            (OpenCupsStatus.SlotMissed, OpenCupsReason.NextEventUnavailable) => UiText.T("Победа не дала слот: следующий native-турнир уже посеян, заполнен или занят вторым составом.", "The win had no slot: the next native event was already drawn, full, or held by the club's other roster."),
            (_, OpenCupsReason.CoreChanged) => UiText.T("Маршрут закрыт: осталось меньше 3 игроков из стартовой пятёрки.", "Path closed: fewer than 3 original starters remain."),
            (_, OpenCupsReason.NoFinalPlacement) => UiText.T("Маршрут закрыт: завершённый native-матч и место в турнире не найдены.", "Path closed: no completed native match and tournament placement were found."),
            _ => UiText.T("Маршрут закрыт: команда не стала чемпионом этапа.", "Path closed: the team did not win the stage.")
        };
        NativeUi.Label(parent, outcome, _font, 20, 54);
    }

    private void RenderOffers(Transform parent, DataTeam team)
    {
        var offers = OpenCupsRuntime.Offers(team, new DateTime(GlobalValues.CurrentDate.Ticks));
        if (offers.Count == 0)
        {
            NativeUi.Label(parent, OpenCupsRuntime.OfferUnavailableMessage(team, new DateTime(GlobalValues.CurrentDate.Ticks)), _font, 21, 68);
            return;
        }

        NativeUi.Label(parent, UiText.T("Доступные маршруты", "Available paths"), _font, 23, 38);
        var list = ClubOperationsPanel.Scroll(parent);
        foreach (var offer in offers)
        {
            var card = NativeUi.Column(list, "OpenCupOffer", 10, 4);
            NativeUi.Height(card, 266);
            card.AddComponent<Image>().color = new Color(.13f, .17f, .22f, 1);
            NativeUi.Label(card.transform,
                UiText.T("Открытый кубок · ", "Open Cup · ") + offer.OpenCupName + $" · {offer.OpenCupStart:dd.MM.yyyy}–{offer.OpenCupEnd:dd.MM.yyyy}", _font, 20, 42);
            NativeUi.Label(card.transform,
                UiText.T("Регистрация в кубок · ", "Open Cup registration · ") + $"{offer.OpenCupRegistrationDate:dd.MM.yyyy}", _font, 18, 32);
            NativeUi.Label(card.transform,
                UiText.T("Региональный финал · ", "Regional Finals · ") + offer.RegionalFinalName + $" · {offer.RegionalFinalStart:dd.MM.yyyy}–{offer.RegionalFinalEnd:dd.MM.yyyy}", _font, 19, 41);
            var finalLabel = offer.IsNamedProLeague
                ? UiText.T("Pro League · ", "Pro League · ")
                : UiText.T($"Tier {offer.ProLeagueTier} · запасной этап · ", $"Tier {offer.ProLeagueTier} event fallback · ");
            NativeUi.Label(card.transform, finalLabel + offer.ProLeagueName + $" · {offer.ProLeagueStart:dd.MM.yyyy}–{offer.ProLeagueEnd:dd.MM.yyyy}", _font, 19, 42);
            var action = offer.CanRegisterOpenCupNow
                ? UiText.Register(team.IsAcademy)
                : UiText.T("Запланировать маршрут", "Plan this path");
            NativeUi.Button(card.transform, action, _font, () => Start(team, offer.OpenCupId), true, 46);
        }
    }

    private string FinalStageLabel(DataTournament? tournament)
    {
        var actualProLeague = (tournament?.Name ?? "").Contains("Pro League", StringComparison.OrdinalIgnoreCase);
        return actualProLeague
            ? UiText.T("Этап 3 · Pro League", "Stage 3 · Pro League")
            : UiText.T($"Этап 3 · турнир Tier {tournament?.Tier}", $"Stage 3 · Tier {tournament?.Tier} event");
    }

    private void Start(DataTeam team, string cupId)
    {
        try
        {
            _message = OpenCupsRuntime.Start(team, cupId, new DateTime(GlobalValues.CurrentDate.Ticks)) ??
                UiText.T("Состав заявлен. Переходы будут зависеть от результатов матчей.", "Roster entered. Progression depends on match results.");
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Open Cups entry failed: {e.Message}");
            _message = UiText.T("Не удалось начать маршрут. Проверьте заявку и состав.", "The path could not be started. Check the entry and lineup.");
        }
        Render();
    }
}
