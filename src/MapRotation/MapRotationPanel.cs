using DualRoster.ClubManagement;
using DualRoster.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.MapRotation;

internal sealed class MapRotationPanel
{
    internal const string RootName = "DualRosterMapRotation";
    private readonly GameObject _root;
    private readonly TMP_FontAsset _font;
    private GameObject? _body;
    private int _outgoing = (int)MapType.Overpass;
    private int _incoming = (int)MapType.Cache;
    private string? _notice;

    private MapRotationPanel(Transform parent)
    {
        _root = NativeUi.InPage(parent, RootName, out _font);
        Render();
    }

    internal static void Show(Transform parent)
    {
        if (parent.Find(RootName)?.gameObject.activeSelf != true) _ = new MapRotationPanel(parent);
    }

    private void Render()
    {
        if (_body != null) { _body.SetActive(false); UnityEngine.Object.Destroy(_body); }
        _body = NativeUi.Column(_root.transform, "MapRotationBody", 0, 12);
        NativeUi.Stretch(_body, 24, 24, 24, 20);
        var heading = NativeUi.Row(_body.transform, "MapRotationHeading", 48);
        heading.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        NativeUi.Label(heading.transform, UiText.T("Ротация карт и буткемп", "Map rotation and bootcamp"), _font, 28);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, () =>
        {
            _root.SetActive(false);
            UnityEngine.Object.Destroy(_root);
        });
        close.GetComponent<LayoutElement>().preferredWidth = 150;
        close.GetComponent<LayoutElement>().flexibleWidth = 0;
        var body = ClubOperationsPanel.Scroll(_body.transform);
        var active = MapRotationService.ActivePool;
        NativeUi.Label(body, UiText.T("Активный пул", "Active pool") + "  ·  " + string.Join(" · ", active.Select(MapName)), _font, 22, 60);
        if (_notice != null) NativeUi.Label(body, _notice, _font, 20, 48);

        if (MapRotationService.State() is not { } state || GlobalValues.DataTeam is not { } main)
        {
            NativeUi.Label(body, MapRotationService.StorageError, _font, 20, 54);
            return;
        }
        if (state.Rotation is { } plan) ShowPlan(body, main, state, plan);
        if (MapRotationService.CanAnnounce(state)) ShowPlanner(body, active);
    }

    private void ShowPlan(Transform body, DataTeam main, MapRotationState state, RotationPlan plan)
    {
        var date = plan.Effective;
        NativeUi.Label(body, UiText.T(
            $"{date:dd.MM.yyyy} · {MapName(plan.Outgoing)} → {MapName(plan.Incoming)}",
            $"{date:yyyy-MM-dd} · {MapName(plan.Outgoing)} → {MapName(plan.Incoming)}"), _font, 25, 54);
        NativeUi.Label(body, UiText.T(
            "Новые турниры перейдут на этот пул. Уже начатые турниры доиграют с прежними картами.",
            "New events use the updated pool. Events already underway retain their maps."), _font, 18, 56);
        var teams = NativeUi.Row(body, "CampOptions", 100).transform;
        ShowRosterCamp(teams, main, UiText.Main, state);
        if (main.GetAcademyTeam() is { } academy) ShowRosterCamp(teams, academy, UiText.Academy, state);
        NativeUi.Label(body, UiText.T("Во время буткемпа команда тренирует новую карту.",
            "At bootcamp the roster practices the incoming map."), _font, 18, 40);
    }

    private void ShowRosterCamp(Transform body, DataTeam team, string roster, MapRotationState state)
    {
        var card = NativeUi.Column(body, "RosterCamp", 12, 6);
        if (MapRotationService.PaidCamp(team, state) is { } camp)
        {
            NativeUi.Label(card.transform, roster + " · " + UiText.T(
                $"{camp.Starts:dd.MM}–{camp.Ends:dd.MM} · занятий {camp.Sessions.Count(s => s.Date <= MapRotationService.Today)}/{MapCamp.Duration}",
                $"{camp.Starts:dd MMM}–{camp.Ends:dd MMM} · sessions {camp.Sessions.Count(s => s.Date <= MapRotationService.Today)}/{MapCamp.Duration}"), _font, 21, 48);
            return;
        }
        if (state.Rotation?.BookingOpen(MapRotationService.Today) != true) return;
        NativeUi.Button(card.transform, roster + " · " +
            UiText.T($"Буткемп на {MapCamp.Duration} дней", $"Book {MapCamp.Duration}-day bootcamp") +
            " · " + UiText.Money(MapRotationService.Cost(team)), _font,
            () =>
            {
                _notice = MapRotationService.BookCamp(team) ?? UiText.T("Буткемп оплачен, занятия начнутся завтра.", "Bootcamp paid. Sessions start tomorrow.");
                Render();
            });
    }

    private void ShowPlanner(Transform body, int[] active)
    {
        var reserve = MapRotationService.SupportedPool.Except(active).ToArray();
        if (active.Length != 7 || reserve.Length == 0) return;
        if (!active.Contains(_outgoing)) _outgoing = active[0];
        if (!reserve.Contains(_incoming)) _incoming = reserve[0];
        var selection = NativeUi.Row(body, "MapSelection", 50);
        NativeUi.Button(selection.transform, UiText.T("Убрать", "Remove") + " · " + MapName(_outgoing), _font, () => { _outgoing = Next(active, _outgoing); Render(); });
        NativeUi.Button(selection.transform, UiText.T("Ввести", "Add") + " · " + MapName(_incoming), _font, () => { _incoming = Next(reserve, _incoming); Render(); });
        var effective = MapRotationService.Today.AddDays(RotationPlan.NoticeDays);
        NativeUi.Button(body, UiText.T($"Объявить ротацию на {effective:dd.MM.yyyy}", $"Announce rotation for {effective:dd MMM yyyy}"), _font, () =>
        {
            _notice = MapRotationService.Announce(_outgoing, _incoming) ?? UiText.T("Ротация объявлена.", "Rotation announced.");
            Render();
        });
    }

    private static int Next(int[] maps, int map) => maps[(Array.IndexOf(maps, map) + 1) % maps.Length];
    private static string MapName(int map) => (MapType)map == MapType.Dust ? "Dust II" : ((MapType)map).ToString();
}
