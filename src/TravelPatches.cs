using HarmonyLib;
using DualRoster.TournamentFormats;

namespace DualRoster;

internal static class Travel
{
    [ThreadStatic] internal static DataTournament? CurrentTournament;
    [ThreadStatic] internal static bool CheckingEvents;
    [ThreadStatic] internal static DataTeam? PayingTeam;
    [ThreadStatic] internal static string? PlayoffReceipt;

    internal static DataTournament? EventFor(DataTeam team)
    {
        if (CurrentTournament is { } current &&
            (Rules.Registered(current, team) || EplPlayoffTravel.AppliesTo(current))) return current;
        DataTournament? found = null;
        DataTournament? deferredEpl = null;
        var active = DataTournaments.ActiveTournaments;
        if (active == null) return null;
        for (int i = 0; i < active.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTournament>>().Count; i++)
        {
            var t = active[i];
            if (!t.IsLan || t.State == TournamentState.Finished || !Rules.Registered(t, team)) continue;
            if (!EplPlayoffTravel.AllowsBooking(t, team))
            {
                deferredEpl = t;
                continue;
            }
            if (t.State == TournamentState.Registration) continue;
            if (found != null) return null;
            found = t;
        }
        return found ?? deferredEpl;
    }

    private static IEnumerable<DataTeam> Travellers(DataTeam team, DataTournament? tournament)
    {
        yield return team;
        if (tournament == null) yield break;
        var main = GlobalValues.DataTeam;
        var other = team.Id == main.Id ? main.GetAcademyTeam() : main;
        if (other != null && Rules.Registered(tournament, other)) yield return other;
    }

    internal static bool Pay(DataTeam? requested, FinanceType type, Action<DataTeam, DataTournament?> nativePayment)
    {
        if (PayingTeam != null) return true;
        var main = GlobalValues.DataTeam;
        if (main == null || (requested != null && !Rules.IsPlayerTeam(requested))) return true;
        var traveler = requested ?? main;
        var tournament = EventFor(traveler);
        var playoffReceipt = EplPlayoffTravel.ReceiptMarker(tournament);
        foreach (var team in Travellers(traveler, tournament))
        {
            if (!EplPlayoffTravel.AllowsBooking(tournament, team)) continue;
            if (tournament != null && TravelEconomy.HasLinkedBooking(team, tournament, type)) continue;
            PayingTeam = team;
            PlayoffReceipt = playoffReceipt;
            var previousEvent = FinanceJournal.CurrentEvent;
            if (tournament != null) FinanceJournal.CurrentEvent = new(tournament.Id, tournament.Name, tournament.DateEnd.ToString("yyyy-MM"));
            try { nativePayment(team, tournament); }
            finally { PayingTeam = null; PlayoffReceipt = null; FinanceJournal.CurrentEvent = previousEvent; }
        }
        return false;
    }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.CheckEvents))]
internal static class TravelEventContextPatch
{
    static void Prefix()
    {
        EconomyActivation.InitializeForCurrentCareer(GlobalValues.CurrentDate);
        Travel.CheckingEvents = true;
        Travel.CurrentTournament = null;
    }
    static void Postfix() => EplPlayoffTravel.ReconcileActive();
    static void Finalizer() { Travel.CheckingEvents = false; Travel.CurrentTournament = null; }
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.TravellingTeam))]
internal static class TravelTournamentPatch
{
    static bool Prefix(DataTournament __0, ref DataTeam __result)
    {
        // The stock event-level booking still runs before the Swiss start. This edition books on the playoff draw.
        if (!Travel.CheckingEvents || !EplPlayoffTravel.AppliesTo(__0)) return true;
        __result = null!;
        return false;
    }

    static void Postfix(DataTournament __0) { if (Travel.CheckingEvents) Travel.CurrentTournament = __0; }
}

[HarmonyPatch(typeof(FinancesEventEngine), nameof(FinancesEventEngine.BuyTickets))]
internal static class TicketsPatch
{
    static bool Prefix(FinancesEventEngine __instance, bool __0, DataTeam __1) =>
        Travel.Pay(__1, FinanceType.TICKETS, (team, tournament) =>
        {
            if (__0) __instance.BuyTickets(true, team);
            else TravelEconomy.BookStandard(__instance, tournament, team, FinanceType.TICKETS, false,
                () => __instance.BuyTickets(false, team));
        });
}

[HarmonyPatch(typeof(FinancesEventEngine), nameof(FinancesEventEngine.FiveStarHotel))]
internal static class HotelPatch
{
    static bool Prefix(FinancesEventEngine __instance, bool __0, DataTeam __1) =>
        Travel.Pay(__1, FinanceType.HOTEL, (team, tournament) =>
        {
            if (__0) __instance.FiveStarHotel(true, team);
            else TravelEconomy.BookStandard(__instance, tournament, team, FinanceType.HOTEL, false,
                () => __instance.FiveStarHotel(false, team));
        });
}

[HarmonyPatch(typeof(FinancesEventEngine), nameof(FinancesEventEngine.BuyTicketsWithoutEM))]
internal static class UnmanagedTicketsPatch
{
    static bool Prefix(FinancesEventEngine __instance) => Travel.Pay(
        Travel.CheckingEvents && Travel.CurrentTournament != null ? TournamentEngine.TravellingTeam(Travel.CurrentTournament) : null,
        FinanceType.TICKETS, (team, tournament) => TravelEconomy.BookStandard(__instance, tournament, team,
            FinanceType.TICKETS, true, __instance.BuyTicketsWithoutEM));
}

[HarmonyPatch(typeof(FinancesEventEngine), nameof(FinancesEventEngine.BookHotelWithoutEM))]
internal static class UnmanagedHotelPatch
{
    static bool Prefix(FinancesEventEngine __instance) => Travel.Pay(
        Travel.CheckingEvents && Travel.CurrentTournament != null ? TournamentEngine.TravellingTeam(Travel.CurrentTournament) : null,
        FinanceType.HOTEL, (team, tournament) => TravelEconomy.BookStandard(__instance, tournament, team,
            FinanceType.HOTEL, true, __instance.BookHotelWithoutEM));
}

// Vanilla travel passes a null ledger, even for an academy-only trip.
// Scope the correction to the native travel call; wages and other expenses retain their rules.
[HarmonyPatch(typeof(FinancesEventEngine), nameof(FinancesEventEngine.FinanceOperation))]
internal static class TravelLedgerPatch
{
    static void Prefix(FinanceType __1, ref string __2, ref BudgetLedger __3)
    {
        var team = Travel.PayingTeam;
        if (team == null || (__1 != FinanceType.TICKETS && __1 != FinanceType.HOTEL)) return;
        __3 = DataFinances.LedgerOfUserSquad(team);
        __2 = $"{__2} · {team.Name}";
        if (Travel.PlayoffReceipt != null) __2 += $" · {FinanceJournal.CurrentEvent?.Name}{Travel.PlayoffReceipt}";
        Plugin.Logger.LogInfo($"Travel expense: {__1}, roster={team.Name}");
    }
}

[HarmonyPatch(typeof(DataEmails), nameof(DataEmails.Add))]
internal static class TravelEmailCaptionPatch
{
    static void Prefix(DataEmail __0)
    {
        if (Travel.PayingTeam != null && __0 != null)
            __0.Subject = $"{__0.Subject} · {Travel.PayingTeam.Name}";
    }
}
