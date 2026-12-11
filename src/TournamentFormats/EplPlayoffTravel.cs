using HarmonyLib;

namespace DualRoster.TournamentFormats;

internal static class EplPlayoffTravel
{
    internal static bool AppliesTo(DataTournament? tournament) => Playoff(tournament) != null;

    internal static bool AllowsBooking(DataTournament? tournament, DataTeam team) =>
        Playoff(tournament) is not { } playoff ||
        tournament is { State: TournamentState.InProgress } && tournament.CurrentStageIndex == tournament.Stages.Count - 1 &&
        Rules.Registered(tournament, team) && !team.IsDisbanded && playoff.HasParticipant(team.Id);

    internal static DateTime? FirstMatchDay(DataTournament? tournament)
    {
        if (Playoff(tournament)?.Rounds is not { } rounds ||
            !rounds.TryGetValue(0, out var opening) || opening.Count == 0) return null;
        var date = new DateTime(opening[0].DateTime.Ticks).Date;
        return date.Ticks >= tournament!.DateStart.Date.Ticks && date.Ticks <= tournament.DateEnd.Date.Ticks ? date : null;
    }

    internal static string? ReceiptMarker(DataTournament? tournament) =>
        AppliesTo(tournament) ? $" [LAN:{tournament!.Id}]" : null;

    private static void BookIfDue(DataTournament tournament)
    {
        if (tournament is not { State: TournamentState.InProgress } ||
            FirstMatchDay(tournament) is not { } starts || GlobalValues.CurrentDate.Date.Ticks > starts.Ticks ||
            tournament.CurrentStageIndex != tournament.Stages.Count - 1 ||
            GlobalValues.DataTeam is not { } main || FinancesEventEngine.Instance is not { } engine) return;

        var travellers = new[] { main, main.GetAcademyTeam() }
            .Where(team => team != null && AllowsBooking(tournament, team)).ToArray();
        if (travellers.Length == 0) return;
        var traveller = travellers[0];
        var previous = Travel.CurrentTournament;
        Travel.CurrentTournament = tournament;
        try
        {
            // The regular native calls post the debit and the booking confirmation.
            engine.BuyTickets(false, traveller);
            engine.FiveStarHotel(false, traveller);
            if (travellers.All(team => TravelEconomy.HasLinkedBooking(team, tournament, FinanceType.TICKETS)))
                tournament.IsHaveTickets = true;
            if (travellers.All(team => TravelEconomy.HasLinkedBooking(team, tournament, FinanceType.HOTEL)))
                tournament.IsHaveReservation = true;
        }
        finally { Travel.CurrentTournament = previous; }
    }

    internal static void ReconcileActive()
    {
        if (DataTournaments.ActiveTournaments is not { } active) return;
        var count = active.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTournament>>().Count;
        for (var index = 0; index < count; index++)
        {
            var tournament = active[index];
            if (tournament is { State: TournamentState.InProgress }) TryBook(tournament);
        }
    }

    internal static void TryBook(DataTournament tournament)
    {
        try { BookIfDue(tournament); }
        catch (Exception error) { Plugin.Logger.LogWarning($"EPL playoff travel booking failed for {tournament.Id}: {error.Message}"); }
    }

    private static Stage? Playoff(DataTournament? tournament)
    {
        if (tournament is not { IsLan: true, HasSchedule: true, Stages: { Count: > 1 } stages } ||
            !EditionFormat.IsProLeagueEdition(tournament)) return null;
        return stages[stages.Count - 1] is { StageType: StageType.Playoff } stage ? stage : null;
    }
}

[HarmonyPatch(typeof(DataTournament), nameof(DataTournament.MoveToNextStage))]
internal static class EplPlayoffTravelAdvancePatch
{
    private static void Postfix(DataTournament __instance) => EplPlayoffTravel.TryBook(__instance);
}
