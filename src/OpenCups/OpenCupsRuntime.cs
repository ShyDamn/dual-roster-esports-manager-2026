using HarmonyLib;
using DualRoster.Shared;
using UnityEngine;

namespace DualRoster.OpenCups;

internal sealed record OpenCupsOffer(
    string OpenCupId,
    string OpenCupName,
    DateTime OpenCupStart,
    DateTime OpenCupRegistrationDate,
    DateTime OpenCupEnd,
    string RegionalFinalId,
    string RegionalFinalName,
    DateTime RegionalFinalStart,
    DateTime RegionalFinalEnd,
    string ProLeagueId,
    string ProLeagueName,
    TournamentType ProLeagueTier,
    DateTime ProLeagueStart,
    DateTime ProLeagueEnd,
    bool IsNamedProLeague,
    bool CanRegisterOpenCupNow);

internal static class OpenCupsRuntime
{
    private const int CalendarDays = 550;

    internal static OpenCupsPath? PathFor(DataTeam team)
    {
        if (!OpenCupsStore.TryGet(team.Id, out var path)) return null;
        return path;
    }

    internal static IReadOnlyList<OpenCupsOffer> Offers(DataTeam team, DateTime date)
    {
        if (!Rules.IsPlayerTeam(team) || team.IsDisbanded || !HasFiveStarters(team)) return Array.Empty<OpenCupsOffer>();
        var events = CalendarEvents(date);
        var cups = events.Where(IsCupCandidate)
            .Where(x => CanPlanCup(x, team, date))
            .OrderBy(x => x.DateStart.Ticks)
            .ToArray();
        var result = new List<OpenCupsOffer>();
        var cupTier = TournamentEngine.LadderTierRank(TournamentType.T4);

        foreach (var cup in cups)
        {
            var regional = events.Where(x => IsRegionalCandidate(x, cupTier) && CanPlanFutureSlot(x, team, date, Managed(cup.DateEnd)))
                .Where(x => !Rules.Registered(x, team))
                .OrderByDescending(IsNamedRegional)
                .ThenBy(x => x.DateStart.Ticks)
                .FirstOrDefault();
            if (regional == null) continue;

            var regionalTier = TournamentEngine.LadderTierRank(regional.Tier);
            var regionalEnd = Managed(regional.DateEnd);
            var final = events.Where(x => IsNamedProLeague(x) && IsAtLeastAsHighTier(x, regionalTier))
                .Where(x => CanPlanFutureSlot(x, team, date, regionalEnd) && !Rules.Registered(x, team))
                .OrderByDescending(IsNovaProLeague)
                .ThenBy(x => x.DateStart.Ticks)
                .FirstOrDefault();
            var namedProLeague = final != null;
            final ??= events.Where(x => x.Tier == TournamentType.T1 && IsAtLeastAsHighTier(x, regionalTier))
                .Where(x => CanPlanFutureSlot(x, team, date, regionalEnd) && !Rules.Registered(x, team))
                .OrderBy(x => x.DateStart.Ticks)
                .FirstOrDefault();
            if (final == null || final.Id == cup.Id || final.Id == regional.Id) continue;
            if (!OpenCupsPolicy.HasStaggeredSchedule(date,
                    new(Managed(cup.DateStart), QualificationDate(cup), Managed(cup.DateEnd)),
                    new(Managed(regional.DateStart), QualificationDate(regional), regionalEnd),
                    new(Managed(final.DateStart), QualificationDate(final), Managed(final.DateEnd)))) continue;

            var canRegisterNow = cup.State == TournamentState.Registration &&
                date.Date < Managed(cup.DateQualification).Date && date.Date < Managed(cup.DateStart).Date;
            result.Add(new OpenCupsOffer(cup.Id, cup.Name ?? cup.Id, Managed(cup.DateStart), Managed(cup.DateRegistration), Managed(cup.DateEnd),
                regional.Id, regional.Name ?? regional.Id, Managed(regional.DateStart), regionalEnd,
                final.Id, final.Name ?? final.Id, final.Tier, Managed(final.DateStart), Managed(final.DateEnd), namedProLeague, canRegisterNow));
        }
        return result;
    }

