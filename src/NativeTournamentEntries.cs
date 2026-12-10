using DualRoster.LanVisas;
using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster;

internal sealed class NativeTournamentEntries
{
    private const string Name = "DualRosterTournamentEntries";
    private readonly GameObject _root;
    private readonly RosterEntry _main;
    private readonly RosterEntry _academy;
    internal TournamentOverview View { get; }

    internal NativeTournamentEntries(TournamentOverview view)
    {
        View = view;
        var original = view._registrationYes.transform;
        var font = view._name.font ?? throw new InvalidOperationException("The tournament font is unavailable.");
        _root = NativeUi.Row(original.parent, Name);
        _root.SetActive(false);
        try
        {
            NativeUi.Stretch(_root, 16, 4, 16, 42);
            var layout = _root.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 20;
            _main = new RosterEntry(_root.transform, font, false, () => Act(false), view);
            _academy = new RosterEntry(_root.transform, font, true, () => Act(true), view);
        }
        catch
        {
            UnityEngine.Object.Destroy(_root);
            throw;
        }
    }

    internal bool Refresh()
    {
        var tournament = View._tournament;
        var main = GlobalValues.DataTeam;
        var visible = tournament?.State == TournamentState.Registration && main != null;
        _root.SetActive(visible);
        if (!visible) return false;
        _main.Refresh(tournament!, main!);
        _academy.Refresh(tournament!, main!.GetAcademyTeam());
        return true;
    }

    internal void Discard()
    {
        if (_root == null) return;
        _root.SetActive(false);
        UnityEngine.Object.Destroy(_root);
    }

    private DataTeam? Team(bool academy) => academy ? GlobalValues.DataTeam?.GetAcademyTeam() : GlobalValues.DataTeam;

    private void Act(bool academy)
    {
        if (View._tournament is not { State: TournamentState.Registration } tournament || Team(academy) is not { } team) return;
        if (Rules.Registered(tournament, team))
        {
            TournamentEngine.Instance.UnregisterPlayer(tournament, team);
            View.Renew();
        }
        else if (Rules.CannotEnter(tournament, team) == null)
        {
            PopupCreator.Instance.RegisterForTournament(tournament, team, (Action)(() => View.Renew()));
        }
    }

    private sealed class RosterEntry
    {
        private readonly GameObject _column;
        private readonly TMP_Text _status, _entryLabel, _visaLabel;
        private readonly Button _entry, _visa;
        private readonly bool _academy;
        private readonly CoachStandIns.CoachStandInView _coach;
        private DataTeam? _team;
        private (string Tournament, string Team, long Day, bool Registered, int Revision)? _visaState;

        internal RosterEntry(Transform parent, TMP_FontAsset font, bool academy, Action entry, TournamentOverview overview)
        {
            _academy = academy;
            _column = NativeUi.Column(parent, academy ? "AcademyEntry" : "MainEntry", gap: 2);
            NativeUi.Height(_column, 68);
            _status = NativeUi.Label(_column.transform, "", font, 18, 25);
            var actions = NativeUi.Row(_column.transform, "Actions", 38);
            var row = actions.GetComponent<HorizontalLayoutGroup>();
            row.spacing = 6;
            row.childForceExpandWidth = false;
            _entry = NativeUi.Button(actions.transform, "", font, entry, height: 38);
            _entryLabel = _entry.GetComponentInChildren<TMP_Text>();
            _coach = new CoachStandIns.CoachStandInView(actions.transform, font, overview);
            _visa = NativeUi.Button(actions.transform, "", font, () =>
            {
                if (overview._tournament is { State: TournamentState.Registration } tournament && _team is { } team)
                    TournamentVisaActionPatch.Open(overview, tournament, team, TournamentVisaActionPatch.Title(_academy));
            }, height: 38);
            _visa.name = TournamentVisaActionPatch.InlineControlName;
            _visaLabel = _visa.GetComponentInChildren<TMP_Text>();
            var visaLayout = _visa.GetComponent<LayoutElement>();
            visaLayout.minWidth = 76;
            visaLayout.preferredWidth = 84;
            visaLayout.flexibleWidth = 0;
            _visa.gameObject.SetActive(false);
        }

        internal void Refresh(DataTournament tournament, DataTeam? team)
        {
            _team = team;
            _column.SetActive(team != null);
            if (team == null) return;

            var registered = Rules.Registered(tournament, team);
            var reason = registered ? null : Rules.CannotEnter(tournament, team);
            var roster = _academy ? UiText.Academy : UiText.Main;
            _status.text = $"{roster} · " + (registered ? UiText.T("заявка подана", "registered") :
                reason ?? UiText.T("может участвовать", "eligible"));
            _entryLabel.text = registered ? UiText.T("Снять заявку", "Withdraw entry") :
                _academy ? UiText.T("Заявить академию", "Enter academy") : UiText.T("Заявить основу", "Enter main roster");
            _entry.interactable = registered || reason == null;
            _entry.targetGraphic.color = registered ? new Color(.16f, .20f, .27f, 1) : new Color(.05f, .39f, .36f, 1);
            _coach.Refresh(tournament, team);
            var visaState = (tournament.Id, team.Id, GlobalValues.CurrentDate.Ticks, registered, TournamentVisaActionPatch.NoticeRevision);
            if (_visaState != visaState)
            {
                _visaState = visaState;
                _visa.gameObject.SetActive(registered && TournamentVisaActionPatch.CanShow(tournament, team));
            }
            if (_visa.gameObject.activeSelf) _visaLabel.text = UiText.T("Визы", "Visas");
        }
    }
}
