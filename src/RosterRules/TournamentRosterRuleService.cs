using HarmonyLib;
using DualRoster.Shared;
using DualRoster.ClubManagement;

namespace DualRoster.RosterRules;

internal static class TournamentRosterRuleService
{
    internal static bool CanRegister(DataTournament tournament, DataTeam team, out string? reason)
    {
        reason = null;
        if (!IsSupportedEntry(tournament, team)) return true;
        var store = RosterRuleStore.ForCurrentCareer();
        if (store == null) return true;
        if (!store.TryGet(tournament.Id, team.Id, out var record, out var error))
        {
            reason = UiText.T("Не удалось проверить сохранённые правила состава.", "Saved roster rules could not be verified.");
            Plugin.Logger.LogWarning($"Roster rules unavailable: {error}");
            return false;
        }
        if (record == null || record.Locked) return true;
        if (!RosterRulePolicy.CanEditDraft(tournament.State == TournamentState.Registration,
                Rules.Registered(tournament, team), record.Locked))
        {
            reason = UiText.T("Настройка состава доступна только до подачи заявки.", "Roster rules can only be configured before registration.");
            return false;
        }
        if (!ModeMatchesTournament(tournament, record.Mode))
        {
            reason = ModeMismatch(tournament);
            return false;
        }
        if (!HasFiveCurrentPlayers(team))
        {
            reason = UiText.T("Для фиксации заявки нужна активная пятёрка.", "An active five-player lineup is required before locking this entry.");
            return false;
        }
        var currentCore = MainSquadIds(team);
        var failure = RosterRulePolicy.ValidateSubmission(record.Mode, record.InvitedCorePlayerIds,
            currentCore, record.EmergencySubstitutePlayerId);
        if (failure != RosterRuleFailure.None)
        {
            reason = FailureText(failure);
            return false;
        }
        if (record.EmergencySubstitutePlayerId is { } substitute && !IsEligibleSubstitute(team, substitute))
        {
            reason = UiText.T("Выбранный запасной уже недоступен в этой команде.", "The selected substitute is no longer available on this team.");
            return false;
        }
        return true;
    }

    internal static bool SaveDraft(DataTournament tournament, DataTeam team, TournamentRosterMode mode,
        string? emergencySubstitutePlayerId, out string? reason) =>
        SaveDraft(tournament, team, mode, emergencySubstitutePlayerId, false, out reason);

    internal static bool ResetDraftBaseline(DataTournament tournament, DataTeam team,
        TournamentRosterMode mode, string? emergencySubstitutePlayerId, out string? reason) =>
        SaveDraft(tournament, team, mode, emergencySubstitutePlayerId, true, out reason);

