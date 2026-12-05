using DualRoster.Shared;
using DualRoster.Identity;
using DualRoster;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.ClubManagement;

internal sealed class ClubOperationsPanel
{
    private readonly GameObject _root;
    private readonly TMP_FontAsset _font;
    private GameObject? _body;
    private enum Page { Academy, Players, Lineups }
    private Page _page;
    private bool _academy = true;
    private string? _selectedEvent;
    private readonly HashSet<string> _selectedPlayers = new(StringComparer.Ordinal);
    private string? _message;

    private ClubOperationsPanel(Transform parent)
    {
        _root = NativeUi.InPage(parent, "DualRosterClubOperations", out _font);
        Render();
    }

    internal static void Show(Transform parent) => Show(parent, GlobalValues.DataTeam);

    internal static void Show(Transform parent, DataTeam? contextTeam)
    {
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        if (!NativeAcademyAccessPolicy.CanManageAcademy(contextTeam?.Id, main?.Id, academy?.Id)) return;
        _ = new ClubOperationsPanel(parent);
    }

    private void Render()
    {
        if (_body != null)
        {
            _body.SetActive(false);
            UnityEngine.Object.Destroy(_body);
        }
        _body = NativeUi.Column(_root.transform, "OperationsBody", gap: 10);
        NativeUi.Stretch(_body, 64, 48, 64, 48);
        var heading = NativeUi.Row(_body.transform, "Heading");
        heading.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
        NativeUi.Label(heading.transform, UiText.T("Управление составами", "Roster operations"), _font, 28);
        var close = NativeUi.Button(heading.transform, UiText.T("Закрыть", "Close"), _font, () =>
        {
            _root.SetActive(false);
            UnityEngine.Object.Destroy(_root);
        });
        var layout = close.GetComponent<LayoutElement>();
        layout.preferredWidth = 160;
        layout.flexibleWidth = 0;
        var tabs = NativeUi.Row(_body.transform, "Sections");
        NativeUi.Button(tabs.transform, UiText.Academy, _font, () => Select(Page.Academy), _page == Page.Academy);
        NativeUi.Button(tabs.transform, UiText.T("Турнирные пятёрки", "Event lineups"), _font, () => Select(Page.Lineups), _page == Page.Lineups);
        NativeUi.Button(tabs.transform, UiText.T("Состояние игроков", "Player availability"), _font, () => Select(Page.Players), _page == Page.Players);
        var message = _message;
        if (message != null) NativeUi.Label(_body.transform, message, _font, 19, 42);
        var main = GlobalValues.DataTeam;
        if (main == null) return;
        var academy = main.GetAcademyTeam();
        if (_page == Page.Players) RenderPlayers(_body.transform, main, academy);
        else if (academy == null) NativeUi.Label(_body.transform, UiText.T("У клуба пока нет академии.", "The club has no academy yet."), _font);
        else if (_page == Page.Lineups) RenderLineups(_body.transform, academy);
        else RenderAcademy(_body.transform, main, academy);
    }

    private void Select(Page page)
    {
        _page = page;
        _message = null;
        Render();
    }

