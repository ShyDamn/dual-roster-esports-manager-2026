using HarmonyLib;

namespace DualRoster.CareerPeople;

internal static class VacationReturns
{
    internal sealed record Departure(DataTeam Team, string PlayerId, string[] Before);
    internal sealed record Recovery(DataTeam Team, string PlayerId, long StartedAt, bool Completed);

    internal static Departure? BeforeDeparture(PhysicalStatus status)
    {
        if (status.CurrentStatus == PhysicalStatusType.Vacation || !TryGetRoster(status, out var player, out var team))
            return null;
        var before = StartingFive(team);
        return before.Contains(player.Id, StringComparer.Ordinal) ? new Departure(team, player.Id, before) : null;
    }

    internal static void AfterDeparture(PhysicalStatus status, Departure departure)
    {
        var current = StartingFive(departure.Team);
        var withoutStarter = departure.Before.Where(id => id != departure.PlayerId);
        if (status.CurrentStatus != PhysicalStatusType.Vacation || status.Current is not { } history ||
            !current.SequenceEqual(withoutStarter, StringComparer.Ordinal) || CareerPath() is not { } path)
            return;

        var plans = VacationLineupFile.Load(path);
        plans.TryGetValue(departure.Team.Id, out var existing);
        var reserve = FindHealthyReserve(departure.Team, departure.PlayerId);
        var plan = VacationLineup.Start(existing, departure.Before, departure.PlayerId, history.Date.Ticks, reserve);
        if (plan == null) return;
        plans[departure.Team.Id] = plan;
        VacationLineupFile.Save(path, plans);
        UpdateStartingFive(departure.Team, current, plan.Order());
    }

    internal static Recovery? BeforeRecovery(PhysicalStatus status, PhysicalStatusType next,
        PhysicalStatusChangeReason reason)
    {
        if (next == PhysicalStatusType.Vacation || status.CurrentStatus != PhysicalStatusType.Vacation ||
            !TryGetRoster(status, out var player, out var team) || status.Current is not { } history)
            return null;

        var finished = next == PhysicalStatusType.Active && reason == PhysicalStatusChangeReason.VacationEnd &&
            status.CheckChangeStatus();
        return new Recovery(team, player.Id, history.Date.Ticks, finished);
    }

    internal static void AfterRecovery(PhysicalStatus status, Recovery recovery) =>
        End(recovery.Team, recovery.PlayerId, recovery.StartedAt,
            recovery.Completed && status.CurrentStatus == PhysicalStatusType.Active);

    internal static void CancelDepartedPlayer(DataTeam team, DataUser user)
    {
        if (user == null || !Rules.IsPlayerTeam(team) || team.FullSquad?.Contains(user.Id) != false ||
            CareerPath() is not { } path)
            return;
        var plans = VacationLineupFile.Load(path);
        if (!plans.TryGetValue(team.Id, out var plan)) return;
        var away = plan.Away.FirstOrDefault(entry => entry.Starter == user.Id);
        if (!string.IsNullOrEmpty(away.Starter)) End(team, user.Id, away.StartedAt, false);
    }

    private static void End(DataTeam team, string playerId, long startedAt, bool allowReturn)
    {
        if (CareerPath() is not { } path) return;
        var plans = VacationLineupFile.Load(path);
        if (!plans.TryGetValue(team.Id, out var plan) || !plan.Away.Any(seat => seat.Starter == playerId && seat.StartedAt == startedAt))
            return;

        var current = StartingFive(team);
        var next = plan.End(current, playerId, startedAt,
            allowReturn && MayPlay(team, DataPlayers.Get(playerId)));
        if (next is { Away.Length: > 0 }) plans[team.Id] = next;
        else plans.Remove(team.Id);
        if (next != null) UpdateStartingFive(team, current, next.Order());
        VacationLineupFile.Save(path, plans);
    }