    private static bool SaveDraft(DataTournament tournament, DataTeam team, TournamentRosterMode mode,
        string? emergencySubstitutePlayerId, bool resetBaseline, out string? reason)
    {
        reason = null;
        if (!IsSupportedEntry(tournament, team)) return true;
        if (!RosterRulePolicy.CanEditDraft(tournament.State == TournamentState.Registration,
                Rules.Registered(tournament, team), false))
        {
            reason = UiText.T("Состав заявки нельзя менять после регистрации или закрытия окна.", "An entry cannot be changed after registration or when the window is closed.");
            return false;
        }
        var store = RosterRuleStore.ForCurrentCareer();
        if (store == null)
        {
            reason = UiText.T("Не удалось определить текущую карьеру.", "The current career could not be identified.");
            return false;
        }
        if (!store.TryGet(tournament.Id, team.Id, out var existing, out var readError))
        {
            reason = UiText.T("Сохранённый снимок нельзя прочитать; изменения не сохранены.", "The saved core could not be read, so changes were not saved.");
            Plugin.Logger.LogWarning($"Roster rule read failed: {readError}");
            return false;
        }
        if (existing?.Locked == true)
        {
            reason = UiText.T("После подачи заявки базовый состав заблокирован.", "The baseline is locked after registration.");
            return false;
        }
        if (mode == TournamentRosterMode.Disabled)
        {
            if (!store.TryRemove(tournament.Id, team.Id, out var removeError))
            {
                reason = UiText.T("Не удалось удалить черновик правил.", "The roster-rule draft could not be removed.");
                if (removeError != null) Plugin.Logger.LogWarning($"Roster rules remove failed: {removeError}");
                return false;
            }
            return true;
        }
        if (!ModeMatchesTournament(tournament, mode))
        {
            reason = ModeMismatch(tournament);
            return false;
        }
        if (!HasFiveCurrentPlayers(team))
        {
            reason = UiText.T("Сначала собери активную пятёрку.", "Set an active five-player lineup first.");
            return false;
        }
        if (emergencySubstitutePlayerId != null && !IsEligibleSubstitute(team, emergencySubstitutePlayerId))
        {
            reason = UiText.T("Запасной должен быть активным игроком этой команды вне основной пятёрки.", "The substitute must be an active member of this team outside the starting five.");
            return false;
        }
        var invitedCore = MainSquadIds(team);
        if (!resetBaseline && existing is { Locked: false } && existing.Mode != TournamentRosterMode.Disabled)
            invitedCore = existing.InvitedCorePlayerIds.ToArray();
        var policyFailure = RosterRulePolicy.ValidateSubmission(mode, invitedCore, MainSquadIds(team),
            emergencySubstitutePlayerId);
        if (policyFailure != RosterRuleFailure.None)
        {
            reason = FailureText(policyFailure);
            return false;
        }
        var draft = new RosterRuleRecord
        {
            TournamentId = tournament.Id,
            TeamId = team.Id,
            Mode = mode,
            InvitedCorePlayerIds = invitedCore,
            EmergencySubstitutePlayerId = emergencySubstitutePlayerId,
            Locked = false
        };
        if (!store.TrySave(draft, out var error))
        {
            reason = UiText.T("Не удалось сохранить правила состава.", "Roster rules could not be saved.");
            Plugin.Logger.LogWarning($"Roster rules save failed: {error}");
            return false;
        }
        return true;
    }

    internal static RosterRuleRecord? GetSubmission(DataTournament tournament, DataTeam team)
    {
        if (!IsSupportedEntry(tournament, team)) return null;
        var store = RosterRuleStore.ForCurrentCareer();
        if (store == null) return null;
        if (!store.TryGet(tournament.Id, team.Id, out var record, out var error))
        {
            if (error != null) Plugin.Logger.LogWarning($"Roster rules unavailable: {error}");
            return null;
        }
        return record;
    }

    internal static bool CanFieldMatch(DataTournament tournament, DataTeam team,
        IReadOnlyCollection<string> matchLineup, out string? reason)
    {
        reason = null;
        if (!IsSupportedEntry(tournament, team)) return true;
        var store = RosterRuleStore.ForCurrentCareer();
        if (store == null) return true;
        if (!store.TryGet(tournament.Id, team.Id, out var record, out var error))
        {
            reason = UiText.T("Не удалось проверить зафиксированную заявку.", "The locked event roster could not be verified.");
            Plugin.Logger.LogWarning($"Roster rules unavailable during match validation: {error}");
            return false;
        }
        if (record is not { Locked: true }) return true;
        if (matchLineup.Any(id => !IsCurrentTeamPlayer(team, id)))
        {
            reason = UiText.T("В пятёрке есть игрок, которого нельзя выставить за эту команду.", "The lineup contains a player who cannot play for this team.");
            return false;
        }

        var preservesRegion = false;
        if (record.EmergencySubstitutePlayerId is { } substitute &&
            matchLineup.Contains(substitute, StringComparer.Ordinal))
        {
            var missingCore = record.RegisteredCorePlayerIds.Where(id => !matchLineup.Contains(id, StringComparer.Ordinal)).ToArray();
            var replaced = missingCore.Length == 1 ? missingCore[0] : null;
            preservesRegion = replaced != null && MajorSubstitutePreservesRegion(record.RegisteredCorePlayerIds, replaced, substitute);
            if (!IsCurrentTeamPlayer(team, substitute)) preservesRegion = false;
        }

        var failure = RosterRulePolicy.ValidateMatchLineup(record.Mode, record.InvitedCorePlayerIds,
            record.RegisteredCorePlayerIds, record.EmergencySubstitutePlayerId, matchLineup, preservesRegion);
        if (failure == RosterRuleFailure.None) return true;
        reason = FailureText(failure);
        return false;
    }

    internal static bool CanFieldCurrentLineup(DataTournament tournament, DataTeam team, out string? reason) =>
        CanFieldMatch(tournament, team, MainSquadIds(team), out reason);

