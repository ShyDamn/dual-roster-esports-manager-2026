using DualRoster.ClubManagement;
using DualRoster.Identity;
using DualRoster.Shared;
using DualRoster;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.AcademyPathway;

internal sealed class AcademyPathwayPanel
{
    private enum Page { Intake, Promotions, Market }
    private readonly GameObject _root;
    private readonly TMP_FontAsset _font;
    private GameObject? _body;
    private Page _page;
    private string? _status;
    private BundleOffer? _confirmation;

    private AcademyPathwayPanel(Transform parent)
    {
        _root = NativeUi.InPage(parent, "DualRosterAcademyPathway", out _font);
        Render();
    }

    internal static void Show(Transform parent) => Show(parent, GlobalValues.DataTeam);

    internal static void Show(Transform parent, DataTeam? contextTeam)
    {
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        if (!NativeAcademyAccessPolicy.CanManageAcademy(contextTeam?.Id, main?.Id, academy?.Id)) return;
        _ = new AcademyPathwayPanel(parent);
    }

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
        _body = NativeUi.Column(_root.transform, "AcademyPathwayBody", gap: 10);
        NativeUi.Stretch(_body, 64, 48, 64, 48);
        var heading = NativeUi.Row(_body.transform, "Heading");
        heading.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        NativeUi.Label(heading.transform, UiText.T("Набор и развитие академии", "Academy recruitment and development"), _font, 28);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, Close);
        close.GetComponent<LayoutElement>().preferredWidth = 150;
        close.GetComponent<LayoutElement>().flexibleWidth = 0;
        var tabs = NativeUi.Row(_body.transform, "Pages");
        Tab(tabs.transform, Page.Intake, UiText.T("Набор и просмотры", "Open intake and trials"));
        Tab(tabs.transform, Page.Promotions, UiText.T("Повышение в основу", "First-team promotion"));
        Tab(tabs.transform, Page.Market, UiText.T("Продажа пятёрки", "Roster sale"));
        if (_status != null) NativeUi.Label(_body.transform, _status, _font, 20, 45);
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        if (main == null || academy == null)
        {
            NativeUi.Label(_body.transform, UiText.T("У клуба нет академии.", "Your club has no academy."), _font);
            return;
        }
        var state = PathwayBook.Read(academy);
        if (state == null)
        {
            NativeUi.Label(_body.transform, Recruitment.StorageError, _font);
            return;
        }
        switch (_page)
        {
            case Page.Intake: RenderIntake(_body.transform, academy, state); break;
            case Page.Promotions: RenderPromotions(_body.transform, academy, main); break;
            case Page.Market: RenderMarket(_body.transform, academy, state.Listing); break;
        }
    }

    private void Tab(Transform parent, Page page, string text) => NativeUi.Button(parent, text, _font, () =>
    {
        _page = page;
        _confirmation = null;
        _status = null;
        Render();
    }, _page == page);

    private void RenderIntake(Transform parent, DataTeam academy, PathwayState state)
    {
        var header = NativeUi.Row(parent, "Intake");
        NativeUi.Label(header.transform, Recruitment.IsOpen(state)
            ? UiText.T($"Набор открыт до {state.RecruitmentOpenedOn!.Value.AddDays(21):dd.MM.yyyy}",
                         $"Intake open until {state.RecruitmentOpenedOn!.Value.AddDays(21):yyyy-MM-dd}")
            : UiText.T("Свободные агенты 16–20 лет", "Free agents aged 16–20"), _font, 22);
        var open = NativeUi.Button(header.transform, UiText.T("Открыть набор на 21 день", "Open intake for 21 days"), _font,
            () => Run(() => Recruitment.Open(academy), UiText.T("Набор открыт.", "Intake opened.")), true);
        open.interactable = !Recruitment.IsOpen(state);
        var list = ClubOperationsPanel.Scroll(parent);
        if (state.Trials.Length > 0)
            NativeUi.Label(list, UiText.T("Игроки на просмотре", "Players on trial"), _font, 23, 42);
        foreach (var trial in state.Trials)
        {
            var player = DataPlayers.Get(trial.PlayerId);
            var result = trial.State(AcademyOperations.Today, Recruitment.Eligible(player, academy));
            var status = result switch
            {
                TrialState.Ready => UiText.T("Просмотр завершён", "Trial completed"),
                TrialState.InProgress => UiText.T($"Просмотр до {trial.Ends:dd.MM.yyyy}", $"Trial until {trial.Ends:yyyy-MM-dd}"),
                _ when player?.TeamId == academy.Id => UiText.T("В академии", "Signed to the academy"),
                _ => UiText.T("Недоступен", "Unavailable")
            };
            var row = NativeUi.Row(list, "Trial", 56);
            var nick = player == null ? trial.PlayerId : IdentityAliasRuntime.PlayerNick(player);
            NativeUi.Label(row.transform, nick, _font, 22);
            NativeUi.Label(row.transform, status, _font, 19);
            if (player != null) NativeUi.Label(row.transform, $"{player.Rating:0.0}  ({player.Rating - trial.InitialRating:+0.0;-0.0;0.0})", _font, 18);
            if (result == TrialState.Ready && player != null)
                NativeUi.Button(row.transform, UiText.T("Предложить контракт", "Offer a contract"), _font, () =>
                {
                    var error = Recruitment.OpenContract(academy, player, Close);
                    if (error != null) { _status = error; Render(); }
                }, true);
            var remove = NativeUi.Button(row.transform, UiText.T("Убрать", "Remove"), _font,
                () => Run(() => Recruitment.RemoveTrial(academy, trial.PlayerId), UiText.T("Место освобождено.", "Trial place cleared.")));
            remove.GetComponent<LayoutElement>().preferredWidth = 130;
        }
        if (!Recruitment.IsOpen(state)) return;
        NativeUi.Label(list, UiText.T("Кандидаты", "Applicants"), _font, 23, 41);
        var applicants = Recruitment.Applicants(academy, state);
        if (applicants.Count == 0)
            NativeUi.Label(list, UiText.T("Подходящих свободных агентов пока нет.", "There are no eligible free agents yet."), _font);
        foreach (var player in applicants)
        {
            var row = NativeUi.Row(list, "Applicant", 52);
            NativeUi.Label(row.transform, IdentityAliasRuntime.PlayerNick(player) + $" · {player.Age}", _font, 22);
            NativeUi.Label(row.transform, UiText.T($"Рейтинг {player.Rating:0.0}", $"Rating {player.Rating:0.0}"), _font, 19);
            var invite = NativeUi.Button(row.transform, UiText.T("Просмотр · 14 дней", "Trial · 14 days"), _font,
                () => Run(() => Recruitment.Invite(academy, player), UiText.T("Просмотр начался.", "Trial started.")));
            invite.interactable = state.Trials.Length < 5;
        }
    }

    private void RenderPromotions(Transform parent, DataTeam academy, DataTeam main)
    {
        NativeUi.Label(parent, UiText.T("При повышении сохраняются действующий контракт и стартовая пятёрка основы.",
            "Promotion keeps the current contract and the main team's starting five."), _font, 19, 44);
        var list = ClubOperationsPanel.Scroll(parent);
        foreach (var player in academy.GetMainSquadThenBench())
        {
            if (player == null) continue;
            var row = NativeUi.Row(list, "Promotion", 57);
            NativeUi.Label(row.transform, IdentityAliasRuntime.PlayerNick(player), _font, 22);
            NativeUi.Label(row.transform, UiText.Money(player.Contract?.Salary ?? 0) + UiText.T(" в месяц", " per month"), _font, 19);
            NativeUi.Button(row.transform, UiText.T("Повысить", "Promote"), _font,
                () => Run(() => AcademyMarket.Promote(academy, main, player), UiText.T("Игрок переведён в основу.", "Player promoted.")));
        }
    }

    private void RenderMarket(Transform parent, DataTeam academy, AcademyListing? listing)
    {
        var list = ClubOperationsPanel.Scroll(parent);
        if (_confirmation is { } offer)
        {
            NativeUi.Label(list, UiText.T($"Продать пятёрку и тренера клубу {IdentityAliasRuntime.TeamDisplayName(offer.Buyer)} за {UiText.Money(offer.Listing.Price)}?",
                $"Sell the five starters and their coach to {IdentityAliasRuntime.TeamDisplayName(offer.Buyer)} for {UiText.Money(offer.Listing.Price)}?"), _font, 25, 68);
            var action = NativeUi.Row(list, "SaleConfirmation");
            NativeUi.Button(action.transform, UiText.T("Назад", "Back"), _font, () => { _confirmation = null; Render(); });
            NativeUi.Button(action.transform, UiText.T("Подтвердить продажу", "Confirm sale"), _font, () =>
            {
                _confirmation = null;
                Run(() => AcademyMarket.Accept(academy, offer), UiText.T("Сделка проведена, деньги в бюджете академии.", "Sale completed. The academy received the fee."));
            }, true);
            return;
        }
        if (listing == null || listing.ExpiresOn < AcademyOperations.Today || AcademyMarket.IsSettled(listing))
        {
            if (listing != null && AcademyMarket.IsSettled(listing))
                NativeUi.Label(list, UiText.T("Последняя продажа  ", "Last sale  ") + UiText.Money(listing.Price), _font, 24, 50);
            NativeUi.Label(list, UiText.T("Одна сделка за пять стартовых игроков и их тренера.",
                "One deal for the five starters and their coach."), _font, 21);
            NativeUi.Button(list, UiText.T("Выставить состав на продажу", "List the roster for sale"), _font,
                () => Run(() => AcademyMarket.List(academy), UiText.T("Состав выставлен.", "Roster listed.")), true);
            return;
        }
        var summary = NativeUi.Row(list, "ActiveListing", 56);
        NativeUi.Label(summary.transform, UiText.T("Цена состава  ", "Asking price  ") + UiText.Money(listing.Price), _font, 23);
        NativeUi.Button(summary.transform, UiText.T("Снять с продажи", "Withdraw listing"), _font,
            () => Run(() => AcademyMarket.Withdraw(academy), UiText.T("Состав снят с продажи.", "Roster listing withdrawn.")));
        var players = listing.Players.Select(id => DataPlayers.Get(id)).Where(x => x != null).Select(p => IdentityAliasRuntime.PlayerNick(p));
        NativeUi.Label(list, string.Join(" · ", players) + "  +  " + (DataStaffs.Get(listing.CoachId)?.Nick ?? listing.CoachId), _font, 19);
        if (!listing.CanReceiveOffers(AcademyOperations.Today))
        {
            NativeUi.Label(list, UiText.T($"Предложения с {listing.RespondOn:dd.MM.yyyy}", $"Offers from {listing.RespondOn:yyyy-MM-dd}"), _font);
            return;
        }
        var offers = AcademyMarket.Offers(academy, listing);
        if (offers.Count == 0)
            NativeUi.Label(list, UiText.T("Сейчас нет доступных покупателей на этот состав.", "There are no eligible buyers for this roster right now."), _font, 20);
        foreach (var buyerOffer in offers)
            NativeUi.Button(list, IdentityAliasRuntime.TeamDisplayName(buyerOffer.Buyer) + " · " + UiText.Money(listing.Price), _font,
                () => { _confirmation = buyerOffer; Render(); });
    }

    private void Run(Func<string?> operation, string success)
    {
        try { _status = operation() ?? success; }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Academy operation failed: {e.Message}");
            _status = UiText.T("Операция не завершилась. Проверь состав и бюджет.", "The operation was interrupted. Check the roster and budget.");
        }
        Render();
    }
}
