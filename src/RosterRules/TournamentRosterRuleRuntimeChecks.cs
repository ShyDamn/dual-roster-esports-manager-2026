#if DUALROSTER_TESTING
namespace DualRoster.RosterRules;

internal static class TournamentRosterRuleRuntimeChecks
{
    internal static void Run()
    {
        if (!Plugin.TestMode || !File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")))
            throw new InvalidOperationException("Roster-rule checks require a marked isolated test save.");

        var team = GlobalValues.DataTeam ?? throw new InvalidOperationException("The test save has no player team.");
        var core = TournamentRosterRuleService.MainSquadIds(team);
        if (core.Length != RosterRulePolicy.CoreSize || team.MainSquad == null || team.FullSquad == null)
            throw new InvalidOperationException("The test save needs a complete main and full squad.");

        var sub = TournamentRosterRuleService.SubstituteIds(team).FirstOrDefault();
        var directId = "dr-roster-direct-" + Guid.NewGuid().ToString("N");
        var majorId = "dr-roster-major-" + Guid.NewGuid().ToString("N");
        var store = RosterRuleStore.ForCurrentCareer() ?? throw new InvalidOperationException("The isolated save slot is unavailable.");
        try
        {
            var closed = NewTournament("dr-roster-closed-" + Guid.NewGuid().ToString("N"), TournamentType.T1);
            closed.State = TournamentState.Qualification;
            Check(!TournamentRosterRuleService.SaveDraft(closed, team, TournamentRosterMode.DirectVrsSimulation, sub, out _),
                "a roster draft cannot be created after registration closes");

            var direct = NewTournament(directId, TournamentType.T1);
            Check(TournamentRosterRuleService.CanRegister(direct, team, out _), "normal registration stays unrestricted when opt-in is absent");
            Check(TournamentRosterRuleService.SaveDraft(direct, team, TournamentRosterMode.DirectVrsSimulation, sub, out var error),
                "direct-invite draft captures the current five: " + error);
            Check(TournamentRosterRuleService.GetSubmission(direct, team)?.InvitedCorePlayerIds.SequenceEqual(core) == true,
                "direct-invite baseline is the five present when opting in");
            Commit(direct, team);
            Check(TournamentRosterRuleService.GetSubmission(direct, team) is { Locked: true } saved &&
                saved.RegisteredCorePlayerIds.SequenceEqual(core), "native registration locks the submitted five");
            Check(TournamentRosterRuleService.CanFieldMatch(direct, team, core, out _), "locked direct-invite core can field its five");
            if (sub != null)
            {
                var directReplacement = core.Skip(1).Append(sub).ToArray();
                Check(TournamentRosterRuleService.CanFieldMatch(direct, team, core.Skip(1).Append(sub).ToArray(), out _),
                    "named active teammate can replace one direct-invite player");
                CheckCurrentSquadWithLineup(direct, team, directReplacement,
                    "named substitute remains legal when applied to the actual current lineup");
            }
            Check(!TournamentRosterRuleService.SaveDraft(direct, team, TournamentRosterMode.DirectVrsSimulation, sub, out _),
                "a submitted entry cannot replace its frozen core");
            Check(TournamentRosterRuleService.TryBuildLockedAiLineup(direct, team, out var aiLineup, out var forfeit, out _) &&
                !forfeit && aiLineup.SequenceEqual(core), "AI match setup uses the frozen five");

            var major = NewTournament(majorId, TournamentType.Major);
            var regionSafeSub = TournamentRosterRuleService.SubstituteIds(team)
                .FirstOrDefault(candidate => core.Any(player => TournamentRosterRuleService.MajorSubstitutePreservesRegion(core, player, candidate)));
            Check(TournamentRosterRuleService.SaveDraft(major, team, TournamentRosterMode.MajorInvitedCore, regionSafeSub, out error),
                "Major draft captures original five and optional eligible reserve: " + error);
            Commit(major, team);
            Check(TournamentRosterRuleService.GetSubmission(major, team) is { Locked: true } majorRecord &&
                majorRecord.RegisteredCorePlayerIds.SequenceEqual(core), "Major registration stores its exact original five");
            Check(TournamentRosterRuleService.CanFieldMatch(major, team, core, out _), "Major match accepts its original five");

            if (regionSafeSub is not null)
            {
                var replacement = core.First(player => TournamentRosterRuleService.MajorSubstitutePreservesRegion(core, player, regionSafeSub));
                var legalMajorLineup = core.Where(player => player != replacement).Append(regionSafeSub).ToArray();
                Check(TournamentRosterRuleService.CanFieldMatch(major, team, legalMajorLineup, out _),
                    "Major accepts its named reserve when the replacement preserves the regional assignment");
                CheckCurrentSquadWithLineup(major, team, legalMajorLineup,
                    "region-safe Major substitute remains legal when applied to the actual current lineup");
            }
            else Plugin.Logger.LogWarning("ROSTER CHECK SKIP: this team has no active region-safe Major reserve.");

            var unrelated = FindUnrelatedMainFive(team);
            if (unrelated != null)
                Check(!TournamentRosterRuleService.CanFieldMatch(major, team, unrelated, out _),
                    "locked Major rejects an unrelated live five");
            else Plugin.Logger.LogWarning("ROSTER CHECK SKIP: no unrelated complete live five is available in the test database.");

            CheckMultiMissingCoreDoesNotThrow(direct, team, directId, sub);
            CheckTemporaryScopeRestoresNativeSquad(team, core);
            CheckNativeAcademySimulation();
            if (Environment.GetEnvironmentVariable("DUALROSTER_CREATE_TEST_CAREER") is { Length: > 0 })
                CheckNativeMajorReserve(team, store);
            Plugin.Logger.LogInfo("TOURNAMENT ROSTER RULE RUNTIME CHECKS PASSED");
        }
        finally
        {
            Remove(store, directId, team.Id);
            Remove(store, majorId, team.Id);
        }
    }

    private static void CheckNativeMajorReserve(DataTeam main, RosterRuleStore store)
    {
        var academy = main.GetAcademyTeam() ?? throw new InvalidOperationException("The new career needs an academy.");
        var five = TournamentRosterRuleService.MainSquadIds(academy);
        Check(five.Length == RosterRulePolicy.CoreSize, "the new career has a playable academy five");
        var opponent = FindOpponent(main, academy) ?? throw new InvalidOperationException("A native match opponent is required.");
        var events = DataTournaments.GetByDateRange(GlobalValues.CurrentDate, GlobalValues.CurrentDate.AddDays(365), null);
        var major = Enumerable.Range(0, events.Count).Select(i => events[i]).FirstOrDefault(t => t != null && t.Tier == TournamentType.Major &&
            t.State is TournamentState.Upcoming or TournamentState.Registration && !Rules.Registered(t, academy)) ??
            throw new InvalidOperationException("No real forthcoming Major is available.");
        var starts = academy.MainSquad;
        var full = academy.FullSquad;
        var originalState = major.State;
        var reserveId = TournamentRosterRuleService.SubstituteIds(academy)
            .FirstOrDefault(id => five.Any(player => TournamentRosterRuleService.MajorSubstitutePreservesRegion(five, player, id)));
        DataPlayer? added = null;
        DataPlayer? unavailable = null;
        try
        {
            if (reserveId == null)
            {
                var players = DataPlayers.List;
                var count = players.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>().Count;
                added = Enumerable.Range(0, count).Select(i => players[i]).FirstOrDefault(player => player != null &&
                    !player.Retired && player.IsMale != academy.IsFemale && string.IsNullOrEmpty(player.TeamId) &&
                    player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active &&
                    five.Any(member => TournamentRosterRuleService.MajorSubstitutePreservesRegion(five, member, player.Id))) ??
                    throw new InvalidOperationException("No free agent is eligible as an emergency reserve for the Academy.");
                academy.AddUser(added);
                reserveId = added.Id;
                var frozenFive = new Il2CppSystem.Collections.Generic.List<string>();
                foreach (var id in five) frozenFive.Add(id);
                academy.MainSquad = frozenFive;
            }

            Check(TournamentRosterRuleService.SubstituteIds(academy).Contains(reserveId),
                "the named reserve is active on the academy bench before registration");
            major.State = TournamentState.Registration;
            Check(TournamentRosterRuleService.SaveDraft(major, academy, TournamentRosterMode.MajorInvitedCore, reserveId, out var error),
                "the real Major accepts the academy five and a named reserve: " + error);
            Commit(major, academy);
            var replaced = five.First(id => TournamentRosterRuleService.MajorSubstitutePreservesRegion(five, id, reserveId));
            unavailable = DataPlayers.Get(replaced);
            unavailable.PhysicalStatus.SetStatus(PhysicalStatusType.Injured, PhysicalStatusChangeReason.Injury, 3);
            var beforeSimulationMain = academy.MainSquad.Pointer;
            var beforeSimulationFull = academy.FullSquad.Pointer;
            var match = new DataMatch(academy, opponent, major, TypeMatch.TRAINING, SeriesType.Bo1, GlobalValues.CurrentDate);
            Check(!MatchesEngine.IsOurMatch(match), "the academy Major match uses the game's unattended AI route");
            MatchesEngine.Instance.ProccesAIMatch(match, true);
            var expected = five.Where(id => id != replaced).Append(reserveId).ToArray();
            Check(match.TournamentId == major.Id && match.IsMatchOver && match.MapStats?.Count > 0 &&
                expected.All(id => match.MapStats[0].PlayerStats.ContainsKey(id)) && !match.MapStats[0].PlayerStats.ContainsKey(replaced),
                "Major match statistics contain the predeclared reserve and the four healthy starters");
            Check(academy.MainSquad.Pointer == beforeSimulationMain && academy.FullSquad.Pointer == beforeSimulationFull,
                "native Major simulation restores the configured roster after the match");
            Plugin.Logger.LogInfo($"NATIVE MAJOR RESERVE CHECK PASSED: event={major.Name}; team={academy.Id}; reserve={reserveId}; injured={replaced}; score={match.Team1Score}:{match.Team2Score}");
        }
        finally
        {
            unavailable?.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);
            if (added != null) academy.RemoveUser(added);
            academy.MainSquad = starts;
            academy.FullSquad = full;
            if (Rules.Registered(major, academy)) major.RemoveParticipant(academy.Id);
            Remove(store, major.Id, academy.Id);
            major.State = originalState;
        }
    }

