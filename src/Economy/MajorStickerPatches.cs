using HarmonyLib;

namespace DualRoster;

internal static class MajorStickerEconomy
{
    internal static RoyaltyAllocation? Apply(DataTournament? tournament, DataTeam? team, StickerPayout? payout)
    {
        if (tournament == null || team == null || payout == null || tournament.Tier != TournamentType.Major
            || tournament.State != TournamentState.Finished || payout.Stickers == null
            || payout.TournamentId != tournament.Id || payout.TeamId != team.Id) return null;

        var options = EconomySettings.Current.MajorStickers;
        if (!options.Enabled || !EconomyActivation.IsForwardEvent(tournament.DateStart)) return null;
        var (placement, conservativeFallback) = PlacementOf(tournament, team);
        if (placement is < 1 or > 32) return null;

        var playerShares = new List<StickerShare>();
        StickerShare? teamShare = null;
        for (var i = 0; i < payout.Stickers.Count; i++)
        {
            var share = payout.Stickers[i];
            if (share.IsTeamSticker)
            {
                if (teamShare != null) return null;
                teamShare = share;
            }
            else playerShares.Add(share);
        }
        if (teamShare == null || playerShares.Count == 0) return null;

        var allocation = MajorRoyaltyCalculator.Calculate(options.GrossEventRevenueEstimate, placement,
            options.PlacementBasisPoints, options.OrganizationPercent, playerShares.Count);
        if (allocation == null || allocation.TeamPool > int.MaxValue || allocation.OrganizationRevenue > int.MaxValue)
            return null;

        // The native payout amount is the amount credited to the organization. Player
        // autograph shares remain visible by nickname but never enter that budget.
        payout.Amount = (int)allocation.OrganizationRevenue;
        payout.Remaining = (int)allocation.OrganizationRevenue;
        teamShare.Amount = (int)allocation.OrganizationRevenue;
        for (var i = 0; i < playerShares.Count; i++) playerShares[i].Amount = (int)allocation.PlayerShares[i];

        var placementText = conservativeFallback ? "32 conservative lower-bound (no native final placement)" : placement.ToString();
        Plugin.Logger.LogInfo($"Major sticker allocation: {tournament.Name}, {team.Name}, place={placementText}, gross estimate={allocation.GrossEventRevenue}, organization={allocation.OrganizationRevenue}, player pool={allocation.PlayerPool}, autograph slots={playerShares.Count}");
        return allocation;
    }

    internal static bool IsRebalanced(StickerPayout? payout)
    {
        if (payout == null || payout.Amount <= 0 || string.IsNullOrEmpty(payout.TournamentId)
            || payout.Stickers == null || payout.History == null) return false;
        var tournament = DataTournaments.Get(payout.TournamentId);
        if (tournament == null || tournament.Tier != TournamentType.Major
            || !EconomyActivation.IsForwardEvent(tournament.DateStart)) return false;

        StickerShare? teamShare = null;
        long playerTotal = 0;
        var playerCount = 0;
        for (var i = 0; i < payout.Stickers.Count; i++)
        {
            var share = payout.Stickers[i];
            if (share.IsTeamSticker)
            {
                if (teamShare != null) return false;
                teamShare = share;
            }
            else { playerTotal += share.Amount; playerCount++; }
        }

        return teamShare != null && teamShare.Amount == payout.Amount && playerCount > 0 && playerTotal > 0;
    }

    internal static bool TryMonthlyAllocation(StickerPayout payout, int year, int month, out int organization, out int players)
    {
        organization = players = 0;
        if (!IsRebalanced(payout) || payout.Amount <= 0) return false;

        long playerTotal = 0;
        for (var i = 0; i < payout.Stickers.Count; i++)
            if (!payout.Stickers[i].IsTeamSticker) playerTotal += payout.Stickers[i].Amount;

        var currentMonthKey = year * 12 + month;
        long organizationBefore = 0, organizationThisMonth = 0;
        for (var i = 0; i < payout.History.Count; i++)
        {
            var payment = payout.History[i];
            var paymentMonthKey = payment.Date.Year * 12 + payment.Date.Month;
            if (paymentMonthKey < currentMonthKey) organizationBefore += payment.Amount;
            else if (paymentMonthKey == currentMonthKey) organizationThisMonth += payment.Amount;
        }
        if (organizationThisMonth <= 0 || organizationThisMonth > int.MaxValue) return false;

        var playerThisMonth = MajorRoyaltyCalculator.PlayerShareForMonth(playerTotal, payout.Amount,
            organizationBefore, organizationThisMonth);
        if (playerThisMonth > int.MaxValue || organizationThisMonth + playerThisMonth > int.MaxValue) return false;
        organization = (int)organizationThisMonth;
        players = (int)playerThisMonth;
        return true;
    }