    internal static bool TryBuildLockedAiLineup(DataTournament tournament, DataTeam team,
        out string[] lineup, out bool willForfeit, out string? reason)
    {
        lineup = Array.Empty<string>();
        willForfeit = false;
        reason = null;
        var record = GetSubmission(tournament, team);
        if (record is not { Locked: true }) return false;
        var submissionFailure = RosterRulePolicy.ValidateSubmission(record.Mode, record.InvitedCorePlayerIds,
            record.RegisteredCorePlayerIds, record.EmergencySubstitutePlayerId);
        if (submissionFailure != RosterRuleFailure.None)
        {
            reason = FailureText(submissionFailure);
            willForfeit = true;
            return true;
        }

        var availableCore = record.RegisteredCorePlayerIds.Where(id => IsCurrentTeamPlayer(team, id)).ToArray();
        if (availableCore.Length == RosterRulePolicy.CoreSize)
        {
            lineup = record.RegisteredCorePlayerIds.ToArray();
            return true;
        }

        if (availableCore.Length == RosterRulePolicy.CoreSize - 1 &&
            record.EmergencySubstitutePlayerId is { } substitute && IsCurrentTeamPlayer(team, substitute))
        {
            var replaced = record.RegisteredCorePlayerIds.Single(id => !availableCore.Contains(id, StringComparer.Ordinal));
            var proposed = availableCore.Append(substitute).ToArray();
            if (CanFieldMatch(tournament, team, proposed, out var substitutionReason))
            {
                lineup = proposed;
                return true;
            }
            reason = substitutionReason;
        }

        // A short temporary lineup lets the native simulator resolve its normal forfeit path.
        // The user-owned team is restored as soon as the synchronous simulation returns.
        lineup = availableCore;
        willForfeit = true;
        reason ??= UiText.T("Не хватает игроков зафиксированной заявки; матч завершится штатным техническим поражением.",
            "The locked entry cannot field five; the native engine will resolve its normal forfeit.");
        return true;
    }

    internal static bool AnyCommittedEventBlocks(DataTeam team, string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return false;
        var store = RosterRuleStore.ForCurrentCareer();
        if (store == null) return false;
        if (!store.TryGetAll(out var records, out var error))
        {
            if (error != null) Plugin.Logger.LogWarning($"Roster rules unavailable while checking transfer: {error}");
            return true;
        }
        return records.Any(record => record.Locked && record.TeamId == team.Id &&
            DataTournaments.Get(record.TournamentId) is { State: not TournamentState.Finished } &&
            (record.Mode switch
            {
                TournamentRosterMode.MajorInvitedCore => record.RegisteredCorePlayerIds.Contains(playerId, StringComparer.Ordinal),
                TournamentRosterMode.DirectVrsSimulation => record.RegisteredCorePlayerIds.Contains(playerId, StringComparer.Ordinal) &&
                    record.RegisteredCorePlayerIds.Intersect(record.InvitedCorePlayerIds, StringComparer.Ordinal)
                        .Count(id => id != playerId) < RosterRulePolicy.DirectInviteMinimumCore,
                _ => false
            }));
    }

    internal static string? TransferImpact(DataTeam team, string playerId)
    {
        if (string.IsNullOrWhiteSpace(playerId)) return null;
        var store = RosterRuleStore.ForCurrentCareer();
        if (store == null) return null;
        if (!store.TryGetAll(out var records, out var error))
        {
            if (error != null) Plugin.Logger.LogWarning($"Roster rules unavailable while showing transfer impact: {error}");
            return UiText.T("Нельзя проверить влияние перехода на заявки турниров.", "Tournament roster impact could not be verified.");
        }
        foreach (var record in records)
        {
            if (record.TeamId != team.Id || DataTournaments.Get(record.TournamentId) is not { } tournament ||
                tournament.State == TournamentState.Finished) continue;

            var isSubstitute = record.EmergencySubstitutePlayerId == playerId;
            var isCore = record.Locked
                ? record.RegisteredCorePlayerIds.Contains(playerId, StringComparer.Ordinal)
                : record.InvitedCorePlayerIds.Contains(playerId, StringComparer.Ordinal);
            if (isSubstitute)
                return UiText.T($"Переход лишит «{tournament.Name}» заранее заявленного запасного.",
                    $"A transfer would remove the named substitute for {tournament.Name}.");

            if (!isCore) continue;
            if (record.Mode == TournamentRosterMode.MajorInvitedCore)
                return UiText.T($"Переход изменит исходную пятёрку заявки Major «{tournament.Name}».",
                    $"A transfer would change the original five registered for Major {tournament.Name}.");

            var submittedCore = record.Locked ? record.RegisteredCorePlayerIds : MainSquadIds(team);
            var retainedAfterTransfer = submittedCore.Intersect(record.InvitedCorePlayerIds, StringComparer.Ordinal)
                .Count(id => id != playerId);
            if (retainedAfterTransfer < RosterRulePolicy.DirectInviteMinimumCore)
                return UiText.T($"После перехода в заявке «{tournament.Name}» останется {retainedAfterTransfer}/5 игроков ядра; нужно минимум 3.",
                    $"The transfer would leave {retainedAfterTransfer}/5 invited-core players for {tournament.Name}; at least 3 are required.");
        }
        return null;
    }

