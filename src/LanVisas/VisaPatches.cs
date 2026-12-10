using DualRoster.Shared;
using DualRoster.RosterRules;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DualRoster.LanVisas;

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents))]
internal static class DailyVisaNoticePatch
{
    private static void Prefix()
    {
        try { NativeVisaPlans.NotifyUpcoming(); }
        catch (Exception error) { Plugin.Logger.LogWarning($"LAN visa notices could not be checked: {error.Message}"); }
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.RegisterPlayer))]
internal static class RegistrationDayVisaNoticePatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(DataTournament __0, DataTeam __1)
    {
        if (!__0.IsLan || !Rules.IsPlayerTeam(__1)) return;
        try
        {
            NativeVisaPlans.NotifyRegistration(__0, __1);
            TournamentVisaActionPatch.RefreshNotices();
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"LAN visa notice after registration could not be sent: {error.Message}"); }
    }
}

internal static class VisaMatchLineup
{
    internal static DeclaredMatchRosters? Begin(DataMatch? match)
    {
        if (match is not { IsMatchOver: false, TournamentId.Length: > 0 } ||
            (match.Type & TypeMatch.TRAINING) != 0 ||
            DataTournaments.Get(match.TournamentId) is not { IsLan: true }) return null;
        return HasCase(match.Team1) || HasCase(match.Team2) ? DeclaredMatchRosters.Begin(match) : null;

        bool HasCase(DataTeam team) => AutomaticTournamentRosters.LockedFor(match, team) is { } record &&
            NativeVisaPlans.ForMatch(team, record) != null;
    }
}

[HarmonyPatch(typeof(PopupStartDebugMatch), nameof(PopupStartDebugMatch.Init))]
internal static class PreviewVisaLineupPatch
{
    private static void Prefix(out DeclaredMatchRosters? __state) =>
        __state = VisaMatchLineup.Begin(GlobalValues.CurrentMatch);

    private static void Finalizer(DeclaredMatchRosters? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.TryResolveForfeit))]
internal static class ForfeitVisaLineupPatch
{
    private static void Prefix(DataMatch __0, out DeclaredMatchRosters? __state) => __state = VisaMatchLineup.Begin(__0);

    private static void Finalizer(DeclaredMatchRosters? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(TournamentOverview), nameof(TournamentOverview.Renew))]
internal static class TournamentVisaActionPatch
{
    internal const string InlineControlName = "DualRosterVisaAction";
    internal const string MainControl = "DualRosterMainVisas";
    private const string AcademyControl = "DualRosterAcademyVisas";
    internal static int NoticeRevision { get; private set; }

    internal static void RefreshNotices() => NoticeRevision++;
    internal static string Title(bool academy) => academy ? UiText.T("Визы · академия", "Visas · academy") :
        UiText.T("Визы · основа", "Visas · first team");

    internal static bool CanShow(DataTournament tournament, DataTeam team)
    {
        try { return NativeVisaPlans.Current(tournament, team) != null; }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"LAN visa action could not be checked: {error.Message}");
            return false;
        }
    }

    [HarmonyPriority(Priority.Last)]
    private static void Postfix(TournamentOverview __instance)
    {
        try { Bind(__instance); }
        catch (Exception error) { Plugin.Logger.LogWarning($"LAN visa action could not be shown: {error.Message}"); }
    }

    private static void Bind(TournamentOverview view)
    {
        if (view._registrationYes == null) return;
        var parent = view._registrationYes.transform.parent;
        Remove(MainControl);
        Remove(AcademyControl);
        if (view._tournament is not { IsLan: true, State: not TournamentState.Registration and not TournamentState.Finished } tournament ||
            GlobalValues.DataTeam is not { } club || view._name?.font is not { } font) return;

        var main = CanShow(tournament, club);
        var academy = club.GetAcademyTeam();
        var showAcademy = academy is { IsDisbanded: false } && CanShow(tournament, academy);
        if (!main && !showAcademy) return;

        const float margin = 16, gap = 10, width = 196;
        var x = -margin;
        var y = -12f;
        var coach = parent.Find(CoachStandIns.CoachStandInView.ControlName)?.GetComponent<RectTransform>();
        if (coach != null)
        {
            var beside = coach.anchoredPosition.x - coach.sizeDelta.x - gap;
            var required = main && showAcademy ? 2 * width + gap : width;
            if (parent.TryCast<RectTransform>() is { } bounds && bounds.rect.width + beside >= required + margin)
                x = beside;
            else
                y = coach.anchoredPosition.y - coach.sizeDelta.y - gap;
        }

        if (main)
        {
            Add(club, MainControl, x, Title(false));
            x -= width + gap;
        }
        if (showAcademy) Add(academy!, AcademyControl, x, Title(true));

        void Remove(string name)
        {
            if (parent.Find(name) is not { } old || old == null) return;
            old.gameObject.SetActive(false);
            old.SetParent(null, false);
            UnityEngine.Object.Destroy(old.gameObject);
        }

        void Add(DataTeam team, string name, float anchoredX, string title)
        {
            var button = NativeUi.Button(parent, title, font, () => Open(view, tournament, team, title), height: 36);
            button.name = name;
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
            rect.anchoredPosition = new Vector2(anchoredX, y);
            rect.sizeDelta = new Vector2(width, 36);
            button.GetComponent<LayoutElement>().ignoreLayout = true;
        }
    }

    internal static void Open(TournamentOverview view, DataTournament tournament, DataTeam team, string title)
    {
        if (view._tournament?.Id != tournament.Id || NativeVisaPlans.Current(tournament, team) is not { } current ||
            PopupCreator.Instance is not { } popup) return;
        var summary = NativeVisaPlans.Detail(team, current.Plan, current.Record);
        if (NativeVisaPlans.Today > current.Plan.Deadline || current.Record.ReserveOn(NativeVisaPlans.Today) != null ||
            !current.Plan.Decision.CanAuthorizeReserve)
        {
            popup.ShowInfoPopup(title, summary);
            return;
        }
        var text = summary + UiText.T("\n\nПодтвердить замену для этого турнира?", "\n\nConfirm the stand-in for this event?");
        popup.ShowConfirmation(title, text, (Action)(() => Confirm(view, tournament, team, title, current.Plan.Key)));
    }

    private static void Confirm(TournamentOverview view, DataTournament tournament, DataTeam team, string title, string caseKey)
    {
        try
        {
            if (NativeVisaPlans.ConfirmReserve(tournament, team, caseKey))
            {
                view.Renew();
                return;
            }
        }
        catch (Exception error) { Plugin.Logger.LogWarning($"LAN visa replacement could not be confirmed: {error.Message}"); }
        PopupCreator.Instance?.ShowInfoPopup(title, UiText.T("Подтвердить запасного больше нельзя.",
            "The substitute can no longer be confirmed."));
    }
}
