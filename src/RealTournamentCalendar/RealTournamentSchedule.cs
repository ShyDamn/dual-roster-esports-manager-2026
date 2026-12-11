using HarmonyLib;
using NativeSchedule = Il2CppSystem.Collections.Generic.List<DataTournament>;
using NativeScheduleView = Il2CppSystem.Collections.Generic.IReadOnlyList<DataTournament>;

namespace DualRoster.RealTournamentCalendar;

/// <summary>Adapts an unsaved native season. The caller owns setup, registration and persistence.</summary>
internal sealed class RealTournamentSchedule
{
    private readonly NativeSchedule _schedule;

    internal RealTournamentSchedule(NativeSchedule schedule) => _schedule = schedule;

    internal (int Added, int Updated, int Skipped) Apply(IReadOnlyList<RealTournamentEdition> editions)
    {
        var added = 0;
        var updated = 0;
        var skipped = 0;
        foreach (var edition in editions)
        {
            var match = Find(edition);
            if (match != null)
            {
                ApplyEdition(match, edition);
                updated++;
            }
            else if (edition.Tier != TournamentType.Major)
            {
                _schedule.Add(Create(edition));
                added++;
            }
            else
            {
                skipped++;
            }
        }
        return (added, updated, skipped);
    }

    private DataTournament? Find(RealTournamentEdition edition)
    {
        var existing = _schedule.ToArray();
        return existing.FirstOrDefault(tournament => Matches(tournament, edition, false))
            ?? existing.FirstOrDefault(tournament => Matches(tournament, edition, true));
    }

    internal static bool Matches(DataTournament tournament, RealTournamentEdition edition, bool aliases) =>
        (tournament.Tier == TournamentType.Major) == (edition.Tier == TournamentType.Major) &&
        (StringComparer.Ordinal.Equals(tournament.Id, edition.Key) || StringComparer.Ordinal.Equals(tournament.CupId, edition.Key) ||
            StringComparer.OrdinalIgnoreCase.Equals(tournament.Name, edition.Name) ||
            aliases && tournament.IsLan == edition.IsLan &&
            edition.Aliases.Contains(tournament.Name, StringComparer.OrdinalIgnoreCase));

    internal static DataTournament Create(RealTournamentEdition edition, DataTournament? original = null)
    {
        var tournament = new DataTournament
        {
            Id = original?.Id ?? edition.Key,
            CupId = original?.CupId ?? edition.Key,
            LogoKey = original?.LogoKey ?? edition.Key,
            Name = original?.Name ?? "",
            Description = original?.Description ?? "",
            Tier = edition.Tier,
            Rating = original?.Rating ?? (edition.Tier == TournamentType.T1 ? 3.5f : 2.25f),
            IsLan = edition.IsLan,
            Country = original?.Country ?? "",
            City = original?.City ?? "",
            PrizeFund = original?.PrizeFund ?? 0,
        };
        ApplyEdition(tournament, edition);
        return tournament;
    }

    private static void ApplyEdition(DataTournament tournament, RealTournamentEdition edition, bool updateDate = true)
    {
        var oldName = tournament.Name;
        var description = tournament.Description;
        tournament.Name = edition.Name;
        if (tournament.Tier != edition.Tier)
        {
            tournament.Tier = edition.Tier;
            tournament.Rating = edition.Tier == TournamentType.T1 ? Math.Max(tournament.Rating, 3.5f) : tournament.Rating;
            tournament.Description = "";
        }
        else if (!string.IsNullOrWhiteSpace(oldName) && !string.IsNullOrWhiteSpace(description))
            tournament.Description = description.Replace(oldName, edition.Name, StringComparison.OrdinalIgnoreCase);
        if (updateDate) tournament.IsLan = edition.IsLan;
        var countryChanged = edition.Country.Length > 0 &&
            !StringComparer.OrdinalIgnoreCase.Equals(edition.Country, tournament.Country);
        if (countryChanged) tournament.Country = edition.Country;
        if (countryChanged || edition.City.Length > 0) tournament.City = edition.City;
        if (updateDate && edition.FinalDay is { } end)
        {
            tournament.DateEnd = new Il2CppSystem.DateTime(end.Ticks);
            tournament.HasSchedule = true;
        }
        if (edition.PrizeFund > 0 && tournament.Tier != TournamentType.Major)
            tournament.PrizeFund = edition.PrizeFund;
    }

    internal static bool RepairUnstarted(DataTournament tournament, Il2CppSystem.DateTime today)
    {
        if (!IsUncommitted(tournament) ||
            tournament.DateRegistration.Ticks <= today.Ticks) return false;

        var edition = RealTournamentCatalog.ForYear(tournament.DateEnd.Year).FirstOrDefault(item => Matches(tournament, item, false));
        if (edition == null || tournament.IsLan != edition.IsLan) return false;
        var configuration = tournament.Tier == edition.Tier ? null : TournamentEngine.Instance?.GetConfig(edition.Tier);
        if (tournament.Tier == edition.Tier && !VenueChanged(tournament, edition) && !PrizeChanged(tournament, edition)) return false;
        ApplyEdition(tournament, edition, false);
        if (configuration != null) tournament.ERSFund = configuration.CalculateeERS(tournament.Rating);
        Plugin.Logger.LogInfo($"Corrected upcoming tournament {tournament.Id}: {tournament.Tier}, {tournament.Country} {tournament.City}.");
        return true;
    }

    internal static bool IsUncommitted(DataTournament tournament) =>
        tournament is { HasSchedule: true, State: TournamentState.Upcoming, IsHaveTickets: false, IsHaveReservation: false } &&
        !(tournament.Participants?.Count > 0) && !(tournament.MatchIdList?.Count > 0);

    private static bool VenueChanged(DataTournament tournament, RealTournamentEdition edition) =>
        edition.Country.Length > 0 && !StringComparer.OrdinalIgnoreCase.Equals(edition.Country, tournament.Country) ||
        edition.City.Length > 0 && !StringComparer.OrdinalIgnoreCase.Equals(edition.City, tournament.City);

    private static bool PrizeChanged(DataTournament tournament, RealTournamentEdition edition) =>
        edition is { Tier: not TournamentType.Major, PrizeFund: > 0 } && tournament.PrizeFund != edition.PrizeFund;
}

[HarmonyPatch(typeof(TournamentOverview), nameof(TournamentOverview.SetupMainInfo))]
internal static class RealTournamentOverviewRepairPatch
{
    private static void Prefix(TournamentOverview __instance)
    {
        try
        {
            if (__instance._tournament is { } tournament)
                RealTournamentSchedule.RepairUnstarted(tournament, GlobalValues.CurrentDate);
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"Upcoming tournament correction was skipped: {error.Message}");
        }
    }
}

[HarmonyPatch(typeof(TournamentYearScheduler), nameof(TournamentYearScheduler.ScheduleYear))]
internal static class RealTournamentSchedulePatch
{
    private static void Postfix(NativeScheduleView __0, int __1)
    {
        var editions = RealTournamentCatalog.ForScheduleYear(__1);
        if (editions.Count == 0 || __0 is null) return;
        try
        {
            var schedule = __0.TryCast<NativeSchedule>();
            if (schedule == null) return;
            var (added, updated, skipped) = new RealTournamentSchedule(schedule).Apply(editions);
            Plugin.Logger.LogInfo($"Real tournament calendar {__1}: added {added}, matched {updated}, unmatched Major templates {skipped}.");
        }
        catch (Exception error)
        {
            Plugin.Logger.LogWarning($"Real tournament calendar {__1} could not finish: {error.Message}");
        }
    }
}
