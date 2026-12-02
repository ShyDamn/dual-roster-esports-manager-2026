using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DualRoster.Shared;
using DualRoster.ClubManagement;

namespace DualRoster.RosterRules;

internal static class TournamentRosterRulePanel
{
    private static GameObject? _canvas;
    private static TournamentOverview? _view;
    private static DataTournament? _tournament;
    private static DataTeam? _team;
    private static TournamentRosterMode _mode;
    private static string? _substituteId;
    private static string? _notice;

    internal static void Open(TournamentOverview view, DataTournament tournament, DataTeam team)
    {
        if (!Rules.IsPlayerTeam(team) || team.IsAcademy && AcademyEntries.IsSupported(tournament)) return;
        if (_canvas != null && _canvas.activeSelf && _tournament?.Id == tournament.Id && _team?.Id == team.Id)
        {
            Close();
            return;
        }

        _view = view;
        _tournament = tournament;
        _team = team;
        var record = TournamentRosterRuleService.GetSubmission(tournament, team);
        _mode = record?.Mode ?? TournamentRosterMode.Disabled;
        _substituteId = record?.EmergencySubstitutePlayerId;
        _notice = null;
        Render();
    }

    internal static void Refresh() => Render();

    internal static void Close()
    {
        if (_canvas != null) UnityEngine.Object.Destroy(_canvas);
        _canvas = null;
        _view = null;
        _tournament = null;
        _team = null;
        _notice = null;
    }

    private static void Render()
    {
        if (_view == null || _tournament == null || _team == null) return;
        if (_canvas != null) UnityEngine.Object.Destroy(_canvas);

        var view = _view;
        var tournament = _tournament;
        var team = _team;
        var record = TournamentRosterRuleService.GetSubmission(tournament, team);

        _canvas = new GameObject("DualRosterRuleCanvas", new Il2CppSystem.Type[] { Il2CppType.Of<RectTransform>() });
        _canvas.transform.SetParent(view.transform, false);
        var canvas = _canvas.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;
        var scaler = _canvas.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = .5f;
        _canvas.AddComponent<GraphicRaycaster>();

        var panel = RectObject("RosterRulePanel", _canvas.transform);
        var rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(800, 700);
        panel.AddComponent<Image>().color = new Color(.035f, .075f, .105f, .99f);

        var header = UiText.T("ФИКСАЦИЯ ТУРНИРНОГО СОСТАВА", "TOURNAMENT ROSTER LOCK");
        header += " · " + tournament.Name;
        Label(panel.transform, "Header", header, 20, -18, 760, 36, view, 22);

        if (record is { Locked: true })
        {
            RenderLocked(panel.transform, view, tournament, team, record);
            MakeButton(panel.transform, "Close", UiText.T("Закрыть", "Close"), -582, view, Close);
            return;
        }

        if (Rules.Registered(tournament, team))
        {
            Label(panel.transform, "Legacy", UiText.T(
                "Заявка уже подана до включения правил. Снимок нельзя создать задним числом.",
                "This entry was submitted before these rules were enabled. A roster snapshot cannot be added retroactively."),
                24, -82, 752, 64, view, 18);
            MakeButton(panel.transform, "Close", UiText.T("Закрыть", "Close"), -582, view, Close);
            return;
        }

        if (tournament.State != TournamentState.Registration)
        {
            Label(panel.transform, "Closed", UiText.T(
                "Окно регистрации закрыто. Состав для этого события уже нельзя менять.",
                "Registration is closed. Rules for this event can no longer be changed."),
                24, -82, 752, 64, view, 18);
            MakeButton(panel.transform, "Close", UiText.T("Закрыть", "Close"), -582, view, Close);
            return;
        }

        var current = TournamentRosterRuleService.MainSquadIds(team);
        var savedBaseline = record?.InvitedCorePlayerIds ?? Array.Empty<string>();
        var previewBaseline = savedBaseline.Length == RosterRulePolicy.CoreSize ? savedBaseline : current;
        var currentCore = new HashSet<string>(current, StringComparer.Ordinal);
        var overlap = previewBaseline.Intersect(currentCore, StringComparer.Ordinal).Count();
        var required = tournament.Tier == TournamentType.Major ? "5/5" : "3/5";

        Label(panel.transform, "ModeInfo", UiText.T(
            "Выбери режим до штатной регистрации. Базовая пятёрка фиксируется при включении и не заменяется автоматически.",
            "Choose a mode before normal registration. The baseline five are captured when enabled and never replaced automatically."),
            24, -66, 752, 56, view, 17);
        MakeButton(panel.transform, "Mode", ModeCaption(_mode, tournament), -138, view, CycleMode);

        var baselineNames = string.Join(", ", previewBaseline.Select(TournamentRosterRuleService.PlayerName));
        var baselineCaption = UiText.T($"Ручной снимок ядра: {baselineNames}", $"Manual core snapshot: {baselineNames}");
        Label(panel.transform, "Baseline", baselineCaption,
            24, -198, 752, 70, view, 16);
        var currentStatus = Label(panel.transform, "Current", UiText.T(
            $"Текущая пятёрка сохраняет {overlap}/5 игроков ядра; требуется {required}.",
            $"Current lineup retains {overlap}/5 core players; {required} required."),
            24, -272, 752, 44, view, 17);
        if (_mode != TournamentRosterMode.Disabled && overlap < (tournament.Tier == TournamentType.Major ? 5 : 3))
            currentStatus.color = new Color(1, .79f, .38f, 1);

        var absentCore = previewBaseline.Where(id => !currentCore.Contains(id)).ToArray();
        if (absentCore.Length > 0)
        {
            var absentNames = string.Join(", ", absentCore.Select(TournamentRosterRuleService.PlayerName));
            var impact = Label(panel.transform, "TransferImpact", UiText.T(
                $"Риск изменения заявки: вне текущей пятёрки — {absentNames}",
                $"Roster impact: these core players are outside the current five — {absentNames}"),
                24, -310, 752, 48, view, 15);
            impact.color = new Color(1, .79f, .38f, 1);
        }

        var substituteOptions = TournamentRosterRuleService.SubstituteIds(team);
        if (_substituteId != null && !substituteOptions.Contains(_substituteId, StringComparer.Ordinal))
            _substituteId = null;
        MakeButton(panel.transform, "Substitute", SubstituteCaption(_substituteId), -366, view,
            () => CycleSubstitute(substituteOptions));
        var substituteInfo = UiText.T(
            "Запасной должен быть активным игроком клуба вне пятёрки. Для Major замена допускается только при сохранении регионального большинства.",
            "The substitute must be an active club player outside the five. For Majors, a replacement must preserve the roster's regional assignment.");
        if (_mode == TournamentRosterMode.MajorInvitedCore && _substituteId != null)
        {
            var safeReplacements = previewBaseline.Where(id =>
                TournamentRosterRuleService.MajorSubstitutePreservesRegion(previewBaseline, id, _substituteId)).ToArray();
            var safeNames = string.Join(", ", safeReplacements.Select(TournamentRosterRuleService.PlayerName));
            substituteInfo += UiText.T($"\nРегионально допустимая замена: {safeNames}", $"\nRegion-safe replacement: {safeNames}");
        }
        Label(panel.transform, "SubInfo", substituteInfo, 24, -420, 752, 66, view, 15);

        if (_notice != null)
            Label(panel.transform, "Notice", _notice, 24, -490, 752, 40, view, 16);

        MakeButton(panel.transform, "Save", _mode == TournamentRosterMode.Disabled
            ? UiText.T("Отключить правила", "Disable rules")
            : UiText.T("Сохранить до регистрации", "Save before registration"), -538, view, Save);
        if (_mode != TournamentRosterMode.Disabled)
            MakeButton(panel.transform, "Reset", UiText.T("Снять новый базовый состав", "Capture a new baseline"), -590, view, ResetBaseline);
        MakeButton(panel.transform, "Close", UiText.T("Закрыть", "Close"), -642, view, Close);
    }