    internal static Il2CppSystem.Collections.Generic.List<StickerShare>? SplitMonth(
        StickerPayout payout,
        int organization,
        int players,
        int total)
    {
        var cast = StickerMoney.CastOf(payout);
        if (cast == null || cast.Count == 0) return null;
        var playerList = cast.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<StickerPlayer>>();
        var shares = StickerMoney.Split(total, playerList);
        if (shares == null || shares.Count == 0) return null;

        StickerShare? teamShare = null;
        var playerShares = new List<StickerShare>();
        for (var i = 0; i < shares.Count; i++)
        {
            var share = shares[i];
            if (share.IsTeamSticker)
            {
                if (teamShare != null) return null;
                teamShare = share;
            }
            else playerShares.Add(share);
        }
        if (teamShare == null || playerShares.Count == 0) return null;

        teamShare.Amount = organization;
        var playerValues = MajorRoyaltyCalculator.SplitEqually(players, playerShares.Count);
        for (var i = 0; i < playerShares.Count; i++) playerShares[i].Amount = (int)playerValues[i];
        return shares;
    }

    private static (int Placement, bool ConservativeFallback) PlacementOf(DataTournament tournament, DataTeam team)
    {
        int? finalListIndex = null;
        var finalList = tournament.FinalList;
        if (finalList != null)
            for (var i = 0; i < finalList.Count; i++)
                if (finalList[i].TeamId == team.Id) { finalListIndex = i; break; }

        var row = DataTournaments.GetHistoryRow(tournament.Id);
        // Some native builds only list the playoff FinalList; early-stage teams have
        // a zero in history. Do not substitute their pre-tournament seeding as a result.
        int? historyPlace = row?.Places != null && row.Places.ContainsKey(team.Id)
            ? row.Places[team.Id] : null;
        return MajorRoyaltyCalculator.ResolvePlacement(finalListIndex, historyPlace, Rules.Registered(tournament, team));
    }
}

[HarmonyPatch(typeof(StickerMoney), nameof(StickerMoney.Build))]
internal static class MajorStickerBuildPatch
{
    static void Postfix(DataTournament __0, DataTeam __1, StickerPayout __result)
    {
        try { MajorStickerEconomy.Apply(__0, __1, __result); }
        catch (Exception e) { Plugin.Logger.LogError($"Major sticker royalty adjustment skipped safely: {e}"); }
    }
}

internal readonly record struct StickerMonthDisplayScope(bool Active, int Year, int Month);

internal static class StickerMonthDisplayContext
{
    [ThreadStatic] private static StickerMonthDisplayScope _current;
    internal static StickerMonthDisplayScope Current { get => _current; set => _current = value; }
}

[HarmonyPatch(typeof(FinancesStickersSection), nameof(FinancesStickersSection.ThisMonth))]
internal static class MajorStickerThisMonthContextPatch
{
    static void Prefix(Il2CppSystem.DateTime __1, out StickerMonthDisplayScope __state)
    {
        __state = StickerMonthDisplayContext.Current;
        StickerMonthDisplayContext.Current = new(true, __1.Year, __1.Month);
    }

    static void Finalizer(StickerMonthDisplayScope __state) => StickerMonthDisplayContext.Current = __state;
}

[HarmonyPatch(typeof(FinancesStickersSection), nameof(FinancesStickersSection.PaidIn))]
internal static class MajorStickerPaidInPatch
{
    static void Postfix(StickerPayout __0, ref int __result)
    {
        var context = StickerMonthDisplayContext.Current;
        if (!context.Active || !MajorStickerEconomy.TryMonthlyAllocation(__0, context.Year, context.Month,
                out var organization, out var players) || __result != organization) return;
        __result = organization + players;
    }
}

[HarmonyPatch(typeof(StickerMoney), nameof(StickerMoney.SplitOfMonth))]
internal static class MajorStickerMonthlySplitPatch
{
    static bool Prefix(StickerPayout __0, int __1, ref Il2CppSystem.Collections.Generic.List<StickerShare> __result)
    {
        var context = StickerMonthDisplayContext.Current;
        if (!context.Active || !MajorStickerEconomy.TryMonthlyAllocation(__0, context.Year, context.Month,
                out var organization, out var players)) return true;
        var total = organization + players;
        if (__1 != total) return true;

        var split = MajorStickerEconomy.SplitMonth(__0, organization, players, total);
        if (split == null) return true;
        __result = split;
        return false;
    }
}
