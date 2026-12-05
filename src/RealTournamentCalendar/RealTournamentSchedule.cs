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
        foreach (var tournament in _schedule)
        {
            if (tournament.Tier != edition.Tier || tournament.IsLan != edition.IsLan) continue;
            if (StringComparer.Ordinal.Equals(tournament.Id, edition.Key) ||
                StringComparer.OrdinalIgnoreCase.Equals(tournament.Name, edition.Name) ||
                edition.Aliases.Contains(tournament.Name, StringComparer.OrdinalIgnoreCase))
                return tournament;
        }
        return null;
    }

    private static DataTournament Create(RealTournamentEdition edition)
    {
        var tournament = new DataTournament
        {
            Id = edition.Key,
            CupId = edition.Key,
            Tier = edition.Tier,
            Rating = edition.Tier == TournamentType.T1 ? 3.5f : 2.25f,
            IsLan = edition.IsLan,
        };
        ApplyEdition(tournament, edition);
        return tournament;
    }

    private static void ApplyEdition(DataTournament tournament, RealTournamentEdition edition)
    {
        var oldName = tournament.Name;
        var description = tournament.Description;
        tournament.Name = edition.Name;
        if (!string.IsNullOrWhiteSpace(oldName) && !string.IsNullOrWhiteSpace(description))
            tournament.Description = description.Replace(oldName, edition.Name, StringComparison.OrdinalIgnoreCase);
        var countryChanged = edition.Country.Length > 0 &&
            !StringComparer.OrdinalIgnoreCase.Equals(edition.Country, tournament.Country);
        if (countryChanged) tournament.Country = edition.Country;
        if (countryChanged || edition.City.Length > 0) tournament.City = edition.City;
        if (edition.FinalDay is { } end)
        {
            tournament.DateEnd = new Il2CppSystem.DateTime(end.Ticks);
            tournament.HasSchedule = true;
        }
        if (edition.PrizeFund > 0 && tournament.Tier != TournamentType.Major)
            tournament.PrizeFund = edition.PrizeFund;
    }
}

[HarmonyPatch(typeof(TournamentYearScheduler), nameof(TournamentYearScheduler.ScheduleYear))]
internal static class RealTournamentSchedulePatch
{
    private static void Postfix(NativeScheduleView __0, int __1)
    {
        var editions = RealTournamentCatalog.ForYear(__1);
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
