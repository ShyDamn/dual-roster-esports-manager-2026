#if DUALROSTER_TESTING
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils;
using UnityEngine;
using NativeTeamDictionary = Il2CppSystem.Collections.Generic.Dictionary<string, DataTeam>;

namespace DualRoster.NationalWorldCup;

internal static class NationalWorldCupNativeChecks
{
    internal static void Run(RosterPanel host)
    {
        if (!Plugin.TestMode || !File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")))
            throw new InvalidOperationException("ENC tests require a marked career copy.");
        var club = GlobalValues.DataTeam;
        FeatureChecks.Check(club != null, "national event validation has the player club");
        if (club == null) return;

        var ewc = new DataTournament { Id = "dr-calendar-2028-ewc-riyadh", Name = "Esports World Cup 2028" };
        var enc = new DataTournament { Id = "dr-calendar-2027-enc-riyadh", Name = "Esports Nations Cup 2027" };
        FeatureChecks.Check(!NationalWorldCupPolicy.IsNewFormatEvent(ewc) &&
            NationalWorldCupPolicy.RegistrationRestriction(ewc, club) == null, "club EWC uses normal club admission");
        FeatureChecks.Check(NationalWorldCupPolicy.IsNewFormatEvent(enc) &&
            NationalWorldCupPolicy.RegistrationRestriction(enc, club) != null &&
            !TournamentEngine.CanParticipateInTournament(enc, club), "ENC entry is reserved for national teams");
        Plugin.Logger.LogInfo("ENC native calendar coroutine starting.");
        host.StartCoroutine(Report(CheckFieldAndMatch()));
    }

    private static IEnumerator Report(IEnumerator run)
    {
        yield return null;
        Plugin.Logger.LogInfo("ENC native calendar coroutine resumed.");
        var passed = true;
        while (true)
        {
            object? wait = null;
            bool next;
            try
            {
                next = run.MoveNext();
                if (next) wait = run.Current;
            }
            catch (Exception error)
            {
                Plugin.Logger.LogError($"ENC NATIVE CHECK FAILED: {error}");
                passed = false;
                Application.Quit(1);
                next = false;
            }
            if (!next) break;
            yield return wait;
        }
        if (!passed) yield break;
        Plugin.Logger.LogInfo("ESPORTS NATIONS CUP NATIVE FIELD AND MATCH CHECKS PASSED");
        Application.Quit();
    }

    private static IEnumerator CheckFieldAndMatch()
    {
        var now = GlobalValues.CurrentDate;
        var engine = TournamentEngine.Instance;
        var identifier = Guid.NewGuid().ToString("N");
        var key = "dr-calendar-test-enc-riyadh-" + identifier;
        var fixture = new DataTournament
        {
            Id = key, CupId = key, LogoKey = key,
            Name = "Тест", Country = "Saudi Arabia", City = "Riyadh", Tier = TournamentType.T1,
            HasSchedule = true, IsLan = true, Rating = 3.5f, DateEnd = now.AddDays(63)
        };
        fixture.Setup(1320000, 0);
        DataTournaments.Add(fixture);
        DataTournaments.RefreshActiveTournamentsCache(true);
        var capacity = fixture.ParticipantCountTarget;
        Plugin.Logger.LogInfo($"ENC fixture native slots={capacity}.");
        FeatureChecks.Check(capacity == NationalTeamSelection.MainStagePlaces, "native ENC fixture has 16 main-stage slots");
        try
        {
            GlobalValues.CurrentDate = fixture.DateQualification.AddDays(-2);
            fixture.State = TournamentState.Registration;
            var projected = NationalTeamsRuntime.Select(fixture, true);
            FeatureChecks.Check(projected.Count == NationalTeamSelection.Finalists, "24 real eligible national lineups can be projected");
            NationalCallUpMail.Offer(fixture);
            var callUp = DataEmails.Emails.ToArray().FirstOrDefault(email => email?.Author?.AuthorId == fixture.Id &&
                NationalCallUpMail.CanReply(email));
            if (callUp != null)
            {
                NationalCallUpMail.Reply(callUp, true);
                FeatureChecks.Check(!callUp.IsActive && NationalCupStore.Open()?.Get(fixture.Id)?.Released == true,
                    "the native inbox release decision is saved for the edition");
            }

            GlobalValues.CurrentDate = fixture.DateQualification;
            fixture.State = TournamentState.Qualification;
            var accepted = NationalCupStore.Open()?.Get(fixture.Id) is { Released: true } answer
                ? answer.Nominees.ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
            var beforeDraft = NationalTeamsRuntime.Select(fixture, false, accepted).SelectMany(team => team.PlayerIds)
                .ToDictionary(id => id, id => DataPlayers.Get(id).TeamId, StringComparer.Ordinal);
            engine.InitializeQualification(fixture);
            var rosters = NationalCupStore.Open()?.Get(fixture.Id)?.Rosters ?? Array.Empty<NationalCupRoster>();
            FeatureChecks.Check(fixture.Participants.Count == NationalTeamSelection.Finalists &&
                rosters.Length == NationalTeamSelection.Finalists &&
                rosters.Select(team => team.Country).Distinct(StringComparer.OrdinalIgnoreCase).Count() == NationalTeamSelection.Finalists,
                "native qualification installs 24 unique national participants");
            var active = rosters.Where(team => fixture.Participants[team.TeamId].IsActive).ToArray();
            FeatureChecks.Check(active.Length == capacity && active.Count(team =>
                fixture.Participants[team.TeamId].EntryState == TournamentEntryState.AutoQualified) == NationalTeamSelection.DirectPlaces,
                "national play-in fills the 16 main-stage seats with eight direct and eight qualified teams");
            var affiliation = rosters.SelectMany(team => team.Players).Distinct(StringComparer.Ordinal)
                .ToDictionary(id => id, id => DataPlayers.Get(id).TeamId, StringComparer.Ordinal);
            FeatureChecks.Check(affiliation.Count == beforeDraft.Count && affiliation.All(pair =>
                beforeDraft.TryGetValue(pair.Key, out var prior) && prior == pair.Value),
                "qualification preserves every drafted player's original club or free-agent status");
            var club = GlobalValues.DataTeam;
            if (active.SelectMany(team => team.Players).Any(player => affiliation[player] == club.Id)) CheckDutyWindow(fixture, club);
            if (fixture.Stages == null || fixture.Stages.Count == 0) fixture.Initialize();
            fixture.Seed();
            var firstStage = (fixture.Stages ?? throw new InvalidOperationException("ENC fixture has no native stages."))[0];
            var stageData = string.Join("; ", fixture.Stages.ToArray().Select(stage =>
                $"{stage.StageType}/{stage.Participants?.Count}: {string.Join(",", stage.Participants?.ToArray().Select(row => rosters.FirstOrDefault(team => team.TeamId == row.TeamId)?.Country ?? row.TeamId) ?? Array.Empty<string>())}"));
            Plugin.Logger.LogInfo($"ENC stage draw: {stageData}; missing={string.Join(",", active.Where(team => !firstStage.HasParticipant(team.TeamId)).Select(team => team.Country))}");
            FeatureChecks.Check(active.All(team => firstStage.HasParticipant(team.TeamId)) &&
                firstStage.Participants.Count == capacity, "all 16 qualified national teams enter the first native stage");

            var teamA = DataTeams.Get(rosters[0].TeamId);
            var progress = PlayNativeCalendar(fixture);
            while (progress.MoveNext()) yield return progress.Current;
            var marketMoves = affiliation.Where(pair => DataPlayers.Get(pair.Key)?.TeamId != pair.Value).ToArray();
            Plugin.Logger.LogInfo($"ENC world market changed {marketMoves.Length} drafted NPC affiliations across the simulated event: " +
                string.Join(", ", marketMoves.Select(pair => $"{pair.Key} {pair.Value}->{DataPlayers.Get(pair.Key)?.TeamId}")));
            var academy = club.GetAcademyTeam()?.Id;
            FeatureChecks.Check(affiliation.All(pair => !NationalWorldCupPolicy.IsNation(DataPlayers.Get(pair.Key)?.TeamId)) &&
                affiliation.Where(pair => pair.Value == club.Id || (academy != null && pair.Value == academy))
                    .All(pair => DataPlayers.Get(pair.Key)?.TeamId == pair.Value),
                "no drafted player becomes permanently assigned to a national team and the managed call-ups stay at their club");
            FeatureChecks.Check(DataTeams.ERSTable().ToArray().All(team => !NationalWorldCupPolicy.IsNation(team.Id)),
                "national teams do not leak into the club standings");

            var dictionary = DataTeams.Dict.TryCast<NativeTeamDictionary>() ??
                throw new InvalidOperationException("ENC fixture cannot access the native team index.");
            FeatureChecks.Check(dictionary.Remove(teamA.Id) && DataTeams.Get(teamA.Id) == null,
                "test can simulate discarding cached native national teams");
            NationalTeamsRuntime.ResetAppearances();
            NationalTeamsRuntime.RestoreAppearances();
            FeatureChecks.Check(DataTeams.Get(teamA.Id)?.MainSquad.ToArray().SequenceEqual(rosters[0].Players) == true,
                "archived national identity and five resolve from the saved edition after cache reset");
            CheckReleaseFinance(fixture, club, active.Select(team => team.TeamId).ToHashSet(StringComparer.Ordinal));
        }
        finally { GlobalValues.CurrentDate = now; }
    }


    private static IEnumerator PlayNativeCalendar(DataTournament fixture)
    {
        var played = new Dictionary<string, DataMatch>(StringComparer.Ordinal);
        var end = fixture.DateEnd.AddDays(10);
        PopupCreator.SuppressMatchPopups = true;
        GlobalValues.ManagerUndismissable = true;
        var calendar = CalendarController.Instance;
        Plugin.Logger.LogInfo($"ENC fixture dates: qualification={fixture.DateQualification}, start={fixture.DateStart}, end={fixture.DateEnd}.");
        GlobalValues.CurrentDate = fixture.DateStart.AddDays(-1);
        for (var next = fixture.DateStart; next.Ticks <= end.Ticks && fixture.State != TournamentState.Finished; next = next.AddDays(1))
        {
            calendar.NextDayDate();
            DataTournaments.RefreshActiveTournamentsCache(true);
            CalendarController.BeginDay();
            yield return calendar.StartEventsSequentially(false);
            var errors = calendar.LastDayErrors;
            var errorCount = errors?.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<string>>().Count ?? 0;
            if (errorCount > 0) throw new InvalidOperationException("Native calendar errors: " +
                string.Join("; ", Enumerable.Range(0, errorCount).Select(index => errors![index])));
            var matches = GlobalValues.TodayMatches?.ToArray() ?? Array.Empty<DataMatch>();
            foreach (var match in matches)
            {
                if (!match.IsMatchOver)
                {
                    if (MatchesEngine.IsOurMatch(match))
                        MatchesEngine.Instance.EndMatch(match, MatchOddsCalculator.Resolve(MatchOddsCalculator.BuildPlan(match, null), match.SeriesType));
                    else MatchesEngine.Instance.ProccesAIMatch(match, !string.IsNullOrEmpty(match.TournamentId));
                }
                if (match.IsMatchOver && match.TournamentId == fixture.Id) played.TryAdd(match.Id, match);
            }
            GlobalValues.CurrentMatch = null;
            GlobalValues.WatchingMatch = false;
            Plugin.Logger.LogInfo($"ENC calendar {GlobalValues.CurrentDate.ToString("yyyy-MM-dd")}: state={fixture.State}, " +
                $"round matches={matches.Count(match => match.TournamentId == fixture.Id)}, total played={played.Count}, native stats={fixture.TeamsStats?.Count}.");
        }
        FeatureChecks.Check(played.Values.Any(match => !match.ByTechicalIssue && match.MapStats.Count > 0),
            "native schedule supplies national matches with actual maps");
        FeatureChecks.Check(fixture.State == TournamentState.Finished && fixture.FinalList is { Count: > 0 },
            "native calendar completes ENC and generates the final list from played stages");
    }

    private static void CheckDutyWindow(DataTournament enc, DataTeam club)
    {
        var overlapping = new DataTournament
        {
            Id = enc.Id + "-overlapping-club", Name = "Тест", Tier = TournamentType.T1,
            HasSchedule = true, DateEnd = enc.DateEnd
        };
        overlapping.Setup(10000, 0);
        overlapping.State = TournamentState.Registration;
        FeatureChecks.Check(NationalTeamsRuntime.ConflictingDuty(overlapping, club)?.Id == enc.Id &&
            TournamentEngine.Instance.TryRegisterPlayer(overlapping, club) == TournamentRegistration.Refused,
            "new overlapping native registration is blocked during active national duty");
        overlapping.DateEnd = enc.DateEnd.AddDays(45);
        FeatureChecks.Check(NationalTeamsRuntime.ConflictingDuty(overlapping, club) == null,
            "the national duty restriction ends after the ENC dates");
    }

    private static void CheckReleaseFinance(DataTournament fixture, DataTeam club, IReadOnlySet<string> mainDraw)
    {
        if (NationalCupStore.Open()?.Get(fixture.Id) is not { Released: true, ClubsAtCallUp: { } clubs } edition)
            return;

        var placed = fixture.FinalList.ToArray().ToDictionary(row => row.TeamId, row => row.Place);
        var history = DataTournaments.GetHistoryRow(fixture.Id)?.Places;
        int Place(string id) => NationalTeamSelection.ReleasePlacement(placed.GetValueOrDefault(id),
            history != null && history.TryGetValue(id, out var actual) ? actual : 0,
            mainDraw.Contains(id), fixture.TeamsStats?.ContainsKey(id) == true);
        var expected = edition.Rosters.Sum(roster => roster.Players.Count(player => clubs.GetValueOrDefault(player) == club.Id) *
            NationalTeamSelection.ReleaseFee(fixture.PrizeFund, Place(roster.TeamId)));
        var ledger = DataFinances.LedgerOfUserSquad(club);
        var marker = NationalReleaseFinance.ReceiptMarker(fixture.Id, club.Id);
        var first = LedgerReceipts(ledger, marker);
        NationalReleaseFinance.Settle(fixture);
        if (expected == 0)
        {
            FeatureChecks.Check(first.Length == 0 && LedgerReceipts(ledger, marker).Length == 0,
                "the release club with no drafted player in the top 16 receives no receipt");
            return;
        }
        FeatureChecks.Check(first.Length == 1 && first[0].Amount == expected && LedgerReceipts(ledger, marker).Length == 1,
            "the release club receives exactly one native top-16 compensation receipt");
    }

    private static DataTransaction[] LedgerReceipts(BudgetLedger ledger, string marker) => ledger.Transactions.ToArray()
        .Where(transaction => transaction.TypeTransaction == FinanceType.TOURNAMENT &&
            transaction.Description?.EndsWith(marker, StringComparison.Ordinal) == true).ToArray();
}
#endif