    private static DataTournament NewTournament(string id, TournamentType tier) => new()
    {
        Id = id,
        Name = "Тест",
        Tier = tier,
        State = TournamentState.Registration
    };

    private static void Commit(DataTournament tournament, DataTeam team)
    {
        tournament.AddParticipant(team.Id);
        Check(Rules.Registered(tournament, team), "synthetic entry reaches native registered state");
        TournamentRosterRuleService.CaptureAfterRegistration(tournament, team);
    }

    private static void CheckMultiMissingCoreDoesNotThrow(DataTournament tournament, DataTeam team, string tournamentId, string? substitute)
    {
        if (substitute == null) return;
        var otherBench = TournamentRosterRuleService.SubstituteIds(team).FirstOrDefault(id => id != substitute);
        if (otherBench == null)
        {
            Plugin.Logger.LogWarning("ROSTER CHECK SKIP: fewer than two active bench players are available for the multi-missing-core case.");
            return;
        }
        var core = TournamentRosterRuleService.GetSubmission(tournament, team)?.RegisteredCorePlayerIds;
        if (core == null || core.Length != RosterRulePolicy.CoreSize) return;
        var invalid = core.Take(3).Append(substitute).Append(otherBench).ToArray();
        Check(!TournamentRosterRuleService.CanFieldMatch(tournament, team, invalid, out _),
            "two missing core players with one named reserve are rejected without throwing");
    }

