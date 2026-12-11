using DualRoster.CareerQualifiers;
using DualRoster.RegionalVrs;
using DualRoster.TournamentFormats;
using HarmonyLib;
using GameDate = Il2CppSystem.DateTime;

namespace DualRoster.RealTournamentCalendar;

internal static class LoadedSeasonCalendar
{
    private static readonly HashSet<int> ReconciledYears = new();

    internal static void Reset() => ReconciledYears.Clear();

    internal static void Apply(GameDate today)
    {
        var year = today.Year;
        if (year < 2026 || ReconciledYears.Contains(year) || GlobalValues.DataTeam == null ||
            TournamentEngine.Instance is not { } engine) return;
        try
        {
            var allEditions = RealTournamentCatalog.ForScheduleYear(year);
            var editions = year < 2028 ? allEditions.Where(edition => RealTournamentCatalog.IsNationsCupEdition(edition) ||
                EditionFormat.ForEdition(edition) != null ||
                edition.Key is AtlantaQualifierFormat.OpenKey or AtlantaQualifierFormat.ClosedKey).ToArray() : allEditions;
            if (editions.Count == 0)
            {
                ReconciledYears.Add(year);
                return;
            }
            var yearStart = new GameDate(year, 1, 1);
            var existing = DataTournaments.GetByDateRange(yearStart, yearStart.AddYears(1), null).ToArray();
            if (existing.Length == 0) return;

            var store = RegionalMajorStore.Active();
            var changed = 0;
            foreach (var edition in editions)
            {
                if (edition.FinalDay is not { } final || final.Ticks <= today.Ticks) continue;
                var original = existing.FirstOrDefault(entry => RealTournamentSchedule.Matches(entry, edition, false))
                    ?? existing.FirstOrDefault(entry => RealTournamentSchedule.Matches(entry, edition, true));
                if (original == null && edition.Tier == TournamentType.Major) continue;
                if (original != null && !CanReplace(original, edition, today, store, final)) continue;

                var tournament = RealTournamentSchedule.Create(edition, original);
                var config = engine.GetConfig(tournament.Tier);
                var prize = tournament.PrizeFund > 0 ? tournament.PrizeFund : config.CalculateMoney(tournament.Rating);
                tournament.Setup(prize, original?.ERSFund ?? config.CalculateeERS(tournament.Rating));
                if (tournament.DateRegistration.Ticks <= today.Ticks) continue;
                if (original != null && !DataTournaments.Remove(original.Id)) continue;
                try { DataTournaments.Add(tournament); }
                catch
                {
                    if (original != null) DataTournaments.Add(original);
                    throw;
                }
                changed++;
            }
            ReconciledYears.Add(year);
            if (changed > 0)
            {
                DataTournaments.RefreshActiveTournamentsCache(true);
                Plugin.Logger.LogInfo($"Real tournament calendar upgraded in career {year}: {changed} future events.");
            }
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"Career calendar upgrade for {year} could not finish: {error.Message}");
        }
    }

    private static bool CanReplace(DataTournament original, RealTournamentEdition edition, GameDate today,
        RegionalMajorStore? store, DateTime final) =>
        RealTournamentSchedule.IsUncommitted(original) && !original.PreTournamentNoticeSent &&
        original.DateRegistration.Ticks > today.Ticks &&
        store?.EarlyInvitations.ContainsKey(original.Id) != true && store?.Registrations.ContainsKey(original.Id) != true &&
        (original.DateEnd.Ticks != final.Ticks || original.Name != edition.Name || original.Tier != edition.Tier ||
            EditionFormat.ForEdition(edition) is { } format && !format.IsApplied(original));
}

[HarmonyPatch(typeof(HomeWindow_rd2), nameof(HomeWindow_rd2.Renew))]
internal static class LoadedSeasonHomeCalendar
{
    private static void Prefix() => LoadedSeasonCalendar.Apply(GlobalValues.CurrentDate);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.NextDay))]
internal static class LoadedSeasonDailyCalendar
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix() => LoadedSeasonCalendar.Apply(GlobalValues.CurrentDate);
}

[HarmonyPatch(typeof(DataTournaments), nameof(DataTournaments.ResetInternal))]
internal static class LoadedSeasonCalendarReset
{
    private static void Prefix() => LoadedSeasonCalendar.Reset();
}