    internal static string OfferUnavailableMessage(DataTeam team, DateTime date)
    {
        if (!Rules.IsPlayerTeam(team) || team.IsDisbanded || !HasFiveStarters(team))
            return UiText.T("Для участия нужны пять разных игроков в стартовом составе.",
                "The roster needs five distinct starters before it can enter the path.");
        var events = CalendarEvents(date);
        var futureCups = events.Where(IsCupCandidate)
            .Where(x => Managed(x.DateStart).Date > date.Date && Managed(x.DateQualification).Date > date.Date)
            .ToArray();
        var plannableCups = futureCups.Where(x => CanPlanCup(x, team, date)).ToArray();
        if (plannableCups.Length == 0)
        {
            var nextCup = futureCups.OrderBy(x => x.DateRegistration.Ticks).FirstOrDefault();
            return nextCup == null
                ? UiText.T("В ближайшие 550 дней в календаре нет будущего Open Cup.", "There is no future Open Cup in the next 550 calendar days.")
                : UiText.T($"Ближайший Open Cup — «{nextCup.Name}», регистрация: {Managed(nextCup.DateRegistration):dd.MM.yyyy}.",
                    $"The next Open Cup is {nextCup.Name}; registration is scheduled for {Managed(nextCup.DateRegistration):dd.MM.yyyy}.");
        }
        return UiText.T("Open Cup найден, но в календаре нет более позднего незасеянного регионального и финального слота с местом.",
            "An Open Cup is available, but the calendar has no later undrawn regional and final slots with capacity.");
    }

    internal static string? Start(DataTeam team, string cupId, DateTime date)
    {
        var offer = Offers(team, date).FirstOrDefault(x => string.Equals(x.OpenCupId, cupId, StringComparison.Ordinal));
        if (offer == null) return UiText.T("Не найден открытый маршрут с тремя доступными турнирами.", "No open path with three available native tournaments was found.");
        if (!OpenCupsStore.TryRead(out _)) return UiText.T("Не удалось открыть данные этой карьеры.", "This career's Open Cups data is unavailable.");
        if (OpenCupsStore.TryGet(team.Id, out var prior) && prior?.Status == OpenCupsStatus.Active)
            return UiText.T("У этого состава уже идёт маршрут.", "This roster already has an active path.");

        var cup = DataTournaments.Get(offer.OpenCupId);
        if (cup == null || !CanPlanCup(cup, team, date))
            return UiText.T("Открытый кубок недоступен для этого маршрута.", "The Open Cup is not available for this path.");
        if (OpenCupsStore.TryRead(out var currentPaths) && currentPaths.Any(x => x.TeamId != team.Id && x.Status == OpenCupsStatus.Active &&
                (x.OpenCupId == offer.OpenCupId || x.RegionalFinalId == offer.RegionalFinalId || x.ProLeagueId == offer.ProLeagueId)))
            return UiText.T("В один из турниров уже планируется заявка второго состава клуба.", "The other roster already has a planned entry in one of these events.");
        if (DataTournaments.TryGetTeamActiveTournament(team.Id, out var active) && active.Id != cup.Id)
            return UiText.T($"Состав занят: {active.Name}.", $"The roster is already committed to {active.Name}.");

        OpenCupsPath path;
        try { path = OpenCupsPolicy.Start(team.Id, offer.OpenCupId, offer.RegionalFinalId, offer.ProLeagueId, CurrentCore(team)); }
        catch (ArgumentException) { return UiText.T("В основе должно быть пять разных игроков.", "The starting lineup must contain five distinct players."); }
        var cupOpenNow = cup.State == TournamentState.Registration && date.Date < Managed(cup.DateQualification).Date &&
            date.Date < Managed(cup.DateStart).Date;
        var pendingEntry = OpenCupsPolicy.WaitForRegistration(path);
        if (!OpenCupsStore.TryUpsert(pendingEntry))
            return UiText.T("Не удалось сохранить маршрут этой карьеры.", "The path could not be saved for this career.");

        if (!cupOpenNow) return UiText.T($"Маршрут сохранён. Заявка в «{cup.Name}» будет подана, когда откроется регистрация.",
            $"Path saved. The roster will enter {cup.Name} when registration opens.");

        if (HasSiblingSeat(cup, team))
        {
            OpenCupsStore.TryRemove(team.Id);
            return UiText.T("В этот кубок уже заявлен второй состав клуба.", "The club's other roster already holds this cup seat.");
        }
        if (!Rules.Registered(cup, team) && Rules.CannotEnter(cup, team) is { } cannotEnter)
        {
            OpenCupsStore.TryRemove(team.Id);
            return cannotEnter;
        }

        try
        {
            if (!Rules.Registered(cup, team))
                TournamentEngine.Instance.RegisterPlayer(cup, team);
            if (!Rules.Registered(cup, team))
            {
                OpenCupsStore.TryRemove(team.Id);
                return UiText.T("Игра не подтвердила заявку в кубок.", "The game did not confirm the Open Cup entry.");
            }
            var entered = OpenCupsPolicy.EnterOpenCup(pendingEntry, CurrentCore(team));
            if (!OpenCupsStore.TryUpsert(entered))
                return UiText.T("Заявка подана, но не удалось сохранить состав маршрута.", "The native entry was submitted, but the path lineup could not be saved.");
        }
        catch (Exception e)
        {
            OpenCupsStore.TryRemove(team.Id);
            Plugin.Logger.LogWarning($"Open Cups native registration failed: {e.Message}");
            return UiText.T("Не удалось заявить состав в кубок.", "The roster could not be entered in the Open Cup.");
        }
        return null;
    }