    private static string[]? FindUnrelatedMainFive(DataTeam team)
    {
        var teams = DataTeams.List;
        var count = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        for (var i = 0; i < count; i++)
        {
            var candidate = teams[i];
            if (candidate == null || candidate.Id == team.Id || candidate.IsAcademy || candidate.IsDisbanded) continue;
            var lineup = TournamentRosterRuleService.MainSquadIds(candidate);
            if (lineup.Length == RosterRulePolicy.CoreSize) return lineup;
        }
        return null;
    }

    private static void CheckCurrentSquadWithLineup(DataTournament tournament, DataTeam team,
        IReadOnlyCollection<string> lineup, string label)
    {
        var originalMain = team.MainSquad;
        var originalFull = team.FullSquad;
        if (originalMain == null || originalFull == null) return;
        var temporary = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var id in lineup) temporary.Add(id);
        using (new TemporarySquadScope<Il2CppSystem.Collections.Generic.List<string>>(
                   originalMain, originalFull, temporary,
                   value => team.MainSquad = value,
                   value => team.FullSquad = value))
            Check(TournamentRosterRuleService.CanFieldCurrentLineup(tournament, team, out _), label);
    }

    private static void CheckTemporaryScopeRestoresNativeSquad(DataTeam team, IReadOnlyCollection<string> replacementIds)
    {
        var originalMain = team.MainSquad;
        var originalFull = team.FullSquad;
        if (originalMain == null || originalFull == null) return;
        var temporary = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var id in replacementIds) temporary.Add(id);
        using (new TemporarySquadScope<Il2CppSystem.Collections.Generic.List<string>>(
                   originalMain, originalFull, temporary,
                   value => team.MainSquad = value,
                   value => team.FullSquad = value))
            Check(team.MainSquad.Pointer == temporary.Pointer && team.FullSquad.Pointer == temporary.Pointer,
                "match scope applies the temporary lineup to the actual native team");
        Check(team.MainSquad.Pointer == originalMain.Pointer && team.FullSquad.Pointer == originalFull.Pointer,
            "match scope restores both original native squad objects");
    }

    private static void CheckNativeAcademySimulation()
    {
        var main = GlobalValues.DataTeam;
        var academy = main?.GetAcademyTeam();
        if (main == null || academy?.MainSquad == null || academy.FullSquad == null)
        {
            Plugin.Logger.LogWarning("ROSTER CHECK SKIP: the isolated career has no complete academy squad.");
            return;
        }

        var registeredFive = TournamentRosterRuleService.MainSquadIds(academy);
        if (registeredFive.Length != RosterRulePolicy.CoreSize)
        {
            Plugin.Logger.LogWarning("ROSTER CHECK SKIP: academy does not have a complete active starting five.");
            return;
        }
        var substitute = TournamentRosterRuleService.SubstituteIds(academy).FirstOrDefault();
        if (substitute == null)
        {
            Plugin.Logger.LogWarning("ROSTER CHECK SKIP: academy has no active reserve for the locked-lineup simulation.");
            return;
        }

        var store = RosterRuleStore.ForCurrentCareer();
        if (store == null)
        {
            Plugin.Logger.LogWarning("ROSTER CHECK SKIP: the isolated save slot is unavailable for academy simulation.");
            return;
        }
        var tournament = FindUnregisteredAcademyT1(store, academy);
        if (tournament == null)
        {
            Plugin.Logger.LogWarning("ROSTER CHECK SKIP: no unregistered T1 tournament is available for academy simulation.");
            return;
        }
        var opponent = FindOpponent(main, academy);
        if (opponent == null)
        {
            Plugin.Logger.LogWarning("ROSTER CHECK SKIP: no valid academy match opponent is available.");
            return;
        }

        var originalMain = academy.MainSquad;
        var originalFull = academy.FullSquad;
        var changedCurrentLineup = new Il2CppSystem.Collections.Generic.List<string>();
        foreach (var id in registeredFive.Skip(1)) changedCurrentLineup.Add(id);
        changedCurrentLineup.Add(substitute);
        var match = new DataMatch(academy, opponent, tournament, TypeMatch.TRAINING,
            SeriesType.Bo1, GlobalValues.CurrentDate);
        var originalTournamentState = tournament.State;
        var draftSaved = false;
        var participantAdded = false;
        try
        {
            tournament.State = TournamentState.Registration;
            Check(TournamentRosterRuleService.SaveDraft(tournament, academy,
                    TournamentRosterMode.DirectVrsSimulation, substitute, out var error),
                "academy tournament rule draft captures the original five: " + error);
            draftSaved = true;
            tournament.AddParticipant(academy.Id);
            participantAdded = true;
            TournamentRosterRuleService.CaptureAfterRegistration(tournament, academy);
            Check(TournamentRosterRuleService.GetSubmission(tournament, academy) is { Locked: true },
                "academy entry is locked before its native simulation");

            academy.MainSquad = changedCurrentLineup;
            MatchesEngine.Instance.ProccesAIMatch(match, true);
            Check(match.IsMatchOver && match.MapStats?.Count > 0 &&
                registeredFive.All(id => match.MapStats[0].PlayerStats.ContainsKey(id)) &&
                !match.MapStats[0].PlayerStats.ContainsKey(substitute),
                "native academy simulation fields the locked five instead of the changed live lineup");
            Check(academy.MainSquad.Pointer == changedCurrentLineup.Pointer &&
                academy.FullSquad.Pointer == originalFull.Pointer,
                "native academy simulation restores both squad lists after the match");
        }
        finally
        {
            academy.MainSquad = originalMain;
            academy.FullSquad = originalFull;
            if (participantAdded) tournament.RemoveParticipant(academy.Id);
            if (draftSaved) Remove(store, tournament.Id, academy.Id);
            tournament.State = originalTournamentState;
        }
    }

    private static DataTournament? FindUnregisteredAcademyT1(RosterRuleStore store, DataTeam academy)
    {
        var tournaments = DataTournaments.GetByDateRange(GlobalValues.CurrentDate.AddDays(-30),
            GlobalValues.CurrentDate.AddDays(365), null);
        for (var i = 0; i < tournaments.Count; i++)
        {
            var candidate = tournaments[i];
            if (candidate == null || candidate.Tier != TournamentType.T1 ||
                candidate.State is not (TournamentState.Upcoming or TournamentState.Registration) ||
                candidate.DateStart.Ticks <= GlobalValues.CurrentDate.Ticks || Rules.Registered(candidate, academy)) continue;
            if (store.TryGet(candidate.Id, academy.Id, out var existing, out _) && existing == null) return candidate;
        }
        return null;
    }

    private static DataTeam? FindOpponent(DataTeam main, DataTeam academy)
    {
        var teams = DataTeams.List;
        var count = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        for (var i = 0; i < count; i++)
        {
            var candidate = teams[i];
            if (candidate == null || candidate.Id == main.Id || candidate.Id == academy.Id ||
                candidate.IsAcademy || candidate.IsDisbanded || candidate.IsFemale != academy.IsFemale ||
                candidate.MainSquad?.Count < RosterRulePolicy.CoreSize) continue;
            return candidate;
        }
        return null;
    }

    private static void Remove(RosterRuleStore store, string tournamentId, string teamId)
    {
        if (!store.TryRemove(tournamentId, teamId, out var error) && error != null)
            Plugin.Logger.LogError($"Could not clean up test roster {tournamentId}: {error}");
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("Roster rule check failed: " + label);
        Plugin.Logger.LogInfo("PASS " + label);
    }
}
#endif
