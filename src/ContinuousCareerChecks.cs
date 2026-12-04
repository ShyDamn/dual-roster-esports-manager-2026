#if DUALROSTER_TESTING
using System.Globalization;
using System.Text.Json;
using BepInEx.Unity.IL2CPP.Utils;
using UnityEngine;

namespace DualRoster;

public sealed class ContinuousCareerChecks : MonoBehaviour
{
    private static readonly DateTime FirstDay = new(2026, 1, 1);
    private static readonly DateTime FinalDay = new(2039, 12, 31);
    private const string DaysFile = "continuous-days.csv";
    private const string DaysHeader = "date,completed_days,todays_matches,resolved_by_runner,club_matches_resolved,unresolved_matches,event_ms,match_ms\n";
    private const string CohortHeader = "date,active_players,new_active_players,new_active_under_21,new_active_under_21_max_potential\n";
    private const string ResumeMarker = ".dualroster-resume-career";
    private static string? _mode;
    private bool _started;
    private bool _finished;
    private bool _waiting;
    private bool _eventsCompleted;
    private float _deadline;
    private float _dayStarted;
    private DateTime _date;
    private DateTime _target;
    private int _days;
    private int _matchCount;
    private int _unresolvedCount;
    private int _clubMatchCount;
    private HashSet<string> _initialPlayerIds = new(StringComparer.Ordinal);
    private string _cohortFile = "continuous-cohorts.csv";

    public ContinuousCareerChecks(IntPtr pointer) : base(pointer) { }

    private static string EvidencePath(string file) => Path.Combine(MessagePackStorage.PATH, file);
    private static DateTime NativeDate => new DateTime(GlobalValues.CurrentDate.Ticks).Date;

    internal static void Begin(string mode)
    {
        if (!Plugin.TestMode || !File.Exists(EvidencePath(".dualroster-fresh-career")))
            throw new InvalidOperationException("A marked isolated career is required for the continuous run.");
        _mode = mode;
    }

