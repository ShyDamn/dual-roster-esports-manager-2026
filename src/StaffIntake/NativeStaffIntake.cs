using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster.StaffIntake;

internal sealed class NativeStaffIntake
{
    private static readonly StaffRole[] Roles =
    {
        StaffRole.Psychologist, StaffRole.Physiotherapist, StaffRole.Analyst, StaffRole.Scout, StaffRole.Coach,
        StaffRole.EventManager, StaffRole.PrManager, StaffRole.CFO, StaffRole.Lawyer
    };
    private static readonly StaffIntakePolicy Policy = new(Roles.Select(role => (int)role));
    private static IntakeScope? _lastChecked;

    private readonly StaffIntakePeriod _period;
    private readonly int _seed;
    private readonly string _home;

    private NativeStaffIntake(StaffIntakePeriod period, int seed, string home)
    {
        _period = period;
        _seed = seed;
        _home = home;
    }

    internal static void Tick()
    {
        if (GlobalValues.IsTutorial || GlobalValues.DataTeam is not { IsDisbanded: false } team ||
            team.Pointer == IntPtr.Zero || string.IsNullOrWhiteSpace(SlotController.CurrentSlot)) return;

        var day = DateOnly.FromDateTime(new DateTime(GlobalValues.CurrentDate.Ticks));
        var scope = new IntakeScope(team.Pointer, GlobalValues.WorldSeed, StaffIntakePeriod.Containing(day));
        if (scope == _lastChecked || day.Year < 2000) return;

        try
        {
            var countries = NameDatabase.GetCountriesNames()?.ToArray();
            if (countries is not { Length: > 0 } || DataStaffs.List == null || DataTeams.List == null) return;
            _lastChecked = scope;
            new NativeStaffIntake(scope.Period, scope.Seed, Canonical(team.Country)).Recruit(countries);
        }
        catch (Exception error)
        {
            _lastChecked = scope;
            Plugin.Logger.LogWarning($"Quarterly staff intake skipped: {error.Message}");
        }
    }

    private void Recruit(IEnumerable<string> names)
    {
        var countries = names.Where(name => !string.IsNullOrWhiteSpace(name))
            .GroupBy(Canonical, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var clubs = ClubCounts();
        var supply = FreeAgentCounts();
        var cells = countries.Keys.Where(country => country == _home || clubs.GetValueOrDefault(country) >= 4)
            .SelectMany(country => Roles.Select(role => new StaffMarketCell(country, (int)role,
                clubs.GetValueOrDefault(country), supply.GetValueOrDefault((country, role))))).ToArray();

        var local = ExistingBatch(true, StaffIntakePolicy.DomesticLimit);
        var world = ExistingBatch(false, StaffIntakePolicy.InternationalLimit);
        var made = Generate(Policy.SelectDomestic(_home, cells, local.Funded), countries, local.Empty, true) +
            Generate(Policy.SelectInternational(_home, cells, world.Funded), countries, world.Empty, false);
        if (made > 0) Plugin.Logger.LogInfo($"Quarterly staff intake {_period.Year} Q{_period.Quarter}: {made} new free agents.");
    }

    private int Generate(IReadOnlyList<StaffMarketCell> selections, IReadOnlyDictionary<string, string> countries,
        IReadOnlyList<int> availableSlots, bool domestic)
    {
        var generated = 0;
        for (var index = 0; index < selections.Count; index++)
        {
            var candidate = selections[index];
            var slot = availableSlots[index];
            var id = _period.StaffId(_seed, domestic, slot);
            var rating = new Il2CppSystem.Nullable<float>(_period.StartingRating(_seed, domestic, slot));
            var isMale = new Il2CppSystem.Nullable<bool>(((_seed ^ _period.Quarter ^ slot) & 1) == 0);
            var staff = StaffGeneration.GenerateStaff((StaffRole)candidate.Role, countries[candidate.Country], rating, isMale, id);
            if (staff != null && staff.Id == id && DataStaffs.Get(id)?.Pointer == staff.Pointer) generated++;
        }
        return generated;
    }

    private (List<int> Empty, List<StaffMarketCell> Funded) ExistingBatch(bool domestic, int limit)
    {
        var empty = new List<int>(limit);
        var funded = new List<StaffMarketCell>(limit);
        for (var slot = 0; slot < limit; slot++)
        {
            var existing = DataStaffs.Get(_period.StaffId(_seed, domestic, slot));
            if (existing == null) empty.Add(slot);
            else funded.Add(new StaffMarketCell(Canonical(existing.Country), (int)existing.Role, 0, 0));
        }
        return (empty, funded);
    }

    private static Dictionary<string, int> ClubCounts()
    {
        var countries = new Dictionary<string, int>(StringComparer.Ordinal);
        var teams = DataTeams.List;
        var count = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        for (var i = 0; i < count; i++)
        {
            if (teams[i] is not { IsAcademy: false, IsDisbanded: false } team || string.IsNullOrEmpty(team.Country)) continue;
            var country = Canonical(team.Country);
            countries[country] = countries.GetValueOrDefault(country) + 1;
        }
        return countries;
    }

    private static Dictionary<(string Country, StaffRole Role), int> FreeAgentCounts()
    {
        var supply = new Dictionary<(string, StaffRole), int>();
        var staff = DataStaffs.List;
        var count = staff.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataStaff>>().Count;
        for (var i = 0; i < count; i++)
        {
            var candidate = staff[i];
            if (candidate == null || !string.IsNullOrEmpty(candidate.TeamId) || string.IsNullOrEmpty(candidate.Country)) continue;
            var cell = (Canonical(candidate.Country), candidate.Role);
            supply[cell] = supply.GetValueOrDefault(cell) + 1;
        }
        return supply;
    }

    private static string Canonical(string? country) => CountrySpellings.Canonical(country ?? "").Trim().ToUpperInvariant();

    private readonly record struct IntakeScope(IntPtr Team, int Seed, StaffIntakePeriod Period);
}

[HarmonyPatch(typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.Renew))]
internal static class LoadedCareerStaffIntakePatch
{
    private static void Postfix() => NativeStaffIntake.Tick();
}

[HarmonyPatch(typeof(StaffHiringEventEngine), nameof(StaffHiringEventEngine.NextDay))]
internal static class CalendarStaffIntakePatch
{
    private static void Postfix() => NativeStaffIntake.Tick();
}
