using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.Bounty;

internal sealed class BountyCupPanel
{
    private readonly GameObject _root;
    private readonly TMP_FontAsset _font;
    private GameObject? _body;
    private string? _notice;

    private BountyCupPanel(Transform parent)
    {
        _root = NativeUi.InPage(parent, "DualRosterBountyCup", out _font);
        Render();
    }

    internal static void Show(Transform parent) => _ = new BountyCupPanel(parent);

    private void Render()
    {
        if (_body != null)
        {
            _body.SetActive(false);
            UnityEngine.Object.Destroy(_body);
        }

        _body = NativeUi.Column(_root.transform, "BountyCupBody", 0, 10);
        NativeUi.Stretch(_body, 64, 42, 64, 42);
        var heading = NativeUi.Row(_body.transform, "BountyCupHeading", 48);
        heading.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        NativeUi.Label(heading.transform, UiText.T("BLAST Bounty Cup · внутриигровой кубок", "BLAST Bounty Cup · in-mod cup"), _font, 27);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, () =>
        {
            _root.SetActive(false);
            UnityEngine.Object.Destroy(_root);
        });
        var closeLayout = close.GetComponent<LayoutElement>();
        closeLayout.preferredWidth = 150;
        closeLayout.flexibleWidth = 0;

        NativeUi.Label(_body.transform, UiText.T(
            "Вымышленный кубок Dual Roster, не официальный турнир BLAST. Восемь клубов посеяны по актуальному рейтингу; ваша основа входит под №5 Wildcard и выбирает первой. Все серии идут через нативный календарь и симулятор матча. Призы начисляются только во внутриигровой бюджет клуба; штатного турнирного фонда у кубка нет.",
            "A fictional Dual Roster cup, not an official BLAST event. Eight clubs are seeded from the current in-game ranking; your main roster enters as the #5 Wildcard and picks first. Series use the native calendar and match simulator. Prizes go only to the in-game club budget; the cup has no standard tournament prize fund."), _font, 17, 112);
        if (_notice != null) NativeUi.Label(_body.transform, _notice, _font, 19, 50);

        var today = new DateTime(GlobalValues.CurrentDate.Ticks);
        var main = GlobalValues.DataTeam;
        var state = BountyRuntime.Current(today.Year);
        if (state == null)
        {
            if (main == null)
            {
                NativeUi.Label(_body.transform, UiText.T("Основной клуб не найден.", "The main club is unavailable."), _font, 21, 48);
                return;
            }
            NativeUi.Label(_body.transform, UiText.T(
                $"Доступность: кубок {today.Year} ещё не использован. Повторный старт в том же году невозможен.",
                $"Eligibility: the {today.Year} cup has not been used. It cannot be restarted during the same year."), _font, 20, 44);
            NativeUi.Button(_body.transform, UiText.T("Зарегистрировать основу Wildcard", "Enter the main roster as Wildcard"), _font, () =>
            {
                var started = BountyRuntime.StartForUser(main, today);
                _notice = started.Message;
                Render();
            }, true, 56);
            return;
        }

        if (main == null || state.UserTeamId != main.Id)
        {
            NativeUi.Label(_body.transform, UiText.T("Этот кубок сохранён за другим клубом.", "This cup belongs to a different club."), _font, 21, 48);
            return;
        }

        var phaseLabel = state.Phase switch
        {
            BountyCupPhase.Drafting => UiText.T("Выбор соперников", "Opponent draft"),
            BountyCupPhase.Ready => UiText.T("Матчи назначены", "Matches scheduled"),
            BountyCupPhase.InProgress => UiText.T("Идёт раунд", "Round in progress"),
            _ => UiText.T("Кубок завершён", "Cup completed")
        };
        NativeUi.Label(_body.transform, UiText.T(
            $"Сезон {state.SeasonYear} · раунд {state.Round}/{BountyPolicy.RoundCount(state.EntrantCount)} · {phaseLabel}",
            $"Season {state.SeasonYear} · round {state.Round}/{BountyPolicy.RoundCount(state.EntrantCount)} · {phaseLabel}"), _font, 22, 44);
        var user = state.Team(main.Id);
        NativeUi.Label(_body.transform, UiText.T(
            $"Ваш банк: {UiText.Money(user.BankedAmount)} · под риском в следующем матче: {UiText.Money(user.StakedAmount)}",
            $"Your bank: {UiText.Money(user.BankedAmount)} · at risk in the next match: {UiText.Money(user.StakedAmount)}"), _font, 22, 44);

        if (state.UsedPreDrawnFixtures)
            NativeUi.Label(_body.transform, UiText.T(
                "У этого раунда уже были назначены нативные матчи. Кубок сохранил эти пары, выбор соперника пропущен.",
                "Native fixtures already existed for this round. The cup kept those pairings and skipped opponent selection."), _font, 18, 52);

        if (state.CurrentPickerTeamId == main.Id)
        {
            NativeUi.Label(_body.transform, UiText.T(
                "Выбирай соперника из верхней корзины. Чем выше его bounty, тем больше сумма, которую можно выиграть.",
                "Choose an opponent from the top pot. A larger bounty means more prize money to win."), _font, 18, 52);
            foreach (var opponentId in state.AvailableOpponentIds)
            {
                var opponent = state.Team(opponentId);
                NativeUi.Button(_body.transform,
                    UiText.T($"#{opponent.Seed} {opponent.Name} · на кону {UiText.Money(opponent.StakedAmount)}",
                        $"#{opponent.Seed} {opponent.Name} · bounty at stake {UiText.Money(opponent.StakedAmount)}"),
                    _font, () =>
                    {
                        var result = BountyRuntime.ChooseForUser(opponentId, state.SeasonYear);
                        _notice = result.Error;
                        Render();
                    }, opponent.InitialBounty == state.AvailableOpponentIds.Max(id => state.Team(id).InitialBounty));
            }
        }

        if (state.CurrentRoundMatches.Count > 0)
        {
            NativeUi.Label(_body.transform, UiText.T("Матчи раунда", "Round matches"), _font, 21, 36);
            foreach (var match in state.CurrentRoundMatches)
            {
                var first = state.Team(match.Team1Id);
                var second = state.Team(match.Team2Id);
                var status = match.Completed
                    ? UiText.T($"победитель: {state.Team(match.WinnerId!).Name}", $"winner: {state.Team(match.WinnerId!).Name}")
                    : MatchStorage.Get(match.MatchId) is { } nativeMatch
                        ? new DateTime(nativeMatch.Date.Ticks).ToString("dd.MM.yyyy")
                        : UiText.T("назначается", "being scheduled");
                NativeUi.Label(_body.transform, $"#{first.Seed} {first.Name} — #{second.Seed} {second.Name} · {status}", _font, 17, 42);
            }
        }

        if (state.Phase == BountyCupPhase.Completed)
        {
            var champion = state.Teams.SingleOrDefault(team => !team.Eliminated);
            NativeUi.Label(_body.transform, champion == null
                ? UiText.T("Итоговый победитель не найден.", "The cup winner could not be resolved.")
                : UiText.T($"Победитель: {champion.Name} · банк: {UiText.Money(champion.BankedAmount)}",
                    $"Winner: {champion.Name} · bank: {UiText.Money(champion.BankedAmount)}"), _font, 22, 48);
        }
    }
}
