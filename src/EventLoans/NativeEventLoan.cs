using DualRoster.Shared;
using DualRoster.CareerInvitations;
using DualRoster.RegionalVrs;
using HarmonyLib;

namespace DualRoster.EventLoans;

internal static class NativeEventLoan
{
    internal static DateTime Today => new(GlobalValues.CurrentDate.Ticks);

    private static bool HasBooking(DataTournament tournament, DataTeam borrower) =>
        Rules.Registered(tournament, borrower) || tournament.State == TournamentState.Upcoming &&
        EarlyInvites.ForDiscovery(tournament, borrower) is { Accepted: true };

    internal static DataTournament[] Options(DataPlayer player, DataTeam borrower, long arrival)
    {
        return DataTournaments.GetByDateRange(GlobalValues.CurrentDate.AddDays(-24), GlobalValues.CurrentDate.AddMonths(18), null)
            .ToArray().Where(t => t != null && IsSelectable(player, t, borrower, arrival))
            .OrderBy(t => t.DateEnd.Ticks).ThenBy(t => t.Name, StringComparer.CurrentCulture).ToArray();
    }

    internal static bool IsSelectable(DataPlayer player, DataTournament tournament, DataTeam borrower, long arrival) =>
        player is { Retired: false, Contract: { IsContract: true, TypeContract: not TypeContract.LOAN } contract } &&
        tournament.State != TournamentState.Finished && HasBooking(tournament, borrower) &&
        EventLoanDeadline.CanSelect(Today, new DateTime(arrival), FirstMatch(tournament, borrower),
            new DateTime(tournament.DateEnd.Ticks), new DateTime(contract.EndDate.Ticks));

    private static DateTime FirstMatch(DataTournament tournament, DataTeam borrower) => tournament.Tier == TournamentType.Major
        ? MajorAttendance.FirstMatchDay(tournament, borrower)
        : new DateTime(tournament.DateStart.Ticks);

    internal static bool MatchLoan(EventLoanTerm term, DataPlayer player)
    {
        if (player is not { Retired: false, Contract: { IsContract: true, TypeContract: TypeContract.LOAN } contract })
            return false;
        return term.MatchesSignedLoan(player.Id, LoanEngine.ResolveLoanParentId(contract), player.TeamId, contract.StartDate.Ticks);
    }

    internal static void Renew(EventLoanTerm term, bool canReturn = true)
    {
        if (DataPlayers.Get(term.PlayerId) is not { } player || !MatchLoan(term, player)) return;
        var tournament = DataTournaments.Get(term.EventId);
        var status = tournament switch
        {
            null => EventLoanStatus.Missing,
            { State: TournamentState.Finished } => EventLoanStatus.Finished,
            _ when DataTeams.Get(term.BorrowerId) is not { IsDisbanded: false } borrower || !HasBooking(tournament, borrower) =>
                EventLoanStatus.Withdrawn,
            _ => EventLoanStatus.Live
        };
        var due = term.ReturnDay(Today, status, tournament?.DateEnd.Ticks);
        var contract = player.Contract;
        // No return while a native match or Major lock owns either roster.
        if (due <= Today.Date)
        {
            if (!canReturn || DataOffers.HasAgreedPendingDeal(player) || LoanEngine.ReturnHeldByTournament(player) != null ||
                LoanEngine.ReturnHeldByPreMajorFreeze(player)) return;
            if (DataTeams.Get(term.OwnerId) is { IsDisbanded: false } owner && LoanEngine.NoSeatAtHome(owner)) return;
            LoanEngine.ProcessLoanReturn(player);
        }
        else if (contract.EndDate.Ticks != due.Ticks)
            contract.EndDate = PlayerDate(due);
    }

    internal static Il2CppSystem.DateTime PlayerDate(DateTime date) => new(date.Ticks);

    internal static void Report(Exception error) => Plugin.Logger.LogWarning($"Tournament loan was not processed: {error.Message}");
}

[HarmonyPatch(typeof(ContractOffer), nameof(ContractOffer.GetLoanEndDate))]
internal static class EventLoanOfferEndPatch
{
    private static void Postfix(ContractOffer __instance, ref Il2CppSystem.DateTime __result)
    {
        try
        {
            if (EventLoanBook.Active()?.Find(__instance) is not { } term) return;
            var tournament = DataTournaments.Get(term.EventId);
            var returnDay = term.ReturnDay(NativeEventLoan.Today, tournament != null ? EventLoanStatus.Live : EventLoanStatus.Missing,
                tournament?.DateEnd.Ticks);
            if (returnDay.Ticks > __instance.TransferDate.Ticks) __result = NativeEventLoan.PlayerDate(returnDay);
        }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }
}

[HarmonyPatch(typeof(MemberContract), nameof(MemberContract.NewContract))]
internal static class EventLoanArrivalPatch
{
    private static void Prefix(ContractOffer offer, out EventLoanTerm? __state)
    {
        __state = null;
        try { __state = EventLoanBook.Active()?.Find(offer); }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }

    private static void Postfix(MemberContract __instance, EventLoanTerm? __state)
    {
        if (__state is not { SignedStart: 0 } term || __instance.TypeContract != TypeContract.LOAN) return;
        try
        {
            var book = EventLoanBook.Active();
            if (book == null || DataPlayers.Get(term.PlayerId) is not { Contract: { } contract } player ||
                contract.Pointer != __instance.Pointer) return;
            var signed = term with { SignedStart = contract.StartDate.Ticks };
            // Arrival still has to finish its native settlement after this hook.
            if (NativeEventLoan.MatchLoan(signed, player) && book.Save(signed)) NativeEventLoan.Renew(signed, canReturn: false);
        }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }
}

[HarmonyPatch(typeof(ContractEngine), nameof(ContractEngine.NextDay))]
internal static class EventLoanDailyPatch
{
    private static void Prefix()
    {
        try
        {
            if (EventLoanBook.Active() is not { } book) return;
            foreach (var term in book.SignedLoans()) NativeEventLoan.Renew(term);
        }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }
}

[HarmonyPatch(typeof(UserContextMenuBuilder), nameof(UserContextMenuBuilder.BuildItems))]
internal static class EventLoanContextPatch
{
    private static void Postfix(DataUser __0, Il2CppSystem.Collections.Generic.List<UserContextMenuItem> __result)
    {
        try
        {
            if (__result == null || __0?.TryCast<DataPlayer>() is not { } player ||
                player.Contract?.TypeContract != TypeContract.LOAN || EventLoanBook.Active() is not { } book) return;
            var term = book.SignedLoans().FirstOrDefault(loan => NativeEventLoan.MatchLoan(loan, player));
            if (term == null) return;
            var name = DataTournaments.Get(term.EventId)?.Name ?? new DateTime(term.AgreedReturn).ToString("dd.MM.yyyy");
            __result.Add(new UserContextMenuItem
            {
                Label = UiText.T($"Аренда до конца · {name}", $"Loan through · {name}"),
                Enabled = false
            });
        }
        catch (Exception error) { NativeEventLoan.Report(error); }
    }
}