    internal static void ProfileSavedDay()
    {
        if (!Plugin.TestMode || !File.Exists(EvidencePath(".dualroster-fresh-career")))
            throw new InvalidOperationException("The calendar profile requires a copy of a marked test career.");
        var calendar = CalendarController.Instance ?? throw new InvalidOperationException("The calendar is unavailable.");
        if (Environment.GetEnvironmentVariable("DUALROSTER_PROFILE_SKIP_CIRCUIT") == "1")
        {
            var target = HarmonyLib.AccessTools.Method(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents));
            var patch = HarmonyLib.AccessTools.Method(typeof(Circuit.AnnualCircuitPayoutPatch), "Postfix");
            new HarmonyLib.Harmony(Plugin.Id).Unpatch(target, patch);
        }
        var days = int.TryParse(Environment.GetEnvironmentVariable("DUALROSTER_PROFILE_DAYS"), out var requested)
            ? Math.Clamp(requested, 1, 5) : 1;
        var firstProfileDate = NativeDate.AddDays(1);
        for (var day = 0; day < days; day++) ProfileOneCalendarDate(calendar);
        if (Environment.GetEnvironmentVariable("DUALROSTER_PROFILE_SEASON") == "1")
        {
            var season = Circuit.AnnualCircuitIncentive.BuildSeason(firstProfileDate.Year - 1, firstProfileDate);
            File.WriteAllText(EvidencePath("circuit-season.json"), JsonSerializer.Serialize(season));
        }
    }

    private static void ProfileOneCalendarDate(CalendarController calendar)
    {
        var date = NativeDate;
        CalendarController.BeginDayMeasurement();
        var start = System.Diagnostics.Stopwatch.StartNew();
        calendar.NextDayDate();
        calendar.NextDayEngineSync();
        start.Stop();
        var errors = calendar.LastDayErrors?.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<string>>().Count ?? 0;
        if (NativeDate != date.AddDays(1) || errors != 0)
            throw new InvalidOperationException($"The native profiling day did not complete cleanly. Date {NativeDate:yyyy-MM-dd}, errors {errors}.");
        Plugin.Logger.LogInfo($"CALENDAR PROFILE PASSED: date={NativeDate:yyyy-MM-dd}; wall_ms={start.ElapsedMilliseconds}; engine_ms={CalendarController._dayTickMs}; slowest={CalendarController._slowestHandlerName}; slowest_ms={CalendarController._slowestHandlerMs}; circuit_ms={Circuit.AnnualCircuitIncentive.DailyPayoutMilliseconds}; circuit_reused={Circuit.AnnualCircuitIncentive.UsedClosedPayoutResult}");
    }

    public void Update()
    {
        if (_mode == null || _finished || CalendarController.Instance == null) return;
        try
        {
            if (!_started) StartRun();
            else if (!_waiting) StartDay();
            else if (_eventsCompleted) FinishDay();
            else if (Time.realtimeSinceStartup > _deadline)
                throw new TimeoutException($"The native event queue did not finish for {_date:yyyy-MM-dd}.");
        }
        catch (Exception error)
        {
            _finished = true;
            Plugin.Logger.LogError($"CONTINUOUS CAREER FAILED after {_days} days on {_date:yyyy-MM-dd}: {error}");
            Application.Quit(1);
        }
    }

    private void StartRun()
    {
        _started = true;
        _date = NativeDate;
        if (_mode == "continuous-reload")
        {
            var saved = ReadNativeCheckpoint("continuous-result.json");
            _finished = true;
            Plugin.Logger.LogInfo($"CONTINUOUS CAREER RELOAD PASSED: date={_date:yyyy-MM-dd}; days={saved.DayCount}");
            Application.Quit();
            return;
        }

        _target = GetTarget();
        var resume = _mode == "continuous-resume";
        if (resume) RestoreRun();
        else
        {
            if (_date != FirstDay || GlobalValues.DataTeam.GetAcademyTeam() == null)
                throw new InvalidOperationException("Start on 1 January 2026 with both rosters.");
            File.WriteAllText(EvidencePath(DaysFile), DaysHeader);
        }
        _initialPlayerIds = DevelopmentDiagnostics.CaptureWorld().Select(player => player.Id).ToHashSet(StringComparer.Ordinal);
        GlobalValues.ManagerUndismissable = true;
        PopupCreator.SuppressMatchPopups = true;
        if (int.TryParse(Environment.GetEnvironmentVariable("DUALROSTER_CONTINUOUS_SPEED"), out var speed) && speed is >= 1 and <= 40)
            Time.timeScale = speed;
        Application.targetFrameRate = 120;
        File.WriteAllText(EvidencePath(_cohortFile), CohortHeader);
        RecordCohort();
        Plugin.Logger.LogInfo($"CONTINUOUS CAREER {(resume ? "RESUME LOADED" : "START")}: date={_date:yyyy-MM-dd}; days={_days}; target={_target:yyyy-MM-dd}; slot={SlotController.CurrentSlot}; timescale={Time.timeScale}");
    }

    private void RestoreRun()
    {
        var saved = ReadNativeCheckpoint(ResumeMarker);
        if (_date <= FirstDay || _date >= _target || File.Exists(EvidencePath("continuous-result.json")))
            throw new InvalidOperationException("Start the resume from a copied checkpoint before the requested target, without a prior result.");
        var lines = File.ReadAllLines(EvidencePath(DaysFile));
        var last = FormattableString.Invariant($"{_date:yyyy-MM-dd},{saved.DayCount},");
        if (lines.Length != saved.DayCount + 1 || !lines[^1].StartsWith(last, StringComparison.Ordinal))
            throw new InvalidOperationException("The cloned date journal does not end at the loaded checkpoint.");
        _days = saved.DayCount;
        _matchCount = saved.MatchesResolved;
        _clubMatchCount = saved.ClubMatchesResolved;
        _unresolvedCount = saved.UnresolvedMatches;
        _cohortFile = "continuous-cohorts-resumed.csv";
        if (File.Exists(EvidencePath(_cohortFile)))
            throw new InvalidOperationException("A resumed population journal already exists in this copy.");
    }

    private CareerCheckpoint ReadNativeCheckpoint(string file)
    {
        var saved = JsonSerializer.Deserialize<CareerCheckpoint>(File.ReadAllText(EvidencePath(file)));
        if (saved == null || saved.Slot != SlotController.CurrentSlot || saved.Date != _date ||
            saved.Team != GlobalValues.DataTeam?.Id || saved.Academy != GlobalValues.DataTeam?.GetAcademyTeam()?.Id ||
            saved.DayCount != (_date - FirstDay).Days || saved.ClubBalance != DataFinances.Club.TotalBudget ||
            saved.AcademyBalance != DataFinances.Academy.TotalBudget)
            throw new InvalidOperationException("Reloaded slot, date, rosters or balances do not match the saved checkpoint.");
        return saved;
    }

    private static DateTime GetTarget()
    {
        var value = Environment.GetEnvironmentVariable("DUALROSTER_CONTINUOUS_TARGET");
        if (string.IsNullOrEmpty(value)) return FinalDay;
        if (DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var target) &&
            target > FirstDay && target <= FinalDay) return target;
        throw new InvalidOperationException("The requested probe date is outside the continuous-career range.");
    }

    private void StartDay()
    {
        var calendar = CalendarController.Instance;
        calendar.NextDayDate();
        _date = _date.AddDays(1);
        if (NativeDate != _date)
            throw new InvalidOperationException($"Expected next native date {_date:yyyy-MM-dd}; found {NativeDate:yyyy-MM-dd}.");
        CalendarController.BeginDay();
        _dayStarted = Time.realtimeSinceStartup;
        _deadline = _dayStarted + 180;
        _waiting = true;
        _eventsCompleted = false;
        this.StartCoroutine(RunNativeDay(calendar));
    }

    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private System.Collections.IEnumerator RunNativeDay(CalendarController calendar)
    {
        yield return calendar.StartEventsSequentially(false);
        _eventsCompleted = true;
    }

    private void FinishDay()
    {
        if (NativeDate != _date) throw new InvalidOperationException("The date changed before its event queue completed.");
        var errors = CalendarController.Instance.LastDayErrors;
        var count = errors?.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<string>>().Count ?? 0;
        if (count != 0)
            throw new InvalidOperationException(string.Join(" | ", Enumerable.Range(0, count).Select(i => errors![i])));

        RecordMatches();
        _days++;
        _waiting = false;
        if (_date.Day == 1 || _date == _target) RecordCohort();
        if (_days % 30 == 0 || _date == _target) SaveCheckpoint();
        if (_date != _target) return;
        _finished = true;
        Plugin.Logger.LogInfo($"CONTINUOUS CAREER PASSED: date={_date:yyyy-MM-dd}; days={_days}; total matches resolved by runner={_matchCount}; club matches resolved={_clubMatchCount}; unresolved match entries={_unresolvedCount}");
        Application.Quit();
    }

    private void RecordMatches()
    {
        var matchStart = Time.realtimeSinceStartup;
        var queue = GlobalValues.TodayMatches;
        var total = queue?.Count ?? 0;
        var completed = 0;
        var club = 0;
        var unresolved = 0;
        for (var i = 0; i < total; i++)
        {
            var match = queue![i];
            if (match.IsMatchOver) continue;
            var managed = MatchesEngine.IsOurMatch(match);
            if (managed)
                MatchesEngine.Instance.EndMatch(match, MatchOddsCalculator.Resolve(MatchOddsCalculator.BuildPlan(match, null), match.SeriesType));
            else
                MatchesEngine.Instance.ProccesAIMatch(match, !string.IsNullOrEmpty(match.TournamentId));
            if (match.IsMatchOver)
            {
                completed++;
                if (managed) club++;
            }
            else unresolved++;
        }
        GlobalValues.CurrentMatch = null;
        GlobalValues.WatchingMatch = false;
        _matchCount += completed;
        _clubMatchCount += club;
        _unresolvedCount += unresolved;
        var eventMs = (int)((matchStart - _dayStarted) * 1000);
        var matchMs = (int)((Time.realtimeSinceStartup - matchStart) * 1000);
        File.AppendAllText(EvidencePath(DaysFile), FormattableString.Invariant(
            $"{_date:yyyy-MM-dd},{_days + 1},{total},{completed},{club},{unresolved},{eventMs},{matchMs}\n"));
    }

    private void RecordCohort()
    {
        var active = DevelopmentDiagnostics.CaptureWorld().Where(player => !player.Retired).ToArray();
        var generated = active.Where(player => !_initialPlayerIds.Contains(player.Id)).ToArray();
        var youth = generated.Where(player => player.Age < 21).ToArray();
        var potential = youth.Length == 0 ? 0 : youth.Max(player => player.Potential);
        File.AppendAllText(EvidencePath(_cohortFile), string.Create(CultureInfo.InvariantCulture,
            $"{_date:yyyy-MM-dd},{active.Length},{generated.Length},{youth.Length},{potential:F4}\n"));
    }

    private void SaveCheckpoint()
    {
        if (_days != (_date - FirstDay).Days)
            throw new InvalidOperationException("The completed day count does not match the native date range.");
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam() ?? throw new InvalidOperationException("The managed academy is missing.");
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        var checkpoint = new CareerCheckpoint(_date, _days, main.Id, academy.Id, SlotController.CurrentSlot.ToString(),
            DataFinances.Club.TotalBudget, DataFinances.Academy.TotalBudget, _matchCount, _clubMatchCount, _unresolvedCount);
        var path = EvidencePath(_date == _target ? "continuous-result.json" : "continuous-checkpoint.json");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(checkpoint));
        File.Move(path + ".tmp", path, true);
        Plugin.Logger.LogInfo($"CONTINUOUS CAREER PROGRESS: date={_date:yyyy-MM-dd}; days={_days}/{(_target - FirstDay).Days}; matches={_matchCount}; unresolved={_unresolvedCount}");
    }

    private sealed record CareerCheckpoint(DateTime Date, int DayCount, string Team, string Academy, string Slot,
        int ClubBalance, int AcademyBalance, int MatchesResolved, int ClubMatchesResolved, int UnresolvedMatches);
}
#endif
