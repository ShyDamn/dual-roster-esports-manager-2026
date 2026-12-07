using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.CoachStandIns;

internal sealed class CoachStandInView
{
    internal const string ControlName = "DualRosterCoachStandIn";

    private readonly Button _button;
    private readonly TMP_Text _label;
    private readonly TournamentOverview _overview;
    private DataTeam? _team;

    internal CoachStandInView(Transform parent, TMP_FontAsset font, TournamentOverview overview)
    {
        _overview = overview;
        _button = NativeUi.Button(parent, "", font, Apply, height: 38);
        _button.name = ControlName;
        _label = _button.GetComponentInChildren<TMP_Text>();
        _button.gameObject.SetActive(false);
    }

    internal static void BindAfterRegistration(TournamentOverview overview)
    {
        if (overview._registrationYes == null) return;
        var parent = overview._registrationYes.transform.parent;
        var existing = parent.Find(ControlName);
        if (existing != null)
        {
            existing.gameObject.SetActive(false);
            existing.SetParent(null, false);
            UnityEngine.Object.Destroy(existing.gameObject);
        }

        if (overview._tournament is not { State: not TournamentState.Registration and not TournamentState.Finished } tournament ||
            GlobalValues.DataTeam is not { } team || overview._name?.font is not { } font ||
            !ShouldShow(tournament, CoachStandInService.Inspect(tournament, team))) return;

        var control = new CoachStandInView(parent, font, overview);
        var rect = control._button.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
        rect.anchoredPosition = new Vector2(-16, -12);
        rect.sizeDelta = new Vector2(360, 38);
        control._button.GetComponent<LayoutElement>().ignoreLayout = true;
        control.Refresh(tournament, team);
    }

    internal void Refresh(DataTournament tournament, DataTeam? team)
    {
        _team = team;
        var offer = team == null ? null : CoachStandInService.Inspect(tournament, team);
        _button.gameObject.SetActive(offer != null && ShouldShow(tournament, offer));
        if (!_button.gameObject.activeSelf || offer == null || offer.Coach == null) return;

        _button.interactable = offer.CanActivate || offer.CanDeclare;
        var nick = offer.Coach.Nick;
        _label.text = offer.IsActive ? UiText.T($"Замена: {nick}", $"Stand-in: {nick}") :
            offer.CanActivate ? UiText.T($"В быстрый матч: {nick}", $"Field {nick} in quick match") :
            offer.IsDeclared ? UiText.T($"Запасной: {nick}", $"Substitute: {nick}") :
            UiText.T($"В запас: {nick}", $"Register {nick} as sub");
    }

    private static bool ShouldShow(DataTournament tournament, CoachStandInOffer offer) =>
        offer.Coach != null && (offer.CanActivate || offer.IsActive || offer.IsDeclared ||
            offer.CanDeclare && (tournament.Tier == TournamentType.Major || offer.Injured != null));

    private void Apply()
    {
        if (_overview._tournament is not { } tournament || _team is not { } team) return;
        var offer = CoachStandInService.Inspect(tournament, team);
        string? reason = offer.Reason;
        var applied = offer.CanActivate && offer.Injured is { } injured
            ? CoachStandInService.TryActivate(tournament, team, injured.Id, out reason)
            : offer.CanDeclare && CoachStandInService.TryDeclare(tournament, team, out reason);
        if (applied) _overview.Renew();
        else if (!string.IsNullOrWhiteSpace(reason)) _label.text = reason;
    }
}