    internal static TemporarySquadScope<Il2CppSystem.Collections.Generic.List<string>>? BeginAiSimulationScope(
        DataMatch match, DataTeam team, IReadOnlyCollection<string> matchLineup)
    {
        if (MatchesEngine.IsOurMatch(match) || match.Team1Id != team.Id && match.Team2Id != team.Id ||
            team.IsAcademy && DataTournaments.Get(match.TournamentId) is { } eventData && AcademyEntries.IsSupported(eventData)) return null;
        var selected = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var id in matchLineup) selected.Add(id);
        var originalMain = team.MainSquad;
        var originalFull = team.FullSquad;
        return new TemporarySquadScope<Il2CppSystem.Collections.Generic.List<string>>(
            originalMain, originalFull, selected, value => team.MainSquad = value, value => team.FullSquad = value);
    }

    internal static void CaptureAfterRegistration(DataTournament tournament, DataTeam team)
    {
        if (!IsSupportedEntry(tournament, team) || tournament.State != TournamentState.Registration || !Rules.Registered(tournament, team)) return;
        var store = RosterRuleStore.ForCurrentCareer();
        if (store == null) return;
        if (!store.TryGet(tournament.Id, team.Id, out var draft, out var error))
        {
            if (error != null) Plugin.Logger.LogWarning($"Roster rules could not be committed: {error}");
            return;
        }
        if (draft == null || draft.Locked) return;
        var core = MainSquadIds(team);
        var failure = RosterRulePolicy.ValidateSubmission(draft.Mode, draft.InvitedCorePlayerIds,
            core, draft.EmergencySubstitutePlayerId);
        if (failure != RosterRuleFailure.None || !HasFiveCurrentPlayers(team) ||
            draft.EmergencySubstitutePlayerId is { } sub && !IsEligibleSubstitute(team, sub))
        {
            Plugin.Logger.LogWarning($"Tournament {tournament.Id} registered without a lock snapshot because the selected lineup changed.");
            return;
        }
        var committed = draft.Copy();
        committed.RegisteredCorePlayerIds = core.ToArray();
        committed.Locked = true;
        if (!store.TrySave(committed, out error))
            Plugin.Logger.LogError($"Tournament {tournament.Id} registered, but its roster lock could not be saved: {error}");
        else
            Plugin.Logger.LogInfo($"Tournament roster locked: {tournament.Name}; team={team.Name}; mode={committed.Mode}.");
    }

    internal static void AfterUnregister(DataTournament tournament, DataTeam team)
    {
        if (tournament.State != TournamentState.Registration || Rules.Registered(tournament, team)) return;
        var store = RosterRuleStore.ForCurrentCareer();
        if (store != null && !store.TryRemove(tournament.Id, team.Id, out var error) && error != null)
            Plugin.Logger.LogWarning($"Unregistered roster draft could not be removed: {error}");
    }

    private static bool IsSupportedEntry(DataTournament tournament, DataTeam? team) =>
        team != null && Rules.IsPlayerTeam(team) && !(team.IsAcademy && AcademyEntries.IsSupported(tournament));

    private static bool ModeMatchesTournament(DataTournament tournament, TournamentRosterMode mode) =>
        tournament.Tier == TournamentType.Major
            ? mode == TournamentRosterMode.MajorInvitedCore
            : mode == TournamentRosterMode.DirectVrsSimulation;

    private static string ModeMismatch(DataTournament tournament) => tournament.Tier == TournamentType.Major
        ? UiText.T("Для Major доступен только режим фиксированной исходной пятёрки.", "Major events use the original-five roster mode.")
        : UiText.T("Режим симуляции VRS доступен только для турниров вне Major.", "The simulated VRS mode is only available outside Majors.");

    private static bool HasFiveCurrentPlayers(DataTeam team)
    {
        var ids = MainSquadIds(team);
        return ids.Length == RosterRulePolicy.CoreSize && ids.Distinct(StringComparer.Ordinal).Count() == RosterRulePolicy.CoreSize &&
            ids.All(id => DataPlayers.Get(id)?.TeamId == team.Id && DataPlayers.Get(id)?.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active);
    }

    private static bool IsEligibleSubstitute(DataTeam team, string playerId)
    {
        if (!IsCurrentTeamPlayer(team, playerId)) return false;
        var inMain = MainSquadIds(team).Contains(playerId, StringComparer.Ordinal);
        if (inMain) return false;
        return true;
    }

    private static bool IsCurrentTeamPlayer(DataTeam team, string playerId)
    {
        if (DataPlayers.Get(playerId) is not { } player || player.TeamId != team.Id ||
            player.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Active) return false;
        if (team.FullSquad == null) return false;
        for (var i = 0; i < team.FullSquad.Count; i++) if (team.FullSquad[i] == playerId) return true;
        return false;
    }

    internal static string[] MainSquadIds(DataTeam team)
    {
        var squad = team.MainSquad;
        if (squad == null) return Array.Empty<string>();
        var ids = new string[squad.Count];
        for (var i = 0; i < squad.Count; i++) ids[i] = squad[i];
        return ids;
    }

    internal static string[] SubstituteIds(DataTeam team)
    {
        var full = team.FullSquad;
        if (full == null) return Array.Empty<string>();
        var main = new HashSet<string>(MainSquadIds(team), StringComparer.Ordinal);
        var output = new List<string>();
        for (var i = 0; i < full.Count; i++)
        {
            var id = full[i];
            if (main.Contains(id) || !IsEligibleSubstitute(team, id)) continue;
            output.Add(id);
        }
        return output.ToArray();
    }

    internal static string PlayerName(string id) =>
        Identity.IdentityAliasRuntime.PlayerNick(DataPlayers.Get(id)) is { Length: > 0 } nick ? nick : id;

    internal static bool MajorSubstitutePreservesRegion(IReadOnlyList<string> coreIds, string replacedCoreId, string substituteId)
    {
        var index = -1;
        for (var i = 0; i < coreIds.Count; i++)
            if (coreIds[i] == replacedCoreId) { index = i; break; }
        if (index < 0) return false;

        var replacedCountry = DataPlayers.Get(replacedCoreId)?.Country ?? "";
        var substituteCountry = DataPlayers.Get(substituteId)?.Country ?? "";
        var coreRegions = coreIds.Select(RegionForPlayer).ToArray();
        return RosterRulePolicy.IsValidSubstitute(TournamentRosterMode.MajorInvitedCore, substituteId,
            coreRegions, index, RegionForPlayer(substituteId),
            !string.IsNullOrWhiteSpace(replacedCountry) && string.Equals(replacedCountry,
                substituteCountry, StringComparison.OrdinalIgnoreCase));
    }

    private static MajorVrsRegion RegionForPlayer(string playerId)
    {
        var country = DataPlayers.Get(playerId)?.Country;
        if (string.IsNullOrWhiteSpace(country)) return MajorVrsRegion.Unknown;
        return LanguageRegionMap.GetRegion(country) switch
        {
            LanguageRegionMap.LanguageRegion.CIS or LanguageRegionMap.LanguageRegion.UA or
            LanguageRegionMap.LanguageRegion.EU_SLAV or LanguageRegionMap.LanguageRegion.EU_SCAN or
            LanguageRegionMap.LanguageRegion.EU_FIN or LanguageRegionMap.LanguageRegion.EU_GERM or
            LanguageRegionMap.LanguageRegion.EU_IBER or LanguageRegionMap.LanguageRegion.EU_FRAN or
            LanguageRegionMap.LanguageRegion.EU_BRIT or LanguageRegionMap.LanguageRegion.EU_EAST or
            LanguageRegionMap.LanguageRegion.EU_ITAL => MajorVrsRegion.Europe,
            LanguageRegionMap.LanguageRegion.NA or LanguageRegionMap.LanguageRegion.BR or
            LanguageRegionMap.LanguageRegion.SA => MajorVrsRegion.Americas,
            LanguageRegionMap.LanguageRegion.CN or LanguageRegionMap.LanguageRegion.ASIA or
            LanguageRegionMap.LanguageRegion.OCE or LanguageRegionMap.LanguageRegion.MN => MajorVrsRegion.Asia,
            _ => MajorVrsRegion.Unknown
        };
    }

    internal static string FailureText(RosterRuleFailure failure) => failure switch
    {
        RosterRuleFailure.InvalidCore => UiText.T("Состав должен содержать пять разных игроков.", "The lineup must contain five distinct players."),
        RosterRuleFailure.DirectInviteCoreNotRetained or RosterRuleFailure.CoreOfThreeNotFielded =>
            UiText.T("В каждом матче должны играть минимум три игрока приглашённого ядра.", "At least three invited-core players must play in every match."),
        RosterRuleFailure.MajorCoreChanged => UiText.T("Заявка Major должна сохранить исходную пятёрку.", "A Major entry must keep the original five players."),
        RosterRuleFailure.SubstituteMustBeOutsideCore => UiText.T("Запасной должен быть игроком вне основной пятёрки.", "The substitute must be outside the starting five."),
        RosterRuleFailure.InvalidMatchLineup => UiText.T("На матч нужно выставить ровно пять разных игроков.", "A match lineup must contain exactly five distinct players."),
        RosterRuleFailure.UnregisteredMatchPlayer => UiText.T("В состав попал незаявленный игрок.", "The lineup contains a player who was not registered."),
        RosterRuleFailure.MoreThanOneSubstitution => UiText.T("Разрешена только одна именная экстренная замена.", "Only one named emergency replacement is allowed."),
        RosterRuleFailure.EmergencySubstituteNotNamed => UiText.T("Замена должна использовать заранее указанного запасного.", "A replacement must use the substitute named before registration."),
        RosterRuleFailure.MajorSubstituteRegionChanged => UiText.T("Запасной для Major меняет региональное большинство; для неизвестной группы нужна та же страна.", "The Major substitute changes regional assignment; unmapped groups require the same country."),
        _ => UiText.T("Правила состава турнира нарушены.", "Tournament roster rules are not satisfied.")
    };
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.RegisterPlayer))]
internal static class TournamentRosterCommitPatch
{
    private static void Postfix(DataTournament __0, DataTeam __1) =>
        TournamentRosterRuleService.CaptureAfterRegistration(__0, __1);
}

