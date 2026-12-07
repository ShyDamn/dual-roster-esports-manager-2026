#if DUALROSTER_TESTING
using DualRoster.Shared;

namespace DualRoster.CareerPeople;

internal static class CareerPeopleChecks
{
    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "career people test uses a marked isolated save");
        var main = GlobalValues.DataTeam;
        var academy = main.GetAcademyTeam();
        FeatureChecks.Check(academy != null, "the career has an academy");
        FeatureChecks.FreeRosters(main, academy);
        UiText.LanguageProvider = () => "ru";
        var originalDay = GlobalValues.CurrentDate;
        var date = new DateTime(originalDay.Ticks).Date.AddDays(35);
        while (date.DayOfYear % 3 != 0) date = date.AddDays(1);
        GlobalValues.CurrentDate = MatchParticipation.NativeDate(date);
        var player = FirstProspect(academy);
        player.PhysicalStatus.SetStatus(PhysicalStatusType.Active, PhysicalStatusChangeReason.Recovery, 0);

        var data = RecordSeries(academy, player, date);
        var growth = new ProspectDevelopment();
        foreach (var match in data) growth.Record(match);
        var beforeSkill = player.Attributes.GetValue(AttributeType.Skill);
        var beforeReputation = player.PrRating;
        var interestedTeam = DataTeams.Get(data[0].Team2Id);
        var beforeValuation = player.GetTransferCostBeforeFloorForTest(interestedTeam);
        FeatureChecks.Check(growth.RewardEarnedProgress() == 1, "competitive maps advance one qualified young player");
        var afterSkill = player.Attributes.GetValue(AttributeType.Skill);
        var expectedGain = .01f * (Attributes.MaxValue - Attributes.MinValue);
        Plugin.Logger.LogInfo(FormattableString.Invariant($"PROSPECT NATIVE SKILL: {player.Nick} {beforeSkill:F3} -> {afterSkill:F3}; expected gain {expectedGain:F3}."));
        FeatureChecks.Check(Math.Abs(afterSkill - beforeSkill - expectedGain) < .001f && player.PrRating >= beforeReputation,
            "the real native Skill attribute gains the earned fraction of its full scale");
        var afterValuation = player.GetTransferCostBeforeFloorForTest(interestedTeam);
        Plugin.Logger.LogInfo($"PROSPECT NATIVE VALUATION: ${beforeValuation:F0} -> ${afterValuation:F0}.");
        VerifyNativeGeneration(date);
        VerifyEmergingTalent(date);

        RestRequests.Tick(date);
        var request = DataEmails.Emails.ToArray().FirstOrDefault(mail => RestRequests.IsRequest(mail) && mail.Author.AuthorId == player.Id)
            ?? throw new InvalidOperationException("Recent official appearances did not prompt a native player email.");
        FeatureChecks.Check(RestRequests.CanReply(request), "recent official appearances prompted a native player email");
        FeatureChecks.Check(player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Active,
            "the player remains available before the manager answers");
        RestRequests.Tick(date);
        FeatureChecks.Check(DataEmails.Emails.ToArray().Count(mail => RestRequests.IsRequest(mail) && mail.Author.AuthorId == player.Id) == 1,
            "replaying today's simulation does not duplicate a request");

        DataPlayer? other = null;
        foreach (var candidate in main.GetMainSquadThenBench())
            if (candidate.Id != player.Id && candidate.TeamId == main.Id && !candidate.Retired &&
                candidate.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active) { other = candidate; break; }
        if (other == null) throw new InvalidOperationException("The main roster cannot supply a separate deferral fixture.");
        var defer = RestRequests.Create(other, RestReason.Schedule, date);

        var menu = MainWindows.Instance;
        var view = OpenRequest(menu, request);

        void VerifyAnswer()
        {
            FeatureChecks.Check(view.gameObject.activeInHierarchy && view.GetEmail()?.Pointer == request.Pointer,
                "the requested player email remains selected and visible after capture");
            view._confirmBtn.onClick.Invoke();
            FeatureChecks.Check(!request.IsActive && request.BodyAfterContent.Contains("согласован"), "approval schedules a calendar break");
            FeatureChecks.Check(player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Active, "approval does not start immediate forced leave");
            GlobalValues.CurrentDate = MatchParticipation.NativeDate(date.AddDays(1));
            RestRequests.Tick(date.AddDays(1));
            FeatureChecks.Check(player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Vacation && request.BodyAfterContent.Contains("начал"),
                "the agreed calendar date starts the game's native vacation status");
            RestRequests.Tick(date.AddDays(1));
            FeatureChecks.Check(player.PhysicalStatus.CurrentStatus == PhysicalStatusType.Vacation,
                "daily replay does not replace the scheduled vacation");

            var deferView = OpenRequest(menu, defer);
            deferView._cancelBtn.onClick.Invoke();
            Plugin.Logger.LogInfo($"REST LETTER DEFER: active={defer.IsActive}; reply='{defer.BodyAfterContent}'.");
            FeatureChecks.Check(!defer.IsActive && defer.BodyAfterContent.Contains("отложена"), "the same native footer can defer another request");
            FeatureChecks.Check(other.PhysicalStatus?.CurrentStatus != PhysicalStatusType.Vacation, "deferring does not put the player on leave");
            GlobalValues.CurrentDate = originalDay;
            Plugin.Logger.LogInfo("CAREER PEOPLE CHECKS PASSED");
        }

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DUALROSTER_UI_SCREENSHOT")))
            UiPreviewChecks.Begin(VerifyAnswer, () => view = OpenRequest(menu, request));
        else
            VerifyAnswer();
    }

    private static EmailView OpenRequest(MainWindows menu, DataEmail email)
    {
        var inbox = menu._inbox.TryCast<InboxWindow>() ?? throw new InvalidOperationException("The native inbox is missing.");
        if (!inbox.gameObject.activeInHierarchy) menu.SwitchWindows("inbox");
        FeatureChecks.Check(inbox.gameObject.activeInHierarchy, "the request opens in the native inbox");
        var view = inbox._emailView;
        if (view.GetEmail()?.Pointer != email.Pointer) inbox.ClickEmail(email);
        view = inbox._emailView;
        Plugin.Logger.LogInfo($"REST LETTER FOOTER: selected={view.GetEmail()?.Pointer == email.Pointer}; canReply={RestRequests.CanReply(email)}; " +
            $"panel={view._footerContainer.activeInHierarchy}; controls={view._confirmBtn.gameObject.activeInHierarchy}/{view._cancelBtn.gameObject.activeInHierarchy}; " +
            $"captions='{view._confirmBtnText?.text}'/'{view._cancelBtnText?.text}'; outcome={view._message?.gameObject.activeInHierarchy}.");
        FeatureChecks.Check(view.GetEmail()?.Pointer == email.Pointer && view._confirmBtn.gameObject.activeInHierarchy &&
            view._cancelBtn.gameObject.activeInHierarchy && view._confirmBtnText?.text == UiText.T("Согласовать", "Approve") &&
            view._cancelBtnText?.text == UiText.T("Отложить", "Defer") && view._message?.gameObject.activeInHierarchy != true,
            "the native footer offers approve and defer without an unrelated outcome banner");
        return view;
    }

    private static DataPlayer FirstProspect(DataTeam team)
    {
        foreach (var player in team.GetMainSquadThenBench())
        {
            var attributes = player.Attributes;
            if (!team.MainSquad.Contains(player.Id) || player.Age is not (>= 16 and <= 22) ||
                attributes?.AttributesDictionary?.ContainsKey(AttributeType.Skill) != true) continue;
            var ceiling = Attributes.MinValue + player.GrowthCeiling * (Attributes.MaxValue - Attributes.MinValue);
            var current = attributes.GetValue(AttributeType.Skill);
            if (!float.IsFinite(ceiling) || current < 1f || current + .3f > ceiling) continue;
            Plugin.Logger.LogInfo(FormattableString.Invariant($"CAREER PEOPLE FIXTURE: {player.Nick}; age={player.Age}; unmodified skill={current:F2}; raw ceiling={ceiling:F2}."));
            return player;
        }
        throw new InvalidOperationException("The fixture has no young academy player below the native growth limit.");
    }

    private static DataMatch[] RecordSeries(DataTeam team, DataPlayer prospect, DateTime today)
    {
        var tournament = new DataTournament { Id = "dual-roster-people-fixture", Name = "Тест", Tier = TournamentType.T3,
            State = TournamentState.Finished, DateEnd = MatchParticipation.NativeDate(today.AddDays(-1)), IsLan = false };
        DataTournaments.Add(tournament);
        var teams = DataTeams.List;
        var teamsCount = teams.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<DataTeam>>().Count;
        var opponents = Enumerable.Range(0, teamsCount).Select(i => teams[i]).Where(other => other != null &&
            !other.IsDisbanded && !Rules.IsPlayerTeam(other) && other.MainSquad is { Count: >= 5 }).Take(8).ToArray();
        FeatureChecks.Check(opponents.Length == 8, "the fixture can play eight official opponents");
        var result = new DataMatch[opponents.Length];
        for (var i = 0; i < opponents.Length; i++)
        {
            var date = MatchParticipation.NativeDate(today.AddDays(-1 - i));
            var match = new DataMatch(team, opponents[i], tournament, TypeMatch.TRAINING, SeriesType.Bo1, date);
            MatchesEngine.Instance.ProccesAIMatch(match, false);
            match.Type = TypeMatch.GROUP;
            match.MVPId = prospect.Id;
            MatchStorage.Add(match);
            FeatureChecks.Check(MatchParticipation.Played(match, prospect.Id), "the native persisted map contains the actual player");
            result[i] = match;
        }
        return result;
    }

    private static void VerifyNativeGeneration(DateTime reset)
    {
        var before = DevelopmentDiagnostics.CaptureWorld().Select(player => player.Id).ToHashSet();
        var baseline = PlayerGeneration._wonderkidPercent;
        var debt = RetirementRoll.BirthsOwed;
        try
        {
            GlobalValues.CurrentDate = new Il2CppSystem.DateTime(2039, 7, 1);
            RetirementRoll.BirthsOwed = 4;
            PlayerGeneration.Instance.ChecForCreateEvent();
            var later = DevelopmentDiagnostics.CaptureWorld().Where(player => !before.Contains(player.Id)).ToArray();
            FeatureChecks.Check(later.Length == 4 && later.All(player => player.Age is >= 12 and <= 29 && !player.Retired) &&
                RetirementRoll.BirthsOwed == 0, "the 2039 native free-agent market receives age-appropriate retirement replacements");
            FeatureChecks.Check(PlayerGeneration._wonderkidPercent == baseline, "the native engine keeps its original stock generation parameter");
        }
        finally
        {
            RetirementRoll.BirthsOwed = debt;
            GlobalValues.CurrentDate = MatchParticipation.NativeDate(reset);
        }
    }

    private static void VerifyEmergingTalent(DateTime reset)
    {
        var existingPlayers = DevelopmentDiagnostics.CaptureWorld().Select(player => player.Id).ToHashSet();
        var baseline = PlayerGeneration._wonderkidPercent;
        var debt = RetirementRoll.BirthsOwed;
        var date = reset.AddMonths(3);
        try
        {
            PlayerGeneration._wonderkidPercent = .3f;
            DataPlayer? prospect = null;
            for (var attempt = 0; attempt < 16 && prospect == null; attempt++)
            {
                GlobalValues.CurrentDate = MatchParticipation.NativeDate(date.AddDays(3 * attempt));
                GenerateReplacements(8);
                prospect = NewEliteProspects(existingPlayers).SingleOrDefault();
            }
            if (prospect == null)
            {
                var sampled = DevelopmentDiagnostics.CaptureWorld().Where(player => !existingPlayers.Contains(player.Id))
                    .OrderByDescending(player => player.Potential).Take(12);
                var evidence = string.Join(", ", sampled.Select(player => FormattableString.Invariant(
                    $"{player.Name}: {player.Age}y p={player.Potential:F3} team={player.TeamId} overall={player.Rating:F2}")));
                throw new InvalidOperationException($"Native replacement batches produced no early star profile. {evidence}");
            }
            FeatureChecks.Check(string.IsNullOrEmpty(prospect.TeamId) && prospect.Rating >= 14.7f &&
                DataPlayers.Get(prospect.Id)?.Pointer == prospect.Pointer,
                "the early prospect starts as a competitive native free agent in the player registry");
            Plugin.Logger.LogInfo(FormattableString.Invariant(
                $"EARLY NATIVE PROFILE: {prospect.Nick}, age {prospect.Age}, rating {prospect.Rating:F2}, potential {prospect.Potential:F3}."));

            GenerateReplacements(8);
            FeatureChecks.Check(NewEliteProspects(existingPlayers).Select(player => player.Id).SequenceEqual(new[] { prospect.Id }),
                "a second native replacement batch does not repeat the rare profile during its cooldown");
        }
        finally
        {
            PlayerGeneration._wonderkidPercent = baseline;
            RetirementRoll.BirthsOwed = debt;
            GlobalValues.CurrentDate = MatchParticipation.NativeDate(reset);
        }
    }

    private static void GenerateReplacements(int count)
    {
        RetirementRoll.BirthsOwed = count;
        PlayerGeneration.Instance.ChecForCreateEvent();
        FeatureChecks.Check(RetirementRoll.BirthsOwed == 0, "the native generation consumes the retirement replacement quota");
    }

    private static IEnumerable<DataPlayer> NewEliteProspects(HashSet<string> existingPlayers) =>
        DevelopmentDiagnostics.CaptureWorld().Where(player => !existingPlayers.Contains(player.Id))
            .Select(player => DataPlayers.Get(player.Id))
            .Where(player => player is { Age: >= 15 and <= 17, Potential: >= .94f } &&
                player.Attributes.GetValue(AttributeType.Skill) >= .9f * (Attributes.MaxValue - Attributes.MinValue) + Attributes.MinValue);
}
#endif
