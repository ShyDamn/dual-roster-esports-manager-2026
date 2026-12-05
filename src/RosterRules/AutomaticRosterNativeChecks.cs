#if DUALROSTER_TESTING
using DualRoster.RegionalVrs;

namespace DualRoster.RosterRules;

internal static class AutomaticRosterNativeChecks
{
    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-fresh-career")),
            "automatic roster rules are exercised only in a fresh marked career");
        var club = GlobalValues.DataTeam;
        var starters = TournamentRosterRuleService.MainSquadIds(club);
        FeatureChecks.Check(starters.Length == 5, "the club has a native starting five");
        EnsureReserve(club, starters);

        var now = GlobalValues.CurrentDate;
        var tournament = DataTournaments.GetByDateRange(now, now.AddDays(370), null).ToArray()
            .First(t => t.Tier == TournamentType.Major);
        tournament.Initialize();
        tournament.State = TournamentState.Registration;
        TournamentEngine.Instance.RegisterPlayer(tournament, club);
        var record = TournamentRosterRuleService.GetSubmission(tournament, club);
        FeatureChecks.Check(Rules.Registered(tournament, club) && record is { Automatic: true, Locked: true },
            "normal tournament registration records the declared starting five");
        FeatureChecks.Check(record.RegisteredCorePlayerIds.SequenceEqual(starters) && record.EmergencySubstitutePlayerId is { Length: > 0 },
            "the designated reserve is recorded independently of the active squad");

        var incoming = DataTeams.ERSTable().ToArray().First(team => !Rules.IsPlayerTeam(team) &&
            team.MainSquad?.Count == 5 && !team.IsDisbanded);
        AssertTransferNotice(club, incoming, tournament, starters[0]);
        AssertSquadLabel(tournament, record.EmergencySubstitutePlayerId!);
        VerifyNativePreparation(club, incoming, tournament, starters, record.EmergencySubstitutePlayerId!);
        VerifyAcademyMatch(club.GetAcademyTeam(), incoming, tournament);
        Plugin.Logger.LogInfo("AUTOMATIC TOURNAMENT ROSTER CHECKS PASSED");
    }

    private static void EnsureReserve(DataTeam club, string[] starters)
    {
        if (TournamentRosterRuleService.SubstituteIds(club).Any(id =>
                SameRegion(DataPlayers.Get(id), starters))) return;
        var source = DataPlayers.List.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataPlayer>>();
        for (var i = 0; i < source.Count; i++)
        {
            var player = DataPlayers.List[i];
            if (player == null || player.Retired || !string.IsNullOrEmpty(player.TeamId) || !SameRegion(player, starters)) continue;
            club.AddUser(player);
            var lineup = new Il2CppSystem.Collections.Generic.List<string>();
            foreach (var id in starters) lineup.Add(id);
            club.MainSquad = lineup;
            return;
        }
        throw new InvalidOperationException("The career has no eligible spare player for the test.");
    }

    private static bool SameRegion(DataPlayer player, string[] starters)
    {
        var country = DataPlayers.Get(starters[0]).Country;
        return player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active &&
            VrsRegions.ForLineup(new[] { country }) == VrsRegions.ForLineup(new[] { player.Country }) &&
            VrsRegions.ForLineup(new[] { country }) != null;
    }

    private static void AssertTransferNotice(DataTeam club, DataTeam buyer, DataTournament tournament, string playerId)
    {
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(7), 12, DataPlayers.Get(playerId), buyer.Id, 40000, 500000);
        offer.TeamOutput = club.Id;
        ContractEngine.Instance.AddToTransfer(offer);
        var email = new DataEmail(new EmailAuthor { Type = EmailAuthorType.Team, AuthorId = buyer.Id, Name = buyer.Name },
            true, new TransferOfferContent(offer));
        email.Initialize();
        email.Subject = "Тест";
        email.IsActive = true;
        DataEmails.Add(email);

        FeatureChecks.Check(AutomaticTournamentRosters.OutgoingImpact(club, playerId)?.Contains(tournament.Name, StringComparison.Ordinal) == true,
            "the outgoing player is a member of the declared Major five");
        FeatureChecks.Check(email.Content?.TryCast<TransferOfferContent>()?.ContractData?.TeamOutput == club.Id,
            "the native transfer email identifies the owned selling club");

        var navigation = MainWindows.Instance ?? throw new InvalidOperationException("The career navigator is missing.");
        navigation.SwitchWindows("inbox");
        var inbox = navigation._inbox.Cast<InboxWindow>();
        inbox.ClickEmail(email);
        var body = inbox._emailView._bodyAfterContent;
        var name = IdentityMessaging.IdentityMessageDisplay.RestoreVisibleNames(tournament.Name);
        FeatureChecks.Check(body.gameObject.activeInHierarchy && body.text.Contains(name, StringComparison.Ordinal),
            "the native transfer letter names the event affected by the move");
        FeatureChecks.Check(!(email.BodyAfterContent ?? "").Contains(tournament.Name, StringComparison.Ordinal),
            "the transfer hint does not alter the serialized mail or perform a transfer");
    }

    private static void VerifyNativePreparation(DataTeam club, DataTeam opponent, DataTournament tournament, string[] starters, string substituteId)
    {
        var absent = DataPlayers.Get(starters[0]);
        absent.PhysicalStatus.SetVacation(3);
        var match = new DataMatch(club, opponent, tournament, TypeMatch.TRAINING, SeriesType.Bo1, GlobalValues.CurrentDate);
        var originalMain = club.MainSquad.Pointer;
        var originalFull = club.FullSquad.Pointer;
        var originalOrder = club.MainSquad.ToArray();
        using (var declared = DeclaredMatchRosters.Begin(match))
        {
            FeatureChecks.Check(declared != null && club.MainSquad.Contains(substituteId) && !club.FullSquad.Contains(absent.Id),
                "the preparation scope selects only the declared substitute when a starter is away");
        }
        FeatureChecks.Check(club.MainSquad.Pointer == originalMain && club.FullSquad.Pointer == originalFull &&
            club.MainSquad.ToArray().SequenceEqual(originalOrder), "the native career squad restores its saved lists and order after preparation");
    }

    private static void VerifyAcademyMatch(DataTeam academy, DataTeam opponent, DataTournament tournament)
    {
        var starters = TournamentRosterRuleService.MainSquadIds(academy);
        FeatureChecks.Check(starters.Length == 5, "the academy has an independent starting five");
        EnsureReserve(academy, starters);
        TournamentEngine.Instance.RegisterPlayer(tournament, academy);
        var record = TournamentRosterRuleService.GetSubmission(tournament, academy);
        FeatureChecks.Check(record is { Automatic: true, Locked: true, EmergencySubstitutePlayerId.Length: > 0 },
            "the academy registers its own substitute for the same Major");
        var substituteId = record.EmergencySubstitutePlayerId!;
        var absent = DataPlayers.Get(starters[0]);
        absent.PhysicalStatus.SetStatus(PhysicalStatusType.Injured, PhysicalStatusChangeReason.Injury, 3);
        var originalMain = academy.MainSquad.Pointer;
        var originalFull = academy.FullSquad.Pointer;
        var originalOrder = academy.MainSquad.ToArray();

        var match = new DataMatch(academy, opponent, tournament, TypeMatch.TRAINING, SeriesType.Bo1, GlobalValues.CurrentDate);
        FeatureChecks.Check(!MatchesEngine.IsOurMatch(match), "the academy uses unattended native simulation");
        MatchesEngine.Instance.ProccesAIMatch(match, true);
        var statistics = match.MapStats;
        var played = statistics?.Count > 0 ? statistics[0].PlayerStats : null;
        Plugin.Logger.LogInfo($"Native academy match: finished={match.IsMatchOver}, maps={statistics?.Count ?? 0}, " +
            $"reserve={played?.ContainsKey(substituteId)}, absent={played?.ContainsKey(absent.Id)}.");
        FeatureChecks.Check(match.IsMatchOver && played?.ContainsKey(substituteId) == true && !played.ContainsKey(absent.Id),
            "native match statistics record the tournament substitute and keep the absent starter out");
        FeatureChecks.Check(academy.MainSquad.Pointer == originalMain && academy.FullSquad.Pointer == originalFull &&
            academy.MainSquad.ToArray().SequenceEqual(originalOrder) && absent.TeamId == academy.Id,
            "simulation does not change the permanent lineup or player contract");
    }

    private static void AssertSquadLabel(DataTournament tournament, string substituteId)
    {
        var navigation = MainWindows.Instance;
        navigation.SwitchWindows("squad");
        var cards = navigation._squad.GetComponentsInChildren<PlayerSquadCard>();
        var expected = cards.FirstOrDefault(card => card._player?.Id == substituteId);
        var label = expected?.transform.Find("DualRosterTournamentReserve")?.GetComponent<TMPro.TMP_Text>();
        FeatureChecks.Check(label?.gameObject.activeInHierarchy == true && label.text.Contains(tournament.Name, StringComparison.Ordinal),
            "the native Squad page names the tournament on the substitute's card");
    }
}
#endif
