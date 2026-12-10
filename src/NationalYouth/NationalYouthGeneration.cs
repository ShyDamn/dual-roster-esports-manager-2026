using DualRoster.CareerPeople;
using DualRoster.Shared;
using HarmonyLib;
using Countries = Il2CppSystem.Collections.Generic.List<string>;
using Players = Il2CppSystem.Collections.Generic.IReadOnlyList<DataPlayer>;

namespace DualRoster.NationalYouth;

internal sealed class NationalYouthGeneration
{
    [ThreadStatic]
    internal static NationalYouthGeneration? Current;

#if DUALROSTER_TESTING
    internal static IReadOnlyList<YouthWave>? TestWaves;
    internal static int? TestDraw;
    internal static int TestCountryPicks;
#endif

    private readonly int _seed;
    private readonly int _day;
    private readonly IReadOnlyList<YouthWave> _waves;
    private readonly List<YouthProfile> _profiles = new();
    private int _attempt;

    private NationalYouthGeneration(int seed, DateOnly day, IReadOnlyList<YouthWave> waves)
    {
        _seed = seed;
        _day = day.DayNumber;
        _waves = waves;
    }

    internal static NationalYouthGeneration? Prepare()
    {
        if (RetirementRoll.BirthsOwed <= 0 || GlobalValues.DataTeam == null || string.IsNullOrEmpty(SlotController.CurrentSlot))
            return null;
        var today = DateOnly.FromDateTime(new DateTime(GlobalValues.CurrentDate.Ticks));
        var waves = NationalYouthHistory.Waves(today);
#if DUALROSTER_TESTING
        if (Plugin.TestMode && TestWaves != null) waves = TestWaves;
#endif
        return waves.Count == 0 ? null : new NationalYouthGeneration(GlobalValues.WorldSeed, today, waves);
    }

    internal string? Country(Countries countries)
    {
        var index = _attempt++;
        if (NationalYouthPolicy.Choose(_waves, Draw(index * 2)) is not { } country) return null;
        foreach (var known in countries)
        {
            if (!CountrySpellings.SameCountry(known, country)) continue;
            RecordProfile(known, Draw(index * 2 + 1));
#if DUALROSTER_TESTING
            TestCountryPicks++;
#endif
            return known;
        }
        return null;
    }

    private int Draw(int index)
    {
#if DUALROSTER_TESTING
        if (Plugin.TestMode && TestDraw is { } testRoll) return testRoll;
#endif
        return NationalYouthPolicy.Draw(_seed, _day, index);
    }

    private void RecordProfile(string country, int roll)
    {
        if (roll >= 3600 || DataPlayers.List is not { } players) return;
        var count = players.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        _profiles.Add(new YouthProfile(count, country, .84f + .06f * (roll / 3599f)));
    }

    internal void Complete()
    {
        if (_profiles.Count == 0 || DataPlayers.List is not { } players) return;
        var count = players.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        foreach (var profile in _profiles)
        {
            if (profile.Index >= count || players[profile.Index] is not { Retired: false, Age: >= 15 and <= 20, Attributes: not null } player ||
                !string.IsNullOrEmpty(player.TeamId) || !CountrySpellings.SameCountry(player.Country, profile.Country) ||
                DataPlayers.Get(player.Id)?.Pointer != player.Pointer) continue;
            PrepareProspect(player, profile.Potential);
        }
    }

    private static void PrepareProspect(DataPlayer player, float potential)
    {
        var weapon = player.MainRole == PlayerMainRole.AWPer ? AttributeType.Awp : AttributeType.Rifle;
        EmergingTalentGeneration.Raise(player.Attributes, AttributeType.Skill, .68f);
        EmergingTalentGeneration.Raise(player.Attributes, weapon, .72f);
        EmergingTalentGeneration.Raise(player.Attributes, AttributeType.Reaction, .71f);
        if (player.Potential < potential) player.SetAuthoredPotentialForCurrentAge(potential);
        Plugin.Logger.LogInfo($"National scene prospect: {player.Nick}, {player.Country}, age {player.Age}, potential {player.Potential:F3}.");
    }

    private sealed record YouthProfile(int Index, string Country, float Potential);
}

[HarmonyPatch(typeof(PlayerGeneration), nameof(PlayerGeneration.ChecForCreateEvent))]
internal static class NationalYouthReplacementPatch
{
    private static void Prefix(out NationalYouthGeneration? __state)
    {
        __state = NationalYouthGeneration.Current;
        NationalYouthGeneration.Current = null;
        try { NationalYouthGeneration.Current = NationalYouthGeneration.Prepare(); }
        catch (Exception error) { Plugin.Logger.LogWarning($"National youth generation was skipped: {error.Message}"); }
    }

    private static Exception? Finalizer(Exception? __exception, NationalYouthGeneration? __state)
    {
        var completed = NationalYouthGeneration.Current;
        NationalYouthGeneration.Current = __state;
        if (__exception == null && completed != null)
        {
            try { completed.Complete(); }
            catch (Exception error) { Plugin.Logger.LogWarning($"National youth profile was skipped: {error.Message}"); }
        }
        return __exception;
    }
}

[HarmonyPatch(typeof(PlayerGeneration), nameof(PlayerGeneration.PickCountryFromWorld),
    typeof(Countries), typeof(Players), typeof(float))]
internal static class NationalYouthCountryPatch
{
    private static bool Prefix(Countries __0, ref string __result)
    {
        try
        {
            if (NationalYouthGeneration.Current?.Country(__0) is not { } country) return true;
            __result = country;
            return false;
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"National youth country selection used the native distribution: {error.Message}");
            return true;
        }
    }
}