    private static string? FindHealthyReserve(DataTeam team, string away)
    {
        if (team.FullSquad == null || team.MainSquad == null || team.FullSquad.Count <= team.MainSquad.Count + 1)
            return null;
        var selected = team.NextBenchManForTheFive(away);
        return !string.IsNullOrEmpty(selected) && !team.MainSquad.Contains(selected) &&
            MayPlay(team, DataPlayers.Get(selected)) ? selected : null;
    }

    private static bool MayPlay(DataTeam team, DataPlayer? player) =>
        player is { Retired: false } && player.TeamId == team.Id && team.FullSquad?.Contains(player.Id) == true &&
        player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active;

    private static bool TryGetRoster(PhysicalStatus status, out DataPlayer player, out DataTeam team)
    {
        player = status._user?.TryCast<DataPlayer>()!;
        team = player != null && !string.IsNullOrEmpty(player.TeamId) ? DataTeams.Get(player.TeamId) : null!;
        return player is { Retired: false } && team is { IsDisbanded: false } &&
            Rules.IsPlayerTeam(team) && team.FullSquad?.Contains(player.Id) == true;
    }

    private static string[] StartingFive(DataTeam team) => RosterRules.TournamentRosterRuleService.MainSquadIds(team);

    private static void UpdateStartingFive(DataTeam team, string[] current, string[] target)
    {
        if (current.SequenceEqual(target, StringComparer.Ordinal)) return;
        var lineup = team.MainSquad;
        lineup.Clear();
        foreach (var id in target) lineup.Add(id);
        foreach (var removed in current.Except(target, StringComparer.Ordinal))
            DataPlayers.Get(removed)?.SetIGL(false);
        team.NormalizeIGL(true);
        team.SyncBenchedDates();
        team.RaiseMainSquadChanged();
    }

    private static string? CareerPath()
    {
        var slot = SlotController.CurrentSlot;
        if (string.IsNullOrEmpty(slot) || slot.Any(character => character is < '0' or > '9')) return null;
        return Path.Combine(MessagePackStorage.PATH, slot, "DualRoster", $"vacation-lineups-{GlobalValues.WorldSeed}.json");
    }

    internal static void HandleError(Exception error) =>
        Plugin.Logger.LogWarning($"Could not preserve the starting five around player leave: {error.Message}");
}

[HarmonyPatch(typeof(PhysicalStatus), nameof(PhysicalStatus.SetVacation))]
internal static class VacationLineupDeparturePatch
{
    private static void Prefix(PhysicalStatus __instance, out VacationReturns.Departure? __state)
    {
        __state = null;
        try { __state = VacationReturns.BeforeDeparture(__instance); }
        catch (Exception error) { VacationReturns.HandleError(error); }
    }

    private static void Postfix(PhysicalStatus __instance, VacationReturns.Departure? __state)
    {
        if (__state == null) return;
        try { VacationReturns.AfterDeparture(__instance, __state); }
        catch (Exception error) { VacationReturns.HandleError(error); }
    }
}

[HarmonyPatch(typeof(PhysicalStatus), nameof(PhysicalStatus.SetStatus))]
internal static class VacationLineupRecoveryPatch
{
    private static void Prefix(PhysicalStatus __instance, PhysicalStatusType status, PhysicalStatusChangeReason reason,
        out VacationReturns.Recovery? __state)
    {
        __state = null;
        try { __state = VacationReturns.BeforeRecovery(__instance, status, reason); }
        catch (Exception error) { VacationReturns.HandleError(error); }
    }

    private static void Postfix(PhysicalStatus __instance, VacationReturns.Recovery? __state)
    {
        if (__state == null) return;
        try { VacationReturns.AfterRecovery(__instance, __state); }
        catch (Exception error) { VacationReturns.HandleError(error); }
    }
}

[HarmonyPatch(typeof(DataTeam), nameof(DataTeam.RemoveUser))]
internal static class VacationLineupTransferPatch
{
    private static void Postfix(DataTeam __instance, DataUser user)
    {
        try { VacationReturns.CancelDepartedPlayer(__instance, user); }
        catch (Exception error) { VacationReturns.HandleError(error); }
    }
}