    public static void OnDay(DateTime date)
    {
        if (!OpenCupsStore.TryRead(out var paths)) return;
        foreach (var path in paths.Where(x => x.Status == OpenCupsStatus.Active))
        {
            try { ProcessFinishedStage(path, date.Date); }
            catch (Exception e) { Plugin.Logger.LogWarning($"Open Cups progression failed for {path.TeamId}: {e.Message}"); }
        }
    }

    private static void ProcessFinishedStage(OpenCupsPath path, DateTime date)
    {
        var completed = DataTournaments.Get(path.CurrentEventId);
        if (completed == null) return;
        var team = DataTeams.Get(path.TeamId);
        if (path.Stage == OpenCupsStage.OpenCup && completed.State != TournamentState.Registration &&
            !Rules.Registered(completed, team) && !CanPlanCup(completed, team, date))
        {
            var unable = path with { Status = OpenCupsStatus.SlotMissed, Reason = OpenCupsReason.CupEntryUnavailable };
            OpenCupsStore.TryUpsert(unable);
            Plugin.Logger.LogInfo($"OPEN CUPS: team={path.TeamId}; stage=OpenCup; status={unable.Status}; reason={unable.Reason}");
            return;
        }
        if (path.Stage == OpenCupsStage.OpenCup && completed.State == TournamentState.Registration &&
            !Rules.Registered(completed, team))
        {
            TryEnterOpenCup(path, completed, team, date);
            return;
        }
        if (path.Stage == OpenCupsStage.OpenCup && completed.State == TournamentState.Registration &&
            Rules.Registered(completed, team) && path.Reason == OpenCupsReason.WaitingForRegistration && team != null)
        {
            OpenCupsStore.TryUpsert(OpenCupsPolicy.EnterOpenCup(path, CurrentCore(team)));
            return;
        }
        if (completed.State != TournamentState.Finished) return;

        var placement = HasCompletedNativeMatch(completed, path.TeamId) ? PlacementOf(completed, path.TeamId) : null;
        var target = path.Stage == OpenCupsStage.ProLeague ? null : DataTournaments.Get(path.NextEventId);
        if (path.Stage != OpenCupsStage.ProLeague && placement == 1 && team != null &&
            OpenCupsPolicy.RetainsMajority(path.CorePlayerIds, CurrentCore(team)) && target != null &&
            !CanFieldSlot(target, team, date) && CanPlanFutureSlot(target, team, date, Managed(completed.DateEnd)))
        {
            var waiting = OpenCupsPolicy.WaitForRegistration(path);
            if (!OpenCupsStore.TryUpsert(waiting))
                Plugin.Logger.LogWarning($"Open Cups winner is waiting for {target.Name}, but status could not be saved.");
            return;
        }

        var canField = target != null && team != null && CanFieldSlot(target, team, date);
        var transition = OpenCupsPolicy.Advance(path, finished: true, place: placement,
            currentCore: CurrentCore(team), nextSlotOpen: canField);

        if (transition.NativeSlotEventId != null)
        {
            if (target == null || !TryFieldSlot(target, team, date)) return;
        }
        if (transition.Path == path) return;
        if (!OpenCupsStore.TryUpsert(transition.Path))
        {
            Plugin.Logger.LogWarning($"Open Cups status could not be saved for {path.TeamId}; the native slot remains available for retry.");
            return;
        }
        Plugin.Logger.LogInfo($"OPEN CUPS: team={path.TeamId}; stage={path.Stage}; place={placement?.ToString() ?? "none"}; next={transition.NativeSlotEventId ?? "none"}; status={transition.Path.Status}; reason={transition.Path.Reason}");
    }

