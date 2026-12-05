using DualRoster.Shared;
using HarmonyLib;
using TMPro;
using UnityEngine;
using NativeMatches = Il2CppSystem.Collections.Generic.List<DataMatch>;
using NativeIds = Il2CppSystem.Collections.Generic.List<string>;

namespace DualRoster.RosterRules;

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.RegisterPlayer))]
internal static class AutomaticTournamentEntryPatch
{
    private static bool Prefix(DataTournament __0, DataTeam __1) =>
        !Rules.IsPlayerTeam(__1) || AutomaticTournamentRosters.InvitationRestriction(__0, __1) == null;

    private static void Postfix(DataTournament __0, DataTeam __1) => AutomaticTournamentRosters.RecordEntry(__0, __1);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.UnregisterPlayer))]
internal static class AutomaticTournamentWithdrawalPatch
{
    private static void Postfix(DataTournament __0, DataTeam __1)
    {
        if (__0.State != TournamentState.Registration || !Rules.IsPlayerTeam(__1) || Rules.Registered(__0, __1) ||
            RosterRuleStore.ForCurrentCareer() is not { } store || !store.TryGet(__0.Id, __1.Id, out var entry, out _) ||
            entry is not { Automatic: true }) return;
        if (!store.TryRemove(__0.Id, __1.Id, out var error))
            Plugin.Logger.LogWarning($"Tournament roster could not be removed after withdrawal: {error}");
    }
}

[HarmonyPatch(typeof(EmailView), nameof(EmailView.SetupBody), new[] { typeof(DataEmail) })]
internal static class NativeTransferRosterNotice
{
    private static void Postfix(EmailView __instance, DataEmail __0)
    {
        if (__0 is not { IsIncoming: true, IsActive: true } || __0.Content?.TryCast<TransferOfferContent>()?.ContractData is not { } offer ||
            string.IsNullOrEmpty(offer.TeamOutput) || DataTeams.Get(offer.TeamOutput) is not { } seller ||
            AutomaticTournamentRosters.OutgoingImpact(seller, offer.UserId) is not { } notice ||
            __instance._bodyAfterContent is not { } body) return;
        var intro = __0.BodyAfterContent;
        var text = string.IsNullOrWhiteSpace(intro) ? notice : intro + "\n\n" + notice;
        body.gameObject.SetActive(true);
        body.text = IdentityMessaging.IdentityMessageDisplay.RestoreVisibleNames(text);
    }
}

[HarmonyPatch(typeof(SquadList), nameof(SquadList.Init))]
internal static class NativeSquadReserveLabels
{
    private const string Name = "DualRosterTournamentReserve";

    private static void Postfix(SquadList __instance, bool __1)
    {
        var cards = __instance._views;
        if (cards == null) return;
        var teams = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            var label = card.transform.Find(Name);
            string? tournamentName = null;
            if (__1 && card._player is { TeamId.Length: > 0 } player)
            {
                if (!teams.TryGetValue(player.TeamId, out var reserves))
                    teams[player.TeamId] = reserves = AutomaticTournamentRosters.NamedReserves(DataTeams.Get(player.TeamId));
                reserves.TryGetValue(player.Id, out tournamentName);
            }
            if (tournamentName == null)
            {
                if (label != null) label.gameObject.SetActive(false);
                continue;
            }
            if (label == null) label = CreateLabel(card);
            if (label == null) continue;
            label.gameObject.SetActive(true);
            label.GetComponent<TMP_Text>().text = UiText.T($"Запасной · {tournamentName}", $"Substitute · {tournamentName}");
        }
    }

    private static Transform? CreateLabel(PlayerSquadCard card)
    {
        if (card._nick?.font is not { } font) return null;
        var text = NativeUi.Label(card.transform, "", font, size: 13, height: 23);
        text.name = Name;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(1, .8f, .45f);
        var rect = text.rectTransform;
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = rect.pivot = new Vector2(1, 1);
        rect.offsetMin = new Vector2(5, -24);
        rect.offsetMax = new Vector2(-5, 0);
        return text.transform;
    }
}

internal sealed class DeclaredMatchRosters : IDisposable
{
    private readonly TemporarySquadScope<NativeIds>? _first;
    private readonly TemporarySquadScope<NativeIds>? _second;

    private DeclaredMatchRosters(DataMatch match, RosterRuleRecord? first, RosterRuleRecord? second)
    {
        try
        {
            if (first != null) _first = AutomaticTournamentRosters.UseDeclaredPlayers(match.Team1, first);
            if (second != null) _second = AutomaticTournamentRosters.UseDeclaredPlayers(match.Team2, second);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal static DeclaredMatchRosters? Begin(DataMatch? match)
    {
        if (match is not { IsMatchOver: false }) return null;
        var first = AutomaticTournamentRosters.LockedFor(match, match.Team1);
        var second = AutomaticTournamentRosters.LockedFor(match, match.Team2);
        return first != null || second != null ? new DeclaredMatchRosters(match, first, second) : null;
    }

    internal static bool Applies(DataMatch match) => !match.IsMatchOver &&
        (AutomaticTournamentRosters.LockedFor(match, match.Team1) != null || AutomaticTournamentRosters.LockedFor(match, match.Team2) != null);

    public void Dispose()
    {
        try { _second?.Dispose(); }
        finally { _first?.Dispose(); }
    }
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ProcessAIMatches))]
internal static class AutomaticTournamentAiBatch
{
    private static void Prefix(MatchesEngine __instance, NativeMatches __0)
    {
        if (__0 == null) return;
        for (var i = 0; i < __0.Count; i++)
        {
            var match = __0[i];
            if (match != null && !MatchesEngine.IsOurMatch(match) && DeclaredMatchRosters.Applies(match))
                __instance.ProccesAIMatch(match, true);
        }
    }
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ProccesAIMatch))]
internal static class AutomaticTournamentAiMatch
{
    private static void Prefix(DataMatch __0, out DeclaredMatchRosters? __state) => __state = DeclaredMatchRosters.Begin(__0);
    private static void Finalizer(DeclaredMatchRosters? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(MatchWatch), nameof(MatchWatch.Start))]
internal static class AutomaticTournamentWatchedMatch
{
    private static void Prefix(DataMatch __0, out DeclaredMatchRosters? __state) => __state = DeclaredMatchRosters.Begin(__0);
    private static void Finalizer(DeclaredMatchRosters? __state) => __state?.Dispose();
}

[HarmonyPatch(typeof(MatchesEngine), nameof(MatchesEngine.ResolveSeries))]
internal static class AutomaticTournamentSeries
{
    private static void Prefix(DataMatch __0, out DeclaredMatchRosters? __state) => __state = DeclaredMatchRosters.Begin(__0);
    private static void Finalizer(DeclaredMatchRosters? __state) => __state?.Dispose();
}
