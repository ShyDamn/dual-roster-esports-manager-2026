using UnityEngine;
using DualRoster.Shared;

namespace DualRoster;

public sealed class RosterPanel : MonoBehaviour
{
    public RosterPanel(IntPtr pointer) : base(pointer) { }
    private static RosterPanel? _instance;
    private NativeTournamentEntries? _entries;
    private float _nextRefresh;
#if DUALROSTER_TESTING
    private bool _tested;
    private bool _testLoading;
    private float _testDiagnosticAt;
    private float _testViewReadyAt;
#endif

    public void Awake() => _instance = this;

    internal static bool Bind(TournamentOverview view) => _instance?.BindEntries(view) == true;

    private bool BindEntries(TournamentOverview view)
    {
        try
        {
            if (_entries?.View != view)
            {
                _entries?.Discard();
                _entries = null;
                if (view._tournament?.State == TournamentState.Registration && GlobalValues.DataTeam != null)
                    _entries = new NativeTournamentEntries(view);
            }
            return _entries?.Refresh() == true;
        }
        catch (Exception error)
        {
            _entries?.Discard();
            _entries = null;
            Plugin.Logger.LogError($"Could not mount registration actions on the tournament page: {error}");
            return false;
        }
    }

    public void Update()
    {
#if DUALROSTER_TESTING
        if (Plugin.TestMode && !_testLoading)
        {
            var menu = UnityEngine.Object.FindObjectOfType<MainMenuInitializer>();
            if (Time.unscaledTime >= _testDiagnosticAt)
            {
                _testDiagnosticAt = Time.unscaledTime + 10;
                Plugin.Logger.LogInfo($"TEST startup: menu={(menu != null)}, bootstrapped={menu?.IsBootstrapped}, importing={ImportQueue.IsReimporting}, handover={WorldHandover.InProgress}, time={Time.unscaledTime}");
            }
            if (menu != null && menu.IsBootstrapped && !ImportQueue.IsReimporting && !WorldHandover.InProgress)
            {
                _testLoading = true;
                var testTeam = Environment.GetEnvironmentVariable("DUALROSTER_CREATE_TEST_CAREER");
                if (!string.IsNullOrEmpty(testTeam))
                {
                    try { FreshCareerChecks.Create(menu, testTeam); }
                    catch (Exception error)
                    {
                        Plugin.Logger.LogError($"FRESH CAREER SETUP FAILED: {error}");
                        Application.Quit(1);
                    }
                }
                else
                {
                    var isolatedSlot = Environment.GetEnvironmentVariable("DUALROSTER_TEST_SLOT");
                    menu.LoadSave(int.TryParse(isolatedSlot, out var slot) && slot > 0 ? isolatedSlot : "86719");
                }
            }
        }
#endif
        if (_entries?.View != null && _entries.View.gameObject.activeInHierarchy && Time.unscaledTime >= _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + .25f;
            BindEntries(_entries.View);
        }
#if DUALROSTER_TESTING
        if (Plugin.TestMode && !_tested && GlobalValues.DataTeam != null && TournamentEngine.Instance != null)
        {
            if (Environment.GetEnvironmentVariable("DUALROSTER_CLUB_MENU_CHECKS") == "1" &&
                !ClubManagement.ClubMenuChecks.HasHomeRanking()) return;
            var check = Environment.GetEnvironmentVariable("DUALROSTER_ADVANCED_CAREER_CHECKS");
            if (check is "new-portrait" or "academy-db" or "local-kit-preview" || check?.StartsWith("native-", StringComparison.Ordinal) == true)
            {
                if (!ClubManagement.ClubMenuChecks.HasHomeRanking()) return;
                if (_testViewReadyAt == 0) _testViewReadyAt = Time.unscaledTime + 1.5f;
                if (Time.unscaledTime < _testViewReadyAt) return;
            }
            _tested = true;
            try
            {
                if (check == "native-phantom-national-ewc")
                {
                    NationalWorldCup.NationalWorldCupNativeChecks.Run(this);
                    return;
                }
                RuntimeChecks.Run();
            }
            catch (Exception e)
            {
                Plugin.Logger.LogError($"RUNTIME CHECK FAILED: {e}");
                Application.Quit(1);
                return;
            }
            if (Environment.GetEnvironmentVariable("DUALROSTER_TEST_QUIT") == "1") Application.Quit();
        }
#endif
    }

#if DUALROSTER_TESTING
    internal static string SiblingWarning(DataTournament t, DataTeam? main, DataTeam? academy)
    {
        if (Rules.Registered(t, main) && Rules.CannotEnter(t, academy) == null)
            return UiText.T("Заявлена только основа. Академия тоже может участвовать.", "Only the main team is registered. The academy is also eligible.");
        if (Rules.Registered(t, academy) && Rules.CannotEnter(t, main) == null)
            return UiText.T("Заявлена только академия. Основа тоже может участвовать.", "Only the academy is registered. The main team is also eligible.");
        return "";
    }
#endif
}