    private void RenderLineups(Transform parent, DataTeam academy)
    {
        var available = AcademyEntries.OpenEvents(academy).OrderBy(x => x.DateStart.Ticks).ToArray();
        var tournament = available.FirstOrDefault(x => x.Id == _selectedEvent);
        if (tournament == null)
        {
            NativeUi.Label(parent, UiText.T("Онлайн-турниры Tier 2 и Tier 3. Для пересекающихся турниров подай разные пятёрки.",
                "Online Tier 2 and Tier 3 events. Submit different players for overlapping events."), _font, 20, 52);
            var list = Scroll(parent);
            if (available.Length == 0)
                NativeUi.Label(list, UiText.T("Сейчас нет открытых турниров, куда проходит академия.", "No eligible events are open right now."), _font);
            foreach (var item in available)
            {
                var saved = AcademyEntries.Players(item, academy) != null;
                var state = saved && Rules.Registered(item, academy) ? UiText.T(" · заявлена пятёрка", " · lineup entered") : "";
                NativeUi.Button(list, item.Name + " · " + item.DateStart.ToString("dd.MM.yyyy") + state, _font, () =>
                {
                    _selectedEvent = item.Id;
                    _selectedPlayers.Clear();
                    foreach (var id in AcademyEntries.Players(item, academy) ?? Array.Empty<string>()) _selectedPlayers.Add(id);
                    Select(Page.Lineups);
                });
            }
            return;
        }
        var header = NativeUi.Row(parent, "LineupHeader");
        NativeUi.Label(header.transform, tournament.Name + $"  ·  {_selectedPlayers.Count}/5", _font, 23);
        NativeUi.Button(header.transform, UiText.T("К списку турниров", "Back to events"), _font, () =>
        {
            _selectedEvent = null;
            Select(Page.Lineups);
        });
        var save = NativeUi.Button(header.transform, UiText.T("Подать пятёрку", "Submit lineup"), _font,
            () => Run(() => AcademyEntries.Register(tournament, academy, _selectedPlayers), UiText.T("Пятёрка заявлена.", "Lineup entered.")),
            _selectedPlayers.Count == 5);
        save.interactable = _selectedPlayers.Count == 5;
        var players = Scroll(parent);
        var roster = academy.GetMainSquadThenBench();
        for (var i = 0; i < roster.Count; i += 2)
        {
            var row = NativeUi.Row(players, "LineupCandidates");
            AddCandidate(row.transform, roster[i]);
            if (i + 1 < roster.Count) AddCandidate(row.transform, roster[i + 1]);
        }
    }

    private void AddCandidate(Transform parent, DataPlayer player)
    {
        var id = player.Id;
        var picked = _selectedPlayers.Contains(id);
        var nick = IdentityAliasRuntime.PlayerNick(player);
        var option = NativeUi.Button(parent, (picked ? "✓ " : "") + nick, _font, () =>
        {
            if (!_selectedPlayers.Remove(id) && _selectedPlayers.Count < 5) _selectedPlayers.Add(id);
            Select(Page.Lineups);
        }, picked);
        option.interactable = picked || _selectedPlayers.Count < 5;
    }

    private void RenderAcademy(Transform parent, DataTeam main, DataTeam academy)
    {
        RenderStaff(parent, main, academy, StaffRole.Coach, UiText.T("Тренер", "Coach"));
        RenderStaff(parent, main, academy, StaffRole.PrManager, UiText.T("PR-менеджер", "PR manager"));
        var end = AcademyOperations.FacilityEnd(DataFinances.Academy);
        var active = end > AcademyOperations.Today;
        var facility = NativeUi.Row(parent, "Facility", 66);
        NativeUi.Label(facility.transform, active
            ? UiText.T($"База академии оплачена до {end:dd.MM.yyyy}", $"Academy training centre paid until {end:yyyy-MM-dd}")
            : UiText.T("База академии свободна для аренды", "Academy training centre available for rent"), _font, 20);
        var rent = NativeUi.Button(facility.transform, UiText.T("Арендовать на 30 дней · ", "Rent for 30 days · ") + UiText.Money(AcademyOperations.LeasePrice),
            _font, () => Run(() => AcademyOperations.RentFacility(academy), UiText.T("Аренда оплачена из операционного бюджета академии.", "Rent paid from the academy operating budget.")));
        rent.interactable = !active;
        var pr = NativeUi.Row(parent, "MediaDay", 60);
        NativeUi.Label(pr.transform, UiText.T("Медиадень академии · один день · раз в 14 дней", "Academy media day · one day · every 14 days"), _font, 20);
        NativeUi.Button(pr.transform, UiText.T("Провести · ", "Run media day · ") + UiText.Money(AcademyOperations.PrPrice), _font,
            () => Run(() => AcademyOperations.RunPrEvent(academy), UiText.T("Медиадень проведён. PR доступных игроков вырос.", "Media day held. Available players gained PR.")));
        NativeUi.Label(parent, UiText.T("Тренер и база ускоряют подготовку академии к её картам в свободные дни.",
            "The coach and training centre improve the academy’s map preparation on free days."), _font, 19, 44);
    }