    private static void RenderLocked(Transform parent, TournamentOverview view, DataTournament tournament,
        DataTeam team, RosterRuleRecord record)
    {
        var mode = ModeCaption(record.Mode, tournament);
        Label(parent, "Locked", UiText.T($"Заявка зафиксирована: {mode}.", $"Entry locked: {mode}."),
            24, -76, 752, 48, view, 18);
        var baseline = string.Join(", ", record.InvitedCorePlayerIds.Select(TournamentRosterRuleService.PlayerName));
        Label(parent, "Core", UiText.T($"Исходное ядро: {baseline}", $"Locked core: {baseline}"),
            24, -126, 752, 80, view, 16);
        if (!record.RegisteredCorePlayerIds.SequenceEqual(record.InvitedCorePlayerIds, StringComparer.Ordinal))
        {
            var registered = string.Join(", ", record.RegisteredCorePlayerIds.Select(TournamentRosterRuleService.PlayerName));
            Label(parent, "Registered", UiText.T($"Заявленная пятёрка: {registered}", $"Registered five: {registered}"),
                24, -210, 752, 80, view, 16);
        }
        var sub = record.EmergencySubstitutePlayerId == null
            ? UiText.T("не указан", "none named")
            : TournamentRosterRuleService.PlayerName(record.EmergencySubstitutePlayerId);
        Label(parent, "Sub", UiText.T($"Именной запасной: {sub}", $"Named substitute: {sub}"),
            24, -298, 752, 44, view, 16);

        if (tournament.State == TournamentState.Finished)
        {
            Label(parent, "Finished", UiText.T("Турнир завершён.", "The event is finished."),
                24, -354, 752, 42, view, 16);
            return;
        }

        if (TournamentRosterRuleService.CanFieldCurrentLineup(tournament, team, out var reason))
            Label(parent, "MatchStatus", UiText.T("Текущая пятёрка соответствует сохранённой заявке.", "The current five match the saved entry."),
                24, -354, 752, 52, view, 16);
        else
            Label(parent, "MatchStatus", reason ?? UiText.T("Текущая пятёрка не проходит правило события.", "The current five do not meet this event's roster rule."),
                24, -354, 752, 70, view, 16);
        Label(parent, "LockInfo", UiText.T(
            "После закрытия регистрации снимок не изменяется. Резерв используется только как заранее заявленная экстренная замена.",
            "The snapshot stays fixed after registration closes. The reserve can only be used as the named emergency replacement."),
            24, -432, 752, 64, view, 15);
    }