    private static void TryEnterOpenCup(OpenCupsPath path, DataTournament cup, DataTeam? team, DateTime date)
    {
        if (team == null || date.Date >= Managed(cup.DateQualification).Date || date.Date >= Managed(cup.DateStart).Date ||
            HasSiblingSeat(cup, team) || (cup.Participants?.Count ?? 0) >= cup.ParticipantCountTarget ||
            Rules.CannotEnter(cup, team) is not null)
        {
            var unable = path with { Status = OpenCupsStatus.SlotMissed, Reason = OpenCupsReason.CupEntryUnavailable };
            OpenCupsStore.TryUpsert(unable);
            return;
        }
        try
        {
            TournamentEngine.Instance.RegisterPlayer(cup, team);
            if (!Rules.Registered(cup, team)) return;
            var entered = OpenCupsPolicy.EnterOpenCup(path, CurrentCore(team));
            if (!OpenCupsStore.TryUpsert(entered))
                Plugin.Logger.LogWarning($"Open Cups entry was accepted in {cup.Id}, but its core snapshot could not be saved.");
        }
        catch (Exception e) { Plugin.Logger.LogWarning($"Open Cups could not enter the scheduled cup {cup.Id}: {e.Message}"); }
    }

    private static bool TryFieldSlot(DataTournament tournament, DataTeam? team, DateTime date)
    {
        if (team == null || HasSiblingSeat(tournament, team) || !CanFieldSlot(tournament, team, date)) return false;
        if (Rules.Registered(tournament, team)) return true;
        try
        {
            tournament.AddParticipant(team.Id);
            return Rules.Registered(tournament, team);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Open Cups could not add a native seat in {tournament.Id}: {e.Message}");
            return false;
        }
    }

    private static bool CanPlanCup(DataTournament tournament, DataTeam? team, DateTime date)
    {
        if (team == null || tournament.State is not (TournamentState.Upcoming or TournamentState.Registration) ||
            date.Date >= QualificationDate(tournament).Date || date.Date >= Managed(tournament.DateStart).Date ||
            tournament.ParticipantCountTarget <= 0 || HasSiblingSeat(tournament, team)) return false;
        if (Rules.Registered(tournament, team)) return true;
        if ((tournament.Participants?.Count ?? 0) >= tournament.ParticipantCountTarget) return false;
        if (tournament.State == TournamentState.Registration) return Rules.CannotEnter(tournament, team) == null;
        return Managed(tournament.DateRegistration).Date > date.Date;
    }

    private static bool CanFieldSlot(DataTournament tournament, DataTeam? team, DateTime date)
    {
        if (team == null || tournament.State != TournamentState.Registration ||
            date.Date >= QualificationDate(tournament).Date || date.Date >= Managed(tournament.DateStart).Date ||
            HasSiblingSeat(tournament, team)) return false;
        if (Rules.Registered(tournament, team)) return true;
        return tournament.ParticipantCountTarget > 0 && (tournament.Participants?.Count ?? 0) < tournament.ParticipantCountTarget;
    }

    private static bool HasSiblingSeat(DataTournament tournament, DataTeam team)
    {
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        if (main == null || academy == null || !Rules.IsPlayerTeam(team)) return false;
        var sibling = team.Id == main.Id ? academy : main;
        return Rules.Registered(tournament, sibling);
    }

    private static bool IsCupCandidate(DataTournament tournament) =>
        tournament.Tier == TournamentType.T4 && !tournament.IsLan &&
        tournament.State is TournamentState.Upcoming or TournamentState.Registration;

    private static bool IsRegionalCandidate(DataTournament tournament, int cupRank) =>
        tournament.Tier is TournamentType.T2 or TournamentType.T3 &&
        TournamentEngine.LadderTierRank(tournament.Tier) >= 0 && TournamentEngine.LadderTierRank(tournament.Tier) < cupRank;