    private void RenderStaff(Transform parent, DataTeam main, DataTeam academy, StaffRole role, string title)
    {
        var row = NativeUi.Row(parent, $"Academy{role}", 64);
        var source = DataStaffs.GetByRoleAndTeam(role, main.Id);
        var target = DataStaffs.GetByRoleAndTeam(role, academy.Id);
        var vacant = UiText.T("вакансия", "vacant");
        NativeUi.Label(row.transform, title + $"\n{UiText.Main} · {source?.Nick ?? vacant}\n{UiText.Academy} · {target?.Nick ?? vacant}", _font, 19, 64);
        var toAcademy = NativeUi.Button(row.transform, UiText.T("Перевести в академию", "Assign to academy"), _font,
            () => Run(() => AcademyOperations.AssignStaff(main, academy, role), UiText.T("Сотрудник переведён.", "Staff member reassigned.")));
        toAcademy.interactable = source != null && target == null;
        var toMain = NativeUi.Button(row.transform, UiText.T("Перевести в основу", "Assign to main"), _font,
            () => Run(() => AcademyOperations.AssignStaff(academy, main, role), UiText.T("Сотрудник переведён.", "Staff member reassigned.")));
        toMain.interactable = target != null && source == null;
    }

    private void RenderPlayers(Transform parent, DataTeam main, DataTeam? academy)
    {
        var scope = NativeUi.Row(parent, "PlayerRoster");
        NativeUi.Button(scope.transform, UiText.Main, _font, () => { _academy = false; Select(Page.Players); }, !_academy);
        var academyTab = NativeUi.Button(scope.transform, UiText.Academy, _font, () => { _academy = true; Select(Page.Players); }, _academy);
        academyTab.interactable = academy != null;
        var team = _academy ? academy ?? main : main;
        var busy = PlayerAvailability.Busy(team, PlayerAvailability.RestDays);
        var list = Scroll(parent);
        foreach (var player in team.GetMainSquadThenBench())
        {
            if (player == null) continue;
            var row = NativeUi.Row(list, "PlayerStatus", 57);
            NativeUi.Label(row.transform, IdentityAliasRuntime.PlayerNick(player), _font, 23);
            NativeUi.Label(row.transform, PlayerAvailability.Physical(player), _font, 19);
            NativeUi.Label(row.transform, PlayerAvailability.Morale(player), _font, 19);
            var action = NativeUi.Button(row.transform, UiText.T("Отпуск · 3 дня", "Rest · 3 days"), _font,
                () => Run(() => PlayerAvailability.ScheduleRest(team, player), UiText.T("Отпуск начался.", "Leave started.")));
            action.interactable = !busy && player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active;
        }
    }

    internal static Transform Scroll(Transform parent)
    {
        var root = NativeUi.Rect("StatusScroll", parent);
        var layout = root.AddComponent<LayoutElement>();
        layout.minHeight = 150;
        layout.flexibleHeight = 1;
        var scroll = root.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.scrollSensitivity = 45;
        var viewport = NativeUi.Rect("Viewport", root.transform);
        NativeUi.Stretch(viewport);
        viewport.AddComponent<Image>().color = new Color(0, 0, 0, .001f);
        viewport.AddComponent<RectMask2D>();
        var content = NativeUi.Column(viewport.transform, "PlayerRows", gap: 8);
        var rect = content.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = new Vector2(1, 1);
        rect.pivot = new Vector2(.5f, 1);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = viewport.GetComponent<RectTransform>();
        scroll.content = rect;
        return rect;
    }

    private void Run(Func<string?> action, string success)
    {
        try { _message = action() ?? success; }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Club operation interrupted: {e.Message}");
            _message = UiText.T("Операция прервалась. Проверь состояние состава и бюджета.", "The operation was interrupted. Check the roster and budget.");
        }
        Render();
    }
}
