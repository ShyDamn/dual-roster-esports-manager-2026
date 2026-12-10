using DualRoster.Shared;
using HarmonyLib;
using NativeCore = Il2CppSystem.Collections.Generic.IReadOnlyList<string>;
using NativeCoreList = Il2CppSystem.Collections.Generic.IReadOnlyCollection<Il2CppSystem.Collections.Generic.IReadOnlyList<string>>;
using NativeCorePlayers = Il2CppSystem.Collections.Generic.IReadOnlyCollection<string>;

namespace DualRoster.CoreBuyout;

[HarmonyPatch(typeof(RosterBuyoutWindow), nameof(RosterBuyoutWindow.Open))]
internal static class RecommendCoreBuyout
{
    private static void Postfix(DataTeam __0)
    {
        if (!RosterBuyoutWindow.IsOpen || __0 == null || RosterBuyoutWindow._chosen == null) return;
        var draft = RosterBuyout.GetStarters(__0).ToArray()
            .Where(player => player is { Retired: false } && player.Contract?.IsContract == true &&
                !ContractEngine.IsOnLoan(player) && !DataOffers.HasAgreedPendingDeal(player))
            .Select(player => new BuyoutCandidate(player.Id, player.TransferCost)).ToArray();
        var recommended = CoreBuyoutSelection.Recommended(draft, CoreBuyoutForecast.Cores(__0));
        if (recommended.Length == 0) return;
        RosterBuyoutWindow._chosen.Clear();
        foreach (var id in recommended) RosterBuyoutWindow._chosen.Add(id);
        RosterBuyoutWindow.Refresh(true);
    }
}

[HarmonyPatch(typeof(RosterBuyoutWindow), nameof(RosterBuyoutWindow.Refresh))]
internal static class CoreBuyoutForecast
{
    private static void Postfix()
    {
        if (RosterBuyoutWindow._seller is not { } seller || RosterBuyoutWindow._chosen is not { } chosen ||
            RosterBuyoutWindow._ruleLine is not { } label) return;
        var cores = Cores(seller);
        if (cores.Count == 0 || chosen.Count < CoreBuyoutSelection.MinimumCore) return;
        var ids = new List<string>(chosen.Count);
        foreach (var id in chosen) ids.Add(id);
        var retained = CoreBuyoutSelection.Retained(ids, cores);
        label.text = retained >= CoreBuyoutSelection.MinimumCore
            ? UiText.T($"В пакете {retained}/5 из одного ядра VRS. Приглашения проверяются отдельно по составу на дату среза.",
                $"This package keeps {retained}/5 of one VRS core. Invitations use the lineup at each cutoff.")
            : UiText.T($"В пакете {retained}/5 из одного ядра VRS. Для переноса рейтинговых результатов нужны трое из одной пятёрки.",
                $"This package keeps {retained}/5 of one VRS core. Three from the same lineup are needed to carry ranking results.");
    }

    internal static IReadOnlyList<IReadOnlyList<string>> Cores(DataTeam seller)
    {
        var ranked = StandingsCore.CoresOf(seller);
        if (ranked == null) return Array.Empty<IReadOnlyList<string>>();
        var count = ranked.Cast<NativeCoreList>().Count;
        var result = new List<IReadOnlyList<string>>(count);
        for (var index = 0; index < count; ++index)
        {
            NativeCore core = ranked[index];
            if (core == null || core.Cast<NativeCorePlayers>().Count != 5) continue;
            var names = new string[5];
            for (var player = 0; player < names.Length; ++player) names[player] = core[player];
            result.Add(names);
        }
        return result;
    }
}

[HarmonyPatch(typeof(OrganizationWindow), nameof(OrganizationWindow.RenewBuyoutButton))]
internal static class CoreBuyoutButtonLabel
{
    private static void Postfix(OrganizationWindow __instance, bool __0)
    {
        if (__0 || __instance._buyoutBtn is not { interactable: true } || __instance._buyoutText == null) return;
        __instance._buyoutText.text = UiText.T("Пакетный выкуп", "Roster buyout");
        __instance.FitBuyoutWidth();
    }
}
