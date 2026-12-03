namespace DualRoster.SponsorObligations;

internal enum SponsorDeliverableKind
{
    MediaDay,
    Interview,
    JerseyExposure
}

internal enum SponsorDeliverableStatus
{
    Pending,
    Scheduled,
    Completed,
    Missed
}

internal sealed record SponsorDeliverableTerms(
    string Id,
    SponsorDeliverableKind Kind,
    DateTime DueOn,
    DateTime GraceEndsOn,
    int RequiredPlayers,
    int RequiredMatchDays,
    long Reward,
    long LatePenalty);

internal sealed record SponsorCampaignTerms(
    string Id,
    string TeamId,
    string SponsorName,
    bool UsesNativeSponsor,
    DateTime SignedOn,
    DateTime EndsOn,
    long MissedPenalty,
    long PenaltyCap,
    SponsorDeliverableTerms[] Obligations);

internal sealed record SponsorObligationProgress(
    string ObligationId,
    SponsorDeliverableStatus Status,
    DateTime? ScheduledOn,
    DateTime? CompletedOn,
    string[] ParticipantIds,
    SponsorExposureDay[] ExposureDays,
    long SettledCredit,
    long SettledPenalty)
{
    internal static SponsorObligationProgress Pending(string id) => new(
        id,
        SponsorDeliverableStatus.Pending,
        null,
        null,
        Array.Empty<string>(),
        Array.Empty<SponsorExposureDay>(),
        0,
        0);
}

internal sealed record SponsorExposureDay(DateTime Date, string TournamentId, string[] PlayerIds);

internal sealed record SponsorRosterEvidence(
    string[] ParticipantIds,
    SponsorExposureDay[] ExposureDays,
    bool OfficialMatchDay);

internal readonly record struct SponsorCompletionAssessment(
    bool Accepted,
    bool Late,
    long Credit,
    long Penalty,
    string Reason);

internal readonly record struct SponsorForecast(
    long ConditionalCredit,
    long MaximumPenalty,
    int ReservedRosterDays,
    int PendingDeliverables,
    string CampaignName,
    DateTime CampaignEndsOn);

internal static class SponsorObligationsPolicy
{
    private const int CampaignDays = 30;
    private const int GraceDays = 7;

    internal static SponsorCampaignTerms NewOffer(
        DateTime signedOn,
        string teamId = "preview",
        string sponsorName = "Northstar Gear",
        bool usesNativeSponsor = false)
    {
        if (string.IsNullOrWhiteSpace(teamId)) throw new ArgumentException("A roster id is required.", nameof(teamId));
        var cleanSponsor = new string((sponsorName ?? "").Where(character => !char.IsControl(character)).Take(80).ToArray()).Trim();
        if (cleanSponsor.Length == 0) cleanSponsor = "Northstar Gear";
        var start = signedOn.Date;
        var ends = start.AddDays(CampaignDays);
        var graceEnds = ends.AddDays(GraceDays);
        var id = Guid.NewGuid().ToString("N");
        return new SponsorCampaignTerms(
            id,
            teamId,
            cleanSponsor,
            usesNativeSponsor,
            start,
            ends,
            MissedPenalty: 1_000,
            PenaltyCap: 2_500,
            Obligations: new[]
            {
                new SponsorDeliverableTerms(id + "-media", SponsorDeliverableKind.MediaDay, start.AddDays(7), graceEnds, 3, 0, 8_000, 800),
                new SponsorDeliverableTerms(id + "-interview", SponsorDeliverableKind.Interview, start.AddDays(14), graceEnds, 1, 0, 6_000, 600),
                new SponsorDeliverableTerms(id + "-jersey", SponsorDeliverableKind.JerseyExposure, ends, graceEnds, 5, 3, 16_000, 1_600)
            });
    }

    internal static bool CanSchedule(
        SponsorCampaignTerms campaign,
        SponsorDeliverableTerms obligation,
        SponsorObligationProgress progress,
        DateTime date,
        bool tournamentDay,
        bool existingCommitment)
    {
        if (progress.Status is SponsorDeliverableStatus.Completed or SponsorDeliverableStatus.Missed) return false;
        if (obligation.Kind == SponsorDeliverableKind.JerseyExposure || !HasObligation(campaign, obligation)) return false;
        var day = date.Date;
        return day >= campaign.SignedOn.Date && day <= obligation.GraceEndsOn.Date
            && !tournamentDay && !existingCommitment;
    }

    internal static bool IsPersistableScheduleDate(
        SponsorCampaignTerms campaign,
        SponsorDeliverableTerms obligation,
        DateTime? scheduledOn)
    {
        if (scheduledOn == null) return true;
        if (!HasObligation(campaign, obligation) || obligation.Kind == SponsorDeliverableKind.JerseyExposure) return false;
        var day = scheduledOn.Value.Date;
        return scheduledOn.Value.TimeOfDay == TimeSpan.Zero &&
            day >= campaign.SignedOn.Date && day <= obligation.GraceEndsOn.Date;
    }

