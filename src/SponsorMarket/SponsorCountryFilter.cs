using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace DualRoster.SponsorMarket;

internal sealed class SponsorCountryFilter
{
    internal const string ControlName = "DualRosterSponsorCountry";
    private static readonly Dictionary<IntPtr, SponsorCountryFilter> Filters = new();
    private readonly SponsorFiltersPanel _panel;
    private readonly TMP_Dropdown _control;
    private readonly string[] _countries;
    private readonly string _preference;

    private SponsorCountryFilter(SponsorFiltersPanel panel, TMP_Dropdown control, string[] countries, string preference)
    {
        _panel = panel;
        _control = control;
        _countries = countries;
        _preference = preference;
    }

    internal static string Country(SponsorFilterValues? values) =>
        values != null && Filters.TryGetValue(values.Pointer, out var filter)
            ? filter._countries.ElementAtOrDefault(filter._control.value) ?? "" : "";

    internal static void Ensure(SponsorFiltersPanel panel)
    {
        if (panel.Values == null || panel._typeLabel == null) return;
        var preference = PreferencePath();
        if (Filters.TryGetValue(panel.Values.Pointer, out var previous))
        {
            if (previous._preference == preference) return;
            var oldRow = previous._control.transform.parent.gameObject;
            oldRow.SetActive(false);
            UnityEngine.Object.Destroy(oldRow);
            Filters.Remove(panel.Values.Pointer);
        }
        var original = panel._typeLabel.transform.parent;
        var row = UnityEngine.Object.Instantiate(original.gameObject, original.parent);
        row.name = ControlName;
        row.transform.SetSiblingIndex(original.GetSiblingIndex() + 1);
        var caption = row.transform.Find(panel._typeLabel.name).GetComponent<TMP_Text>();
        caption.text = UiText.T("Страна", "Country");
        var control = row.GetComponentInChildren<TMP_Dropdown>(true);
        control.onValueChanged.RemoveAllListeners();
        var countries = CountryOptions();
        control.ClearOptions();
        var options = new Il2CppSystem.Collections.Generic.List<TMP_Dropdown.OptionData>();
        foreach (var country in countries) options.Add(new TMP_Dropdown.OptionData(CountryLabel(country)));
        control.AddOptions(options);
        var filter = new SponsorCountryFilter(panel, control, countries, preference);
        Filters.Add(panel.Values.Pointer, filter);
        filter.Restore();
        control.onValueChanged.AddListener((UnityAction<int>)filter.Changed);
        if (control.value > 0) panel.OnChanged?.Invoke();
    }

    private static string[] CountryOptions()
    {
        var countries = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var sponsors = DataSponsors.List;
        if (sponsors != null)
        {
            var count = sponsors.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataSponsor>>().Count;
            for (var index = 0; index < count; index++)
            {
                var country = sponsors[index]?.Country;
                if (!string.IsNullOrEmpty(country)) countries.Add(country);
            }
        }
        return countries.Prepend("").ToArray();
    }

    private static string CountryLabel(string country)
    {
        if (country.Length == 0) return UiText.T("Все страны", "All countries");
        var template = MainWindows.Instance?._scouting?.TryCast<ScoutingWindow>()?._playerScouting?._filters?.Nation;
        var names = template?._dropdown?.options;
        var keys = template?._keyOptions;
        if (names != null && keys != null)
            for (var index = 0; index < Math.Min(names.Count, keys.Count); index++)
                if (CountrySpellings.SameCountry(keys[index], country)) return names[index].text;
        return CountrySpellings.SameCountry(country, "Poland") ? UiText.T("Польша", "Poland") : country;
    }
    private void Restore()
    {
        try
        {
            if (_preference.Length == 0 || !File.Exists(_preference) || new FileInfo(_preference).Length > 160) return;
            var country = File.ReadAllText(_preference);
            var index = Array.FindIndex(_countries, value => CountrySpellings.SameCountry(value, country));
            if (index >= 0) _control.SetValueWithoutNotify(index);
        }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Could not restore sponsor country: {ex.Message}"); }
    }

    private void Changed(int _)
    {
        Persist(Country(_panel.Values));
        _panel.RenewBadge();
        _panel.OnChanged?.Invoke();
    }

    private void Persist(string country)
    {
        if (_preference.Length == 0) return;
        var temporary = _preference + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_preference)!);
            File.WriteAllText(temporary, country);
            File.Move(temporary, _preference, true);
        }
        catch (Exception ex) { Plugin.Logger.LogWarning($"Could not save sponsor country: {ex.Message}"); }
    }

    private static string PreferencePath()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Any(c => c is < '0' or > '9')) return "";
        return Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"sponsor-country-{GlobalValues.WorldSeed}.txt");
    }

    internal static void Reset(SponsorFilterValues? values)
    {
        if (values == null || !Filters.TryGetValue(values.Pointer, out var filter)) return;
        filter._control.SetValueWithoutNotify(0);
        filter.Persist("");
    }

    internal static void Remove(SponsorFilterValues? values)
    {
        if (values != null) Filters.Remove(values.Pointer);
    }

    [HarmonyPatch]
    private static class ShowPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SponsorFiltersPanel), nameof(SponsorFiltersPanel.Open));
            yield return AccessTools.Method(typeof(SponsorFiltersPanel), nameof(SponsorFiltersPanel.Toggle));
        }

        private static void Postfix(SponsorFiltersPanel __instance)
        {
            if (__instance._sheet?.activeInHierarchy != true) return;
            try
            {
                Ensure(__instance);
                __instance.RenewBadge();
            }
            catch (Exception ex) { Plugin.Logger.LogWarning($"Could not open sponsor country filter: {ex}"); }
        }
    }

    [HarmonyPatch(typeof(SponsorFiltersPanel), nameof(SponsorFiltersPanel.ResetAll))]
    private static class ResetPatch
    {
        private static void Prefix(SponsorFiltersPanel __instance) => Reset(__instance.Values);
    }

    [HarmonyPatch(typeof(SponsorFiltersPanel), nameof(SponsorFiltersPanel.OnDestroy))]
    private static class DestroyPatch
    {
        private static void Prefix(SponsorFiltersPanel __instance) => Remove(__instance.Values);
    }
}

[HarmonyPatch(typeof(SponsorFilter), nameof(SponsorFilter.Matches))]
internal static class SponsorCountryMatchPatch
{
    private static void Postfix(DataSponsor sponsor, SponsorFilterValues values, ref bool __result)
    {
        if (!__result) return;
        var country = SponsorCountryFilter.Country(values);
        if (country.Length != 0) __result = sponsor != null && CountrySpellings.SameCountry(sponsor.Country, country);
    }
}

[HarmonyPatch(typeof(SponsorFilterValues), nameof(SponsorFilterValues.IsEmpty), MethodType.Getter)]
internal static class SponsorCountryEmptyPatch
{
    private static void Postfix(SponsorFilterValues __instance, ref bool __result) =>
        __result &= SponsorCountryFilter.Country(__instance).Length == 0;
}

[HarmonyPatch(typeof(SponsorFilterValues), nameof(SponsorFilterValues.PanelCount), MethodType.Getter)]
internal static class SponsorCountryBadgePatch
{
    private static void Postfix(SponsorFilterValues __instance, ref int __result)
    {
        if (SponsorCountryFilter.Country(__instance).Length != 0) __result++;
    }
}