    private static bool IsAtLeastAsHighTier(DataTournament tournament, int referenceRank)
    {
        var rank = TournamentEngine.LadderTierRank(tournament.Tier);
        return rank >= 0 && rank <= referenceRank;
    }

    private static bool IsNamedRegional(DataTournament tournament)
    {
        var name = tournament.Name ?? "";
        return name.Contains("regional", StringComparison.OrdinalIgnoreCase) || name.Contains("final", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNamedProLeague(DataTournament tournament) =>
        (tournament.Name ?? "").Contains("Pro League", StringComparison.OrdinalIgnoreCase);

    private static bool IsNovaProLeague(DataTournament tournament) =>
        (tournament.Name ?? "").Contains("Nova Pro League", StringComparison.OrdinalIgnoreCase);

    private static bool CanPlanFutureSlot(DataTournament tournament, DataTeam team, DateTime date, DateTime previousEnd)
    {
        var start = Managed(tournament.DateStart).Date;
        var end = Managed(tournament.DateEnd).Date;
        var qualification = QualificationDate(tournament).Date;
        var registration = Managed(tournament.DateRegistration).Date;
        var current = date.Date;
        if (tournament.State is not (TournamentState.Upcoming or TournamentState.Registration) ||
            start <= previousEnd.Date || end <= previousEnd.Date || qualification <= previousEnd.Date ||
            start <= current || qualification <= current || tournament.ParticipantCountTarget <= 0 ||
            HasSiblingSeat(tournament, team)) return false;
        if (Rules.Registered(tournament, team)) return true;
        if ((tournament.Participants?.Count ?? 0) >= tournament.ParticipantCountTarget) return false;
        return tournament.State == TournamentState.Registration || registration > current;
    }

    private static bool HasFiveStarters(DataTeam team) => CurrentCore(team).Length == OpenCupsPolicy.CoreSize;

    internal static string[] CurrentCore(DataTeam? team)
    {
        if (team == null) return Array.Empty<string>();
        var ids = new List<string>();
        var squad = team.MainSquad;
        if (squad == null) return Array.Empty<string>();
        foreach (var id in squad)
            if (!string.IsNullOrWhiteSpace(id)) ids.Add(id);
        return ids.Distinct(StringComparer.Ordinal).ToArray();
    }

    internal static DateTime QualificationDate(DataTournament tournament)
    {
        var qualification = Managed(tournament.DateQualification);
        return qualification.Ticks > DateTime.MinValue.Ticks ? qualification : Managed(tournament.DateStart);
    }

    private static int? PlacementOf(DataTournament tournament, string teamId)
    {
        if (tournament.FinalList == null) return null;
        foreach (var final in tournament.FinalList)
            if (final != null && string.Equals(final.TeamId, teamId, StringComparison.Ordinal)) return final.Place > 0 ? final.Place : null;
        return null;
    }

    private static bool HasCompletedNativeMatch(DataTournament tournament, string teamId)
    {
        var start = Native(Managed(tournament.DateStart).Date.AddDays(-1));
        var end = Native(Managed(tournament.DateEnd).Date.AddDays(1));
        var matches = MatchStorage.GetByDateRange(start, end, null);
        if (matches == null) return false;
        foreach (var match in matches)
        {
            if (match == null || match.TournamentId != tournament.Id || !match.IsMatchOver) continue;
            if (match.Team1Id == teamId || match.Team2Id == teamId) return true;
        }
        return false;
    }

    internal static List<DataTournament> CalendarEvents(DateTime date)
    {
        var events = new List<DataTournament>();
        var source = DataTournaments.GetByDateRange(Native(date.Date.AddDays(-1)), Native(date.Date.AddDays(CalendarDays)), null);
        if (source == null) return events;
        foreach (var tournament in source)
            if (tournament != null) events.Add(tournament);
        return events;
    }

    private static DateTime Managed(Il2CppSystem.DateTime date) => new(date.Ticks);

    private static Il2CppSystem.DateTime Native(DateTime date) => new(date.Ticks);
}

public static class OpenCups
{
    public static void Show(Transform parent) => OpenCupsPanel.Show(parent);

    public static void OnDay(DateTime date) => OpenCupsRuntime.OnDay(date);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents))]
internal static class OpenCupsDayPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix() => OpenCups.OnDay(new DateTime(GlobalValues.CurrentDate.Ticks));
}