[HarmonyPatch(typeof(TournamentEngine), nameof(TournamentEngine.UnregisterPlayer))]
internal static class TournamentRosterUnregisterPatch
{
    private static void Postfix(DataTournament __0, DataTeam __1) =>
        TournamentRosterRuleService.AfterUnregister(__0, __1);
}

[HarmonyPatch(typeof(MatchWatch), nameof(MatchWatch.Start))]
internal static class TournamentRosterMatchStartPatch
{
    private static bool Prefix(DataMatch __0)
    {
        if (__0 == null || DataTournaments.Get(__0.TournamentId) is not { } tournament ||
            GlobalValues.DataTeam is not { } main) return true;

        var team = __0.Team1Id == main.Id ? main : __0.Team2Id == main.Id ? main : null;
        var academy = main.GetAcademyTeam();
        if (team == null && academy != null)
            team = __0.Team1Id == academy.Id || __0.Team2Id == academy.Id ? academy : null;
        if (team == null || TournamentRosterRuleService.GetSubmission(tournament, team) is not { Locked: true }) return true;
        if (TournamentRosterRuleService.CanFieldCurrentLineup(tournament, team, out var reason)) return true;

        var title = UiText.T("Состав турнира не соответствует заявке", "Tournament lineup does not match the entry");
        var detail = reason ?? UiText.T("Проверь зафиксированную пятёрку и именного запасного.", "Check the locked five and named substitute.");
        try { PopupCreator.Instance?.ShowNotification(title, detail); }
        catch (Exception e) { Plugin.Logger.LogWarning($"Tournament lineup warning could not be displayed: {e.Message}"); }
        Plugin.Logger.LogWarning($"Watched match blocked by roster rules: tournament={tournament.Name}; team={team.Name}; reason={detail}");
        return false;
    }
}