    private static void CycleMode()
    {
        if (_tournament == null) return;
        _mode = _tournament.Tier == TournamentType.Major
            ? _mode == TournamentRosterMode.MajorInvitedCore ? TournamentRosterMode.Disabled : TournamentRosterMode.MajorInvitedCore
            : _mode == TournamentRosterMode.DirectVrsSimulation ? TournamentRosterMode.Disabled : TournamentRosterMode.DirectVrsSimulation;
        _notice = null;
        Render();
    }

    private static void CycleSubstitute(IReadOnlyList<string> options)
    {
        if (options.Count == 0) { _substituteId = null; Render(); return; }
        var current = _substituteId == null ? -1 : Array.IndexOf(options.ToArray(), _substituteId);
        _substituteId = current < 0 ? options[0] : current + 1 < options.Count ? options[current + 1] : null;
        _notice = null;
        Render();
    }

    private static void Save()
    {
        if (_tournament == null || _team == null) return;
        if (TournamentRosterRuleService.SaveDraft(_tournament, _team, _mode, _substituteId, out var reason))
            _notice = _mode == TournamentRosterMode.Disabled
                ? UiText.T("Дополнительные правила отключены.", "Additional roster rules are disabled.")
                : UiText.T("Базовая пятёрка и запасной сохранены до регистрации.", "The core five and substitute are saved before registration.");
        else _notice = reason;
        Render();
    }

    private static void ResetBaseline()
    {
        if (_tournament == null || _team == null || _mode == TournamentRosterMode.Disabled) return;
        if (TournamentRosterRuleService.ResetDraftBaseline(_tournament, _team, _mode, _substituteId, out var reason))
            _notice = UiText.T("Базовый состав обновлён по текущей пятёрке.", "The baseline was explicitly recaptured from the current five.");
        else _notice = reason;
        Render();
    }

    private static string ModeCaption(TournamentRosterMode mode, DataTournament tournament) => mode switch
    {
        TournamentRosterMode.DirectVrsSimulation => UiText.T("VRS direct invite · симуляция 3/5", "Direct VRS invite · simulated 3/5"),
        TournamentRosterMode.MajorInvitedCore => UiText.T("Major · исходные пять + один резерв", "Major · original five + one sub"),
        _ => UiText.T("Правила отключены", "Rules disabled")
    };

    private static string SubstituteCaption(string? playerId) => UiText.T(
        $"Именной резерв: {(playerId == null ? "нет" : TournamentRosterRuleService.PlayerName(playerId))}",
        $"Named substitute: {(playerId == null ? "none" : TournamentRosterRuleService.PlayerName(playerId))}");

    private static GameObject RectObject(string name, Transform parent)
    {
        var go = new GameObject(name, new Il2CppSystem.Type[] { Il2CppType.Of<RectTransform>() });
        go.transform.SetParent(parent, false);
        return go;
    }

    private static TextMeshProUGUI Label(Transform parent, string id, string text, float x, float y,
        float width, float height, TournamentOverview view, float fontSize)
    {
        var go = RectObject(id, parent);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
        var label = go.AddComponent<TextMeshProUGUI>();
        label.font = view._name.font;
        label.fontSize = fontSize;
        label.enableAutoSizing = true;
        label.fontSizeMin = 13;
        label.fontSizeMax = fontSize;
        label.enableWordWrapping = true;
        label.richText = false;
        label.color = Color.white;
        label.raycastTarget = false;
        label.text = text;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        return label;
    }

    private static void MakeButton(Transform parent, string id, string text, float y,
        TournamentOverview view, Action action)
    {
        var go = RectObject(id, parent);
        var rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(24, y);
        rect.sizeDelta = new Vector2(752, 42);
        var image = go.AddComponent<Image>();
        image.color = new Color(.06f, .42f, .47f, 1);
        var button = go.AddComponent<Button>();
        button.targetGraphic = image;
        var caption = Label(go.transform, "Caption", text, 12, 0, 728, 42, view, 17);
        caption.alignment = TextAlignmentOptions.Center;
        button.onClick.AddListener(action);
    }
}
