using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;
using DualRoster.Shared;

namespace DualRoster.Workshop;

[BepInPlugin("local.dualroster.workshop", "Dual Roster Workshop Loader", "0.4.4")]
public sealed class Loader : BasePlugin
{
    internal const string GameplayId = "local.dualroster.em2026";
    internal static ManualLogSource Logger = null!;
    internal static WorkshopPoller? Poller;
    internal static bool CareerStarted;
    internal static LoaderPhase Phase;
    internal static bool ExplicitWithoutMod;
    internal static string ActiveVersion = "";
    internal static string Status => Phase switch
    {
        LoaderPhase.Ready => UiText.Active(ActiveVersion), LoaderPhase.Downloading => UiText.Downloading,
        LoaderPhase.Unsubscribed => UiText.Unsubscribed, LoaderPhase.Failed => UiText.Failed, _ => UiText.Waiting
    };

    public override void Load()
    {
        Logger = Log;
        GameCompatibility.RequireExactBuild(Paths.GameRootPath, "Workshop loader");
        UiText.LanguageProvider = GameLocale.Code;
#if DUALROSTER_TESTING
        Application.runInBackground = true;
        var testSave = Environment.GetEnvironmentVariable("DUALROSTER_TEST_SAVE");
        if (string.IsNullOrEmpty(testSave) || !File.Exists(Path.Combine(testSave, ".dualroster-test-copy")))
            throw new InvalidOperationException("Test loader requires an isolated save copy.");
        MessagePackStorage.PATH = Path.GetFullPath(testSave);
        JSONStorage.PATH = Path.GetFullPath(testSave);
#endif
        var harmony = new Harmony("local.dualroster.workshop");
        try { harmony.PatchAll(typeof(Loader).Assembly); }
        catch
        {
            harmony.UnpatchSelf();
            throw;
        }
        Poller = AddComponent<WorkshopPoller>();
        AddComponent<LoaderStatus>();
        AddComponent<CareerGate>();
#if DUALROSTER_TESTING
        AddComponent<LoaderChecks>();
#endif
        Log.LogInfo("Workshop loader ready. Only subscribed item 3819071177 is allowed; no mid-career loading.");
    }

    internal static bool BeforeCareer(Action resume)
    {
        // Gameplay loading is fixed for this process after the first confirmed entry.
        if (CareerStarted) return true;
        // One final synchronous check before the game reads the career and runs its migrations.
        Poller?.TryLoad();
        // The menu can reject early clicks while the updated game imports its database.
        if (ImportQueue.IsReimporting || WorldHandover.InProgress) return true;
        if (!CareerGatePolicy.CanEnter(Phase, ExplicitWithoutMod)) { CareerGate.Show(resume); return false; }
        CareerStarted = true;
        ExplicitWithoutMod = false;
        CareerGate.Cancel();
        return true;
    }
}

public sealed class WorkshopPoller : MonoBehaviour
{
    public WorkshopPoller(IntPtr pointer) : base(pointer) { }
    private float _nextPoll;
    private bool _finished, _downloadRequested;
    private bool _attemptedPlugin;
    private bool _checkedLocal;
    private string _previousStatus = "";

    public void Update()
    {
        if (Time.unscaledTime < _nextPoll) return;
        _nextPoll = Time.unscaledTime + .5f;
        TryLoad();
#if DUALROSTER_TESTING
        if (Environment.GetEnvironmentVariable("DUALROSTER_LOADER_SMOKE") == "1" && Time.unscaledTime > 15)
            Application.Quit();
#endif
    }

