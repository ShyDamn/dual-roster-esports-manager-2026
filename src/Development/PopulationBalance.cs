using BepInEx;
using HarmonyLib;
using DualRoster.Development;

namespace DualRoster;

internal static class PopulationBalance
{
    private static readonly string SettingPath = Path.Combine(Paths.ConfigPath, "DualRoster", "population-balance.txt");
    private static bool? _enabledOverride;
    private static int _applicationCount;

    internal static bool Enabled
    {
        get
        {
            if (_enabledOverride.HasValue) return _enabledOverride.Value;
            try { return File.Exists(SettingPath) && File.ReadAllText(SettingPath).Trim() == "on"; }
            catch { return false; }
        }
    }

    internal static int ApplicationCount => Volatile.Read(ref _applicationCount);
    internal static void SetOverride(bool? enabled) => _enabledOverride = enabled;

    internal static void SetEnabled(bool enabled)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingPath)!);
        var temp = SettingPath + ".tmp";
        try
        {
            File.WriteAllText(temp, enabled ? "on" : "off");
            File.Move(temp, SettingPath, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static BalanceCorrectionPlan Evaluate()
    {
        try
        {
            if (PlayerGeneration.Instance == null) return new(false, 0, 0, "native generator unavailable");
            var players = DevelopmentDiagnostics.CaptureWorld().Where(p => !p.Retired && p.Age >= 0).ToArray();
            var young = players.Count(p => p.Age <= 20);
            var current = PlayerGeneration._wonderkidPercent;
            var plan = PopulationBalancePolicy.Evaluate(players.Length, young, current, Enabled);
            if (plan.Apply && RetirementRoll.BirthsOwed <= 0)
                return new(false, plan.OriginalWonderkidShare, plan.OriginalWonderkidShare, "waiting for native retirement replacement");
            return plan;
        }
        catch { return new(false, 0, 0, "native generator unavailable"); }
    }

    internal static bool TryApply(PlayerGeneration instance, out float original)
    {
        original = -1;
        if (!Enabled) return false;
        try
        {
            if (RetirementRoll.BirthsOwed <= 0) return false;
            var current = PlayerGeneration._wonderkidPercent;
            var players = DevelopmentDiagnostics.CaptureWorld().Where(p => !p.Retired && p.Age >= 0).ToArray();
            var plan = PopulationBalancePolicy.Evaluate(players.Length,
                players.Count(p => p.Age <= 20), current, true);
            if (!plan.Apply) return false;
            original = current;
            PlayerGeneration._wonderkidPercent = plan.AdjustedWonderkidShare;
            Interlocked.Increment(ref _applicationCount);
            return true;
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"Optional native youth-balance correction was skipped: {e.Message}");
            return false;
        }
    }

    internal static void Restore(PlayerGeneration instance, float original)
    {
        if (original < 0) return;
        try { PlayerGeneration._wonderkidPercent = original; }
        catch (Exception e) { Plugin.Logger.LogError($"Native generation setting restore failed: {e.Message}"); }
    }
}

[HarmonyPatch(typeof(PlayerGeneration), nameof(PlayerGeneration.ChecForCreateEvent))]
internal static class NativeYouthGenerationPatch
{
    private static void Prefix(PlayerGeneration __instance, out float __state)
    {
        __state = -1;
        if (PopulationBalance.TryApply(__instance, out var original)) __state = original;
    }

    private static Exception? Finalizer(PlayerGeneration __instance, float __state, Exception? __exception)
    {
        PopulationBalance.Restore(__instance, __state);
        return __exception;
    }
}