    internal static SponsorCompletionAssessment AssessCompletion(
        SponsorCampaignTerms campaign,
        SponsorDeliverableTerms obligation,
        SponsorObligationProgress progress,
        DateTime completedOn,
        SponsorRosterEvidence evidence,
        long penaltiesAlreadySettled = 0)
    {
        if (!HasObligation(campaign, obligation)) return Rejected("This deliverable is not part of the active contract.");
        if (progress.Status is SponsorDeliverableStatus.Completed or SponsorDeliverableStatus.Missed)
            return Rejected("This deliverable is already settled.");
        if (completedOn.Date > obligation.GraceEndsOn.Date)
            return Rejected("The delivery window has ended.");

        var uniquePlayers = evidence.ParticipantIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Count();
        var hasRequiredRoster = obligation.Kind == SponsorDeliverableKind.JerseyExposure
            ? evidence.ExposureDays.Count(day => UniquePlayers(day.PlayerIds) >= obligation.RequiredPlayers) >= obligation.RequiredMatchDays
            : uniquePlayers >= obligation.RequiredPlayers;
        if (!hasRequiredRoster)
            return Rejected("The required number of roster players did not take part.");
        if (obligation.RequiredMatchDays > 0 && !evidence.OfficialMatchDay)
            return Rejected("The required official match exposure has not been recorded.");

        var late = completedOn.Date > obligation.DueOn.Date;
        var remainingCap = Math.Max(0, campaign.PenaltyCap - Math.Max(0, penaltiesAlreadySettled));
        var deduction = late ? Math.Min(remainingCap, Math.Min(obligation.Reward, Math.Max(0, obligation.LatePenalty))) : 0;
        return new SponsorCompletionAssessment(true, late, obligation.Reward - deduction, deduction, "");
    }

    internal static long MissedPenalty(SponsorCampaignTerms campaign, long penaltiesAlreadySettled, long walletAvailable)
    {
        var remainingCap = Math.Max(0, campaign.PenaltyCap - Math.Max(0, penaltiesAlreadySettled));
        return Math.Min(remainingCap, Math.Min(Math.Max(0, campaign.MissedPenalty), Math.Max(0, walletAvailable)));
    }

    internal static SponsorForecast BuildForecast(
        SponsorCampaignTerms campaign,
        IEnumerable<SponsorObligationProgress> progress,
        DateTime start,
        int days)
    {
        if (days <= 0) return new SponsorForecast(0, 0, 0, 0, campaign.SponsorName, campaign.EndsOn);
        var end = start.Date.AddDays(Math.Min(days, 365));
        var states = progress.ToDictionary(item => item.ObligationId, StringComparer.Ordinal);
        var unresolved = campaign.Obligations.Where(item =>
            (!states.TryGetValue(item.Id, out var state) || state.Status is SponsorDeliverableStatus.Pending or SponsorDeliverableStatus.Scheduled)
            && item.DueOn.Date <= end).ToArray();
        var payable = unresolved.Where(item => item.GraceEndsOn.Date >= start.Date).ToArray();
        var reservedDays = unresolved
            .Where(item => item.Kind != SponsorDeliverableKind.JerseyExposure && states.TryGetValue(item.Id, out var state)
                && state.Status == SponsorDeliverableStatus.Scheduled && state.ScheduledOn != null
                && state.ScheduledOn.Value.Date >= start.Date && state.ScheduledOn.Value.Date <= end)
            .Select(item => states[item.Id].ScheduledOn!.Value.Date)
            .Distinct()
            .Count();
        var settledPenalty = states.Values
            .Where(state => state.Status is SponsorDeliverableStatus.Completed or SponsorDeliverableStatus.Missed)
            .Sum(state => Math.Max(0, state.SettledPenalty));
        var remainingCap = Math.Max(0, campaign.PenaltyCap - settledPenalty);
        var maximumMissPenalty = Math.Min(remainingCap, (long)unresolved.Length * Math.Max(0, campaign.MissedPenalty));
        return new SponsorForecast(
            payable.Sum(item => Math.Max(0, item.Reward)),
            maximumMissPenalty,
            reservedDays,
            unresolved.Length,
            campaign.SponsorName,
            campaign.EndsOn);
    }

    private static bool HasObligation(SponsorCampaignTerms campaign, SponsorDeliverableTerms obligation) =>
        campaign.Obligations.Any(item => item.Id == obligation.Id && item.Kind == obligation.Kind);

    private static int UniquePlayers(IEnumerable<string> playerIds) => playerIds
        .Where(id => !string.IsNullOrWhiteSpace(id))
        .Distinct(StringComparer.Ordinal)
        .Count();

    private static SponsorCompletionAssessment Rejected(string reason) => new(false, false, 0, 0, reason);
}