    internal void TryLoad()
    {
        if (_finished || Loader.CareerStarted) return;
        try
        {
            if (IL2CPPChainloader.Instance.Plugins.ContainsKey(Loader.GameplayId))
            {
                Loader.ActiveVersion = IL2CPPChainloader.Instance.Plugins[Loader.GameplayId].Metadata.Version.ToString();
                SetPhase(LoaderPhase.Ready);
                _finished = true;
                return;
            }
            if (!_checkedLocal)
            {
                _checkedLocal = true;
                if (LocalGameplayPackage.TryRead(Paths.GameRootPath) is { } local)
                {
                    LoadVerifiedPackage(local.Package, local.Root, true);
                    return;
                }
            }
            uint flags;
            string directory;
#if DUALROSTER_TESTING
            var fixture = Environment.GetEnvironmentVariable("DUALROSTER_WORKSHOP_FIXTURE");
            if (!string.IsNullOrEmpty(fixture))
            {
                flags = uint.Parse(Environment.GetEnvironmentVariable("DUALROSTER_WORKSHOP_STATE") ?? "5");
                directory = fixture;
            }
            else
#endif
            {
                if (!Steamworks.SteamClient.IsValid) { SetPhase(LoaderPhase.WaitingForSteam); return; }
                var ugc = Steamworks.SteamUGC.Internal;
                if (ugc == null) return;
                Steamworks.Data.PublishedFileId id = WorkshopPackage.ItemId;
                flags = ugc.GetItemState(id);
                directory = "";
                if (WorkshopPackage.State(flags) == PackageState.Ready)
                {
                    ulong size = 0;
                    uint timestamp = 0;
                    if (!ugc.GetItemInstallInfo(id, ref size, out directory, ref timestamp))
                    { SetPhase(LoaderPhase.Downloading); return; }
                }
                else if (WorkshopPackage.State(flags) == PackageState.WaitingForDownload && !_downloadRequested)
                    _downloadRequested = ugc.DownloadItem(id, false);
            }
            switch (WorkshopPackage.State(flags))
            {
                case PackageState.Unsubscribed:
                    SetPhase(LoaderPhase.Unsubscribed);
                    return;
                case PackageState.WaitingForDownload:
                    SetPhase(LoaderPhase.Downloading);
                    return;
            }
            var package = WorkshopPackage.Read(directory);
            LoadVerifiedPackage(package, directory, false);
        }
        catch (Exception e)
        {
            _finished = true;
            SetPhase(LoaderPhase.Failed);
            Loader.Logger.LogError(e);
        }
    }

    private void LoadVerifiedPackage(WorkshopPackage package, string directory, bool local)
    {
        var snapshot = package.Snapshot(directory, Path.Combine(Paths.CachePath, "DualRosterWorkshop"));
        // Snapshot contains only the verified gameplay DLL.
        _attemptedPlugin = true;
        _finished = true;
        var loaded = IL2CPPChainloader.Instance.LoadPlugins(snapshot);
        if (!loaded.Any(p => p.Metadata.GUID == Loader.GameplayId))
            throw new InvalidOperationException("Gameplay plugin did not load. See BepInEx/LogOutput.log.");
        Loader.ActiveVersion = package.Version;
        SetPhase(LoaderPhase.Ready);
        var source = local ? "verified local runtime" : $"subscribed Workshop item {WorkshopPackage.ItemId}";
        Loader.Logger.LogInfo($"Loaded {source}, version {package.Version}, SHA256 {package.Sha256} from {directory}");
    }

    internal void Retry()
    {
        if (_attemptedPlugin || Loader.CareerStarted) return;
        _finished = false; _downloadRequested = false; _checkedLocal = false; TryLoad();
    }
    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private void SetPhase(LoaderPhase phase)
    {
        Loader.Phase = phase;
        var status = phase == LoaderPhase.Ready ? Loader.ActiveVersion + " active / " + Loader.ActiveVersion + " включён" : phase.ToString();
        if (_previousStatus == status) return;
        _previousStatus = status;
        Loader.Logger.LogInfo(status);
    }
}

[HarmonyPatch(typeof(MainMenuInitializer), nameof(MainMenuInitializer.LoadSave))]
internal static class BeforeLoad { static bool Prefix(MainMenuInitializer __instance, string __0) { var slot = __0; return Loader.BeforeCareer(() => __instance.LoadSave(slot)); } }
[HarmonyPatch(typeof(MainMenuInitializer), nameof(MainMenuInitializer.StartNewGame))]
internal static class BeforeNewGame { static bool Prefix(MainMenuInitializer __instance) => Loader.BeforeCareer(() => __instance.StartNewGame()); }
[HarmonyPatch(typeof(MainMenuInitializer), nameof(MainMenuInitializer.StartTutorial))]
internal static class BeforeTutorial { static bool Prefix(MainMenuInitializer __instance) => Loader.BeforeCareer(() => __instance.StartTutorial()); }
[HarmonyPatch(typeof(MainMenuInitializer), nameof(MainMenuInitializer.StartRandomTeam))]
internal static class BeforeRandom { static bool Prefix(MainMenuInitializer __instance) => Loader.BeforeCareer(() => __instance.StartRandomTeam()); }
