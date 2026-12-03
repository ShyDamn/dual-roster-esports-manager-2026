#if DUALROSTER_TESTING
using DualRoster.Bounty;
using DualRoster.MapRotation;

namespace DualRoster.SponsorObligations;

internal static class SponsorObligationsChecks
{
    private const string TestRecord = "Тест";

    internal static void Run()
    {
        RequireMarkedTestCopy();
        var team = GlobalValues.DataTeam ?? throw new InvalidOperationException("The test copy has no main roster.");
        var date = SelectFreeDate(team);
        GlobalValues.CurrentDate = new Il2CppSystem.DateTime(date.Ticks);
        var roster = ActiveStarters(team);
        FeatureChecks.Check(roster.Length >= 3, "native sponsor event fixture has three available players");
        var ledger = DataFinances.LedgerOfUserSquad(team) ?? throw new InvalidOperationException("The test copy has no roster wallet.");
        if (SponsorObligationsService.ActiveCampaign(team, out _) != null)
            throw new InvalidOperationException("Use a fresh isolated test copy without a prior sponsor campaign.");

        var before = ledger.Get(BudgetType.MARKETING);
        FeatureChecks.Check(SponsorObligationsService.Accept(team) == null, "accept an explicit optional sponsor campaign");
        var campaign = SponsorObligationsService.ActiveCampaign(team, out var error)
            ?? throw new InvalidOperationException("The accepted campaign could not be reloaded: " + error);
        var media = campaign.Terms.Obligations.Single(item => item.Kind == SponsorDeliverableKind.MediaDay);
        var scheduleError = SponsorObligationsService.Schedule(team, media.Id, date);
        FeatureChecks.Check(scheduleError == null,
            "book the media day on a free, selected roster date" + (scheduleError == null ? "" : ": " + scheduleError));
        var attendees = roster.Take(media.RequiredPlayers).ToArray();
        var paymentError = SponsorObligationsService.PerformActivity(team, media.Id, attendees);
        FeatureChecks.Check(paymentError == null, "complete a media day through the native roster activity");
        FeatureChecks.Check(attendees.All(player => player.PhysicalStatus?.CurrentStatus == PhysicalStatusType.OnEvent),
            "selected media attendees enter the native OnEvent state and miss ordinary training");

        var progress = SponsorObligationsService.ActiveCampaign(team, out error)?.Progress.Single(item => item.ObligationId == media.Id)
            ?? throw new InvalidOperationException("Completed media progress was not persisted: " + error);
        FeatureChecks.Check(progress.Status == SponsorDeliverableStatus.Completed && ledger.Get(BudgetType.MARKETING) == before + media.Reward,
            "the completed deliverable credits its explicit native marketing wallet reward");
        FeatureChecks.Check(SponsorObligationsService.ReceiptCount(team, campaign.Terms.Id, media.Id, "credit") == 1,
            "the native ledger contains one idempotent sponsor receipt");

        File.WriteAllLines(Path.Combine(MessagePackStorage.PATH, TestRecord), new[]
        {
            team.Id,
            campaign.Terms.Id,
            media.Id,
            before.ToString(System.Globalization.CultureInfo.InvariantCulture),
            media.Reward.ToString(System.Globalization.CultureInfo.InvariantCulture)
        });
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Plugin.Logger.LogInfo("SPONSOR OBLIGATIONS RUNTIME CHECKS PASSED");
    }

    internal static void Reload()
    {
        RequireMarkedTestCopy();
        var data = File.ReadAllLines(Path.Combine(MessagePackStorage.PATH, TestRecord));
        if (data.Length != 5 || !long.TryParse(data[3], out var before) || !long.TryParse(data[4], out var reward))
            throw new InvalidOperationException("Sponsor obligation test receipt marker is invalid.");
        var team = DataTeams.Get(data[0]) ?? throw new InvalidOperationException("The test roster did not survive reload.");
        var campaign = SponsorObligationsService.ActiveCampaign(team, out var error)
            ?? throw new InvalidOperationException("The campaign did not survive reload: " + error);
        var progress = campaign.Progress.Single(item => item.ObligationId == data[2]);
        var ledger = DataFinances.LedgerOfUserSquad(team) ?? throw new InvalidOperationException("The native wallet did not survive reload.");
        var attendees = progress.ParticipantIds.Select(DataPlayers.Get).Where(player => player != null).Cast<DataPlayer>().ToArray();
        var beforeStatuses = attendees.Select(player => player.PhysicalStatus?.CurrentStatus).ToArray();
        FeatureChecks.Check(progress.Status == SponsorDeliverableStatus.Completed && progress.SettledCredit == reward,
            "completed sponsor terms and payout survive a fresh save reload");
        FeatureChecks.Check(ledger.Get(BudgetType.MARKETING) == before + reward &&
            SponsorObligationsService.ReceiptCount(team, data[1], data[2], "credit") == 1,
            "the reloaded wallet has one matching sponsor credit");

        _ = SponsorObligationsService.PerformActivity(team, data[2], attendees);
        FeatureChecks.Check(ledger.Get(BudgetType.MARKETING) == before + reward &&
            SponsorObligationsService.ReceiptCount(team, data[1], data[2], "credit") == 1,
            "replaying a saved completion neither credits twice nor posts a second receipt");
        FeatureChecks.Check(attendees.Select(player => player.PhysicalStatus?.CurrentStatus).SequenceEqual(beforeStatuses),
            "replaying a saved completion does not charge player availability again");
        SlotController.AutoSave();
        SaveWriter.WaitForPendingSave();
        Plugin.Logger.LogInfo("SPONSOR OBLIGATIONS RELOAD PASSED");
    }

    private static DateTime SelectFreeDate(DataTeam team)
    {
        var start = SponsorObligationsService.Today;
        for (var offset = 0; offset <= 14; offset++)
        {
            var date = start.AddDays(offset);
            var nativeDate = new Il2CppSystem.DateTime(date.Ticks);
            if (DataTournaments.GetTeamTournamentClashOnDate(team.Id, nativeDate) == DataTournaments.TournamentDateClash.None &&
                !BountyRuntime.HasScheduledMatch(team, date) && !MapRotationService.IsCampScheduled(team, date)) return date;
        }
        throw new InvalidOperationException("The isolated fixture has no free sponsor activity day in the next two weeks.");
    }

    private static DataPlayer[] ActiveStarters(DataTeam team)
    {
        var roster = team.GetMainSquadPlayers();
        if (roster == null) return Array.Empty<DataPlayer>();
        var result = new List<DataPlayer>();
        for (var index = 0; index < roster.Count; index++)
        {
            var player = roster[index];
            if (player?.PhysicalStatus?.CurrentStatus == PhysicalStatusType.Active && !string.IsNullOrWhiteSpace(player.Id))
                result.Add(player);
        }
        return result.ToArray();
    }

    private static void RequireMarkedTestCopy()
    {
        var marker = Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy");
        if (!Plugin.TestMode || !File.Exists(marker))
            throw new InvalidOperationException("Sponsor obligation runtime checks require a marked isolated test copy.");
    }
}
#endif
