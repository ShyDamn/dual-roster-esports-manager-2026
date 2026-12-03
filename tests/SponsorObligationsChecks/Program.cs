using DualRoster.SponsorObligations;

var today = new DateTime(2027, 1, 1);
var campaign = SponsorObligationsPolicy.NewOffer(today);
Check(campaign.Obligations.Length == 3 && campaign.PenaltyCap > 0, "offer lists media, interview, jersey terms and a finite penalty cap");

var media = campaign.Obligations.Single(x => x.Kind == SponsorDeliverableKind.MediaDay);
var progress = SponsorObligationProgress.Pending(media.Id);
Check(SponsorObligationsPolicy.CanSchedule(campaign, media, progress, today.AddDays(2), false, false), "media day can reserve a free date in term");
Check(SponsorObligationsPolicy.CanSchedule(campaign, media, progress, today, false, false), "same-day delivery can be scheduled after acceptance");
Check(!SponsorObligationsPolicy.CanSchedule(campaign, media, progress, today.AddDays(2), true, false), "media day cannot displace a tournament day");
Check(!SponsorObligationsPolicy.CanSchedule(campaign, media, progress, today.AddDays(2), false, true), "a team date cannot be double-booked");
Check(SponsorObligationsPolicy.CanSchedule(campaign, media, progress, campaign.EndsOn.AddDays(1), false, false), "an overdue deliverable can be rescheduled during grace with a reduced payment");
Check(!SponsorObligationsPolicy.CanSchedule(campaign, media, progress, media.GraceEndsOn.AddDays(1), false, false), "a booking cannot exceed the grace period");
Check(SponsorObligationsPolicy.IsPersistableScheduleDate(campaign, media, today), "same-day bookings remain valid when persisted");
Check(SponsorObligationsPolicy.IsPersistableScheduleDate(campaign, media, campaign.EndsOn.AddDays(1)), "late reschedules remain valid when persisted through grace");
Check(!SponsorObligationsPolicy.IsPersistableScheduleDate(campaign, media, media.GraceEndsOn.AddDays(1)), "persisted bookings cannot exceed grace");
var shortMedia = SponsorObligationsPolicy.AssessCompletion(campaign, media, progress, today.AddDays(2), new SponsorRosterEvidence(new[] { "p1", "p2" }, Array.Empty<SponsorExposureDay>(), false));
Check(!shortMedia.Accepted, "media day needs the stated number of distinct roster players");
var onTime = SponsorObligationsPolicy.AssessCompletion(campaign, media, progress, today.AddDays(2), new SponsorRosterEvidence(new[] { "p1", "p2", "p2", "p3" }, Array.Empty<SponsorExposureDay>(), false));
Check(onTime.Accepted && onTime.Credit == media.Reward && onTime.Penalty == 0, "on-time media day earns its stated reward once");
Check(!SponsorObligationsPolicy.AssessCompletion(campaign, media, progress with { Status = SponsorDeliverableStatus.Completed }, today.AddDays(2), new SponsorRosterEvidence(new[] { "p1", "p2", "p3" }, Array.Empty<SponsorExposureDay>(), false)).Accepted,
    "a completed deliverable cannot settle twice");

var jersey = campaign.Obligations.Single(x => x.Kind == SponsorDeliverableKind.JerseyExposure);
Check(!SponsorObligationsPolicy.IsPersistableScheduleDate(campaign, jersey, today), "automatic match exposure cannot be manually scheduled");
var jerseyProgress = SponsorObligationProgress.Pending(jersey.Id);
var matchDays = Enumerable.Range(1, 3).Select(day => new SponsorExposureDay(today.AddDays(day), "event-" + day, new[] { "p1", "p2", "p3", "p4", "p5" })).ToArray();
Check(!SponsorObligationsPolicy.AssessCompletion(campaign, jersey, jerseyProgress, today.AddDays(4), new SponsorRosterEvidence(Array.Empty<string>(), matchDays, false)).Accepted,
    "jersey exposure needs a confirmed official match day");
Check(!SponsorObligationsPolicy.AssessCompletion(campaign, jersey, jerseyProgress, today.AddDays(4), new SponsorRosterEvidence(Array.Empty<string>(), matchDays.Take(2).ToArray(), true)).Accepted,
    "jersey exposure needs three distinct official match-days");
var incompleteRosters = Enumerable.Range(1, 3).Select(day => new SponsorExposureDay(today.AddDays(day), "event-" + day, new[] { "p1", "p2", "p3", "p4" })).ToArray();
Check(!SponsorObligationsPolicy.AssessCompletion(campaign, jersey, jerseyProgress, today.AddDays(4), new SponsorRosterEvidence(Array.Empty<string>(), incompleteRosters, true)).Accepted,
    "every counted match-day needs all five roster members");
var jerseyResult = SponsorObligationsPolicy.AssessCompletion(campaign, jersey, jerseyProgress, today.AddDays(4), new SponsorRosterEvidence(Array.Empty<string>(), matchDays, true));
Check(jerseyResult.Accepted && jerseyResult.Credit == jersey.Reward, "jersey exposure records the required roster and match count");

var late = SponsorObligationsPolicy.AssessCompletion(campaign, media, progress, media.DueOn.AddDays(1), new SponsorRosterEvidence(new[] { "p1", "p2", "p3" }, Array.Empty<SponsorExposureDay>(), false));
Check(late.Accepted && late.Credit == media.Reward - media.LatePenalty && late.Penalty == media.LatePenalty, "late delivery pays the explicit reduced amount");
var cappedLate = SponsorObligationsPolicy.AssessCompletion(campaign, media, progress, media.DueOn.AddDays(1), new SponsorRosterEvidence(new[] { "p1", "p2", "p3" }, Array.Empty<SponsorExposureDay>(), false), campaign.PenaltyCap - 50);
Check(cappedLate.Penalty == 50 && cappedLate.Credit == media.Reward - 50, "late deductions share the campaign-wide penalty cap");
var capped = SponsorObligationsPolicy.MissedPenalty(campaign, campaign.PenaltyCap - 50, 20_000);
Check(capped == 50, "missed-delivery penalty stops at contract cap");
Check(SponsorObligationsPolicy.MissedPenalty(campaign, 0, 100) <= 100, "missed-delivery debit cannot overdraw the native wallet");

var forecast = SponsorObligationsPolicy.BuildForecast(campaign, Array.Empty<SponsorObligationProgress>(), today, 90);
Check(forecast.ConditionalCredit == campaign.Obligations.Sum(x => x.Reward), "90-day forecast sums pending contractual rewards");
Check(forecast.ReservedRosterDays == 0 && forecast.MaximumPenalty == campaign.PenaltyCap, "forecast separates bookings from capped downside");
var expiredForecast = SponsorObligationsPolicy.BuildForecast(campaign, Array.Empty<SponsorObligationProgress>(), campaign.EndsOn.AddDays(8), 90);
Check(expiredForecast.ConditionalCredit == 0 && expiredForecast.MaximumPenalty == campaign.PenaltyCap,
    "expired unresolved terms show penalty exposure without fictitious payable rewards");

Console.WriteLine("Sponsor obligations checks passed.");

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException("FAIL " + message);
    Console.WriteLine("PASS " + message);
}
