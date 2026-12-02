using DualRoster.ClubManagement;
using DualRoster.Shared;
using HarmonyLib;

namespace DualRoster.AcademyPathway;

internal static class Recruitment
{
    internal static bool Eligible(DataPlayer? player, DataTeam academy) => player != null &&
        PathwayPolicy.CanApply(player.Age, player.Retired, string.IsNullOrEmpty(player.TeamId) && player.Contract?.IsContract != true,
            DataOffers.HasAgreedPendingDeal(player)) && MarketBook.MayJoinAcademy(player, academy) == MarketVerdict.Allowed;

    internal static IReadOnlyList<DataPlayer> Applicants(DataTeam academy, PathwayState state)
    {
        if (!IsOpen(state)) return Array.Empty<DataPlayer>();
        var world = DataPlayers.List;
        var count = world.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
        var trials = state.Trials.Select(x => x.PlayerId).ToHashSet(StringComparer.Ordinal);
        return Enumerable.Range(0, count).Select(i => world[i]).Where(p => Eligible(p, academy) && !trials.Contains(p.Id))
            .OrderByDescending(p => p.Potential).ThenByDescending(p => p.Rating).ThenBy(p => p.Id, StringComparer.Ordinal)
            .Take(12).ToArray();
    }

    internal static string? Open(DataTeam academy)
    {
        var state = PathwayBook.Read(academy);
        if (state == null) return StorageError;
        return PathwayBook.Write(state with { RecruitmentOpenedOn = AcademyOperations.Today }) ? null : StorageError;
    }

    internal static bool IsOpen(PathwayState state) => state.RecruitmentOpenedOn is { } date && date <= AcademyOperations.Today &&
        AcademyOperations.Today < date.Date.AddDays(21);

    internal static string? Invite(DataTeam academy, DataPlayer player)
    {
        var state = PathwayBook.Read(academy);
        if (state == null) return StorageError;
        if (!IsOpen(state) || !Eligible(player, academy))
            return UiText.T("Кандидат недоступен для открытого набора.", "This applicant is unavailable for the open intake.");
        if (state.Trials.Any(x => x.PlayerId == player.Id))
            return UiText.T("Игрок уже на просмотре.", "The player is already on trial.");
        if (state.Trials.Length >= 5)
            return UiText.T("На просмотре уже пять игроков.", "All five trial places are filled.");
        var trials = state.Trials.Append(new AcademyTrial(player.Id, AcademyOperations.Today, player.Rating)).ToArray();
        return PathwayBook.Write(state with { Trials = trials }) ? null : StorageError;
    }

    internal static string? RemoveTrial(DataTeam academy, string playerId)
    {
        var state = PathwayBook.Read(academy);
        if (state == null) return StorageError;
        return PathwayBook.Write(state with { Trials = state.Trials.Where(x => x.PlayerId != playerId).ToArray() }) ? null : StorageError;
    }

    internal static string? OpenContract(DataTeam academy, DataPlayer player, Action closePanel)
    {
        var state = PathwayBook.Read(academy);
        var trial = state?.Trials.FirstOrDefault(x => x.PlayerId == player.Id);
        if (trial?.State(AcademyOperations.Today, Eligible(player, academy)) != TrialState.Ready)
            return UiText.T("Сначала кандидат должен завершить просмотр.", "The applicant must finish the trial first.");
        var popup = PopupCreator.Instance;
        if (popup == null) return UiText.T("Окно контракта сейчас недоступно.", "Contract negotiations are unavailable right now.");
        closePanel();
        AcademyContractDestinationPatch.Requested = player.Id;
        try { popup.ShowOffer(player); }
        finally { AcademyContractDestinationPatch.Requested = null; }
        return null;
    }

    internal static string StorageError => UiText.T("Данные набора недоступны.", "Academy intake data is unavailable.");
}

[HarmonyPatch(typeof(ContractOfferPopup), nameof(ContractOfferPopup.Init))]
internal static class AcademyContractDestinationPatch
{
    [ThreadStatic] internal static string? Requested;

    private static void Postfix(ContractOfferPopup __instance, DataUser __0)
    {
        if (__0 == null || Requested != __0.Id || !__instance._canChooseDestination || __instance._destinationDropdown == null) return;
        if (__instance._destinationDropdown.options.Count > 1) __instance._destinationDropdown.value = 1;
    }
}
