using HarmonyLib;
using DualRoster.Shared;
using TMPro;
using UnityEngine.UI;

namespace DualRoster.NationalWorldCup;

internal static class NationalCallUpMail
{
    private const string RussianSubject = "Вызов игроков в сборную ENC";
    private const string EnglishSubject = "ENC national team call-up";

    internal static void Offer(DataTournament tournament)
    {
        if (GlobalValues.DataTeam == null || DataEmails.Emails == null || NationalCupStore.Open() is not { } store) return;
        var edition = store.Get(tournament.Id);
        if (edition?.Released != null || DataEmails.Emails.ToArray().Any(email => IsCallUp(email) &&
                email.Author.AuthorId == tournament.Id)) return;
        if (edition == null)
        {
            var players = NationalTeamsRuntime.Select(tournament, true).SelectMany(team => team.PlayerIds)
                .Select(DataPlayers.Get).Where(player => player != null && !string.IsNullOrEmpty(player.TeamId) &&
                    Rules.IsPlayerTeam(DataTeams.Get(player.TeamId))).ToDictionary(player => player.Id, player => player.TeamId,
                        StringComparer.Ordinal);
            if (players.Count == 0) return;
            edition = new(tournament.Id, players.Keys.ToArray(), null, Array.Empty<NationalCupRoster>(), players);
            store.Write(edition);
        }
        var names = string.Join(", ", edition.Nominees.Select(id => DataPlayers.Get(id)?.Nick ?? id));
        var email = new DataEmail(EmailAuthorFactory.Create(tournament), true);
        email.Initialize();
        email.Date = GlobalValues.CurrentDate;
        email.Subject = UiText.T(RussianSubject, EnglishSubject);
        email.Greetings = "";
        email.Closing = "";
        email.BodyBeforeContent = UiText.T(
            $"Сборные запросили игроков клуба на Esports Nations Cup. Вызов получили {names}. Решение можно принять до начала отбора. После турнира игроки продолжат выступать за свои клубы.",
            $"National teams have asked to release your players for Esports Nations Cup. Called up: {names}. Reply before qualification. Players continue with their clubs when the event ends.");
        email.BodyAfterContent = "";
        email.IsActive = true;
        DataEmails.Add(email);
    }

    internal static bool CanReply(DataEmail? email) => IsCallUp(email) && email!.IsActive &&
        DataTournaments.Get(email.Author.AuthorId) is { State: TournamentState.Upcoming or TournamentState.Registration } tournament &&
        GlobalValues.CurrentDate.Ticks < tournament.DateQualification.Ticks;

    internal static void Reply(DataEmail email, bool release)
    {
        if (!CanReply(email) || NationalCupStore.Open() is not { } store ||
            store.Get(email.Author.AuthorId) is not { Released: null } edition) return;
        store.Write(edition with { Released = release });
        email.BodyAfterContent = release
            ? UiText.T("Отпуск игроков согласован.", "Player release approved.")
            : UiText.T("Клуб отказал в отпуске игроков.", "Player release declined.");
        DataEmails.Deactivate(email);
    }

    private static bool IsCallUp(DataEmail? email) => email is { IsIncoming: true, Author: not null, Content: null } &&
        email.Subject is RussianSubject or EnglishSubject;
}

[HarmonyPatch]
internal static class NationalCallUpMailView
{
    private static NationalCallUpMailViewState? _state;

    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(EmailView), nameof(EmailView.Init), new[] { typeof(DataEmail) });
        yield return AccessTools.Method(typeof(EmailView), nameof(EmailView.Refresh));
    }

    private static void Prefix(EmailView __instance)
    {
        if (_state?.View != __instance) return;
        _state.Restore();
        _state = null;
    }

    private static void Postfix(EmailView __instance)
    {
        var email = __instance.GetEmail();
        if (!NationalCallUpMail.CanReply(email) || __instance._footerContainer == null || __instance._btnContainer == null ||
            __instance._confirmBtn == null || __instance._cancelBtn == null) return;
        try
        {
            _state = new(__instance);
            _state.Show(email);
        }
        catch (Exception error)
        {
            Prefix(__instance);
            Plugin.Logger.LogWarning($"ENC call-up actions could not be displayed: {error.Message}");
        }
    }

    private sealed class NationalCallUpMailViewState
    {
        private readonly ReplyButton _release;
        private readonly ReplyButton _keep;
        private readonly bool _footer;
        private readonly bool _buttons;
        internal EmailView View { get; }

        internal NationalCallUpMailViewState(EmailView view)
        {
            View = view;
            _footer = view._footerContainer.activeSelf;
            _buttons = view._btnContainer.activeSelf;
            _release = new(view._confirmBtn, view._confirmBtnText);
            _keep = new(view._cancelBtn, view._cancelBtnText);
        }

        internal void Show(DataEmail email)
        {
            View.FitBodyToFooter(true);
            View._footerContainer.SetActive(true);
            View._btnContainer.SetActive(true);
            _release.Bind(UiText.T("Отпустить в сборную", "Release for ENC"), () => Reply(email, true));
            _keep.Bind(UiText.T("Оставить в клубе", "Keep at club"), () => Reply(email, false));
        }

        internal void Restore()
        {
            _release.Restore();
            _keep.Restore();
            View._footerContainer.SetActive(_footer);
            View._btnContainer.SetActive(_buttons);
        }

        private void Reply(DataEmail email, bool release)
        {
            try
            {
                NationalCallUpMail.Reply(email, release);
                if (View != null && View.gameObject.activeInHierarchy) View.Refresh();
            }
            catch (Exception error) { Plugin.Logger.LogWarning($"ENC call-up response could not be saved: {error.Message}"); }
        }
    }

    private sealed class ReplyButton
    {
        private readonly Button _button;
        private readonly TMP_Text? _label;
        private readonly Button.ButtonClickedEvent _listeners;
        private readonly string? _text;
        private readonly bool _visible;
        private readonly bool _interactable;

        internal ReplyButton(Button button, TMP_Text? label)
        {
            _button = button;
            _label = label == null ? button.GetComponentInChildren<TMP_Text>(true) : label;
            _listeners = button.onClick;
            _text = _label?.text;
            _visible = button.gameObject.activeSelf;
            _interactable = button.interactable;
        }

        internal void Bind(string caption, Action action)
        {
            _button.onClick = new Button.ButtonClickedEvent();
            _button.onClick.AddListener((UnityEngine.Events.UnityAction)action);
            if (_label != null) _label.text = caption;
            _button.interactable = true;
            _button.gameObject.SetActive(true);
        }

        internal void Restore()
        {
            _button.onClick = _listeners;
            if (_label != null) _label.text = _text;
            _button.interactable = _interactable;
            _button.gameObject.SetActive(_visible);
        }
    }
}
