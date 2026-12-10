using DualRoster.LanVisas;
using DualRoster.RegionalVrs;
using DualRoster.RosterRules;

var arrival = new DateTime(2028, 11, 28);
var deadline = VisaPolicy.Deadline(arrival);
var appliedOn = deadline.AddDays(-32);
void Check(bool invariant, string detail)
{
    if (!invariant) throw new InvalidOperationException(detail);
    Console.WriteLine($"PASS {detail}");
}

Check(deadline == new DateTime(2028, 11, 26), "document cutoff is relative to the team's arrival");
Check(VisaPolicy.Evaluate("Austin", "x", "USA", "United States", appliedOn, deadline) == null, "domestic players are unaffected");
Check(VisaPolicy.Evaluate("Austin", "x", null, "USA", appliedOn, deadline) == null, "unknown citizenship leaves the native roster eligible");
Check(VisaPolicy.Evaluate("Austin", "x", "Argentina", "Singapore", appliedOn, deadline) == null, "unmodeled destinations are unaffected");
var case1 = VisaPolicy.Evaluate("Austin", "x", "Argentina", "USA", appliedOn, deadline);
Check(case1 != null && case1 == VisaPolicy.Evaluate("Austin", "x", "ARG", "US", appliedOn, deadline), "country aliases and repeated loads produce identical cases");
Check(VisaPolicy.CaseKey("major", "main", deadline) != VisaPolicy.CaseKey("major", "academy", deadline), "main and academy decisions are independent");
Check(VisaPolicy.CaseKey("major", "main", deadline) != VisaPolicy.CaseKey("major", "main", deadline.AddDays(1)), "rescheduled case has a different key");
var sample = Enumerable.Range(0, 500)
    .Select(index => VisaPolicy.Evaluate("austin", index.ToString(), "Argentina", "US", appliedOn, deadline)!)
    .ToArray();
Check(sample.Any(item => item.ExpectedClearance == null) && sample.Any(item => !item.AtRisk), "some filings are refused and most early cases clear");
var late = sample.Where(item => item.ExpectedClearance != null).First();
Check(new VisaCase(late.PlayerId, deadline, deadline).AtRisk == false, "a permit issued on the cutoff is accepted");
Check(new VisaCase(late.PlayerId, deadline.AddDays(1), deadline).AtRisk, "a permit issued after the cutoff cannot be used");
var oneMissing = new VisaDecision(new[] { new VisaCase("c", null, deadline) }, "r1", reserveClears: true);
Check(oneMissing.HasRisk && !oneMissing.CanPlay("c") && oneMissing.CanPlay("d"), "the case affects only the named player");
Check(oneMissing.ActiveReserve(null) == null && oneMissing.ActiveReserve("r2") == null, "an unapproved or changed reserve cannot play");
var core = new[] { "a", "b", "c", "d", "e" };
Check(new DeclaredFive(core, oneMissing.ActiveReserve("r1")).Field(core, oneMissing.CanPlay)
    .SequenceEqual(new[] { "a", "b", "r1", "d", "e" }), "approved legal reserve takes only the missing slot");
Check(new DeclaredFive(core, null).Field(core, oneMissing.CanPlay).Length == 4, "the game receives a short lineup if no replacement is confirmed");
var confirmed = new VisaPlanRecord("test", deadline.AddDays(-10), "r1", deadline);
Check(confirmed.ReserveOn(deadline.AddDays(-1)) == null && confirmed.ReserveOn(deadline) == "r1",
    "recorded approvals do not take effect in earlier saved dates");
Check(!new VisaDecision(new[] { new VisaCase("c", null, deadline), new VisaCase("d", null, deadline) }, "r1", true)
    .CanAuthorizeReserve, "one reserve cannot resolve two players with visa problems");
Check(!new VisaDecision(new[] { new VisaCase("c", null, deadline) }, "r1", false)
    .CanAuthorizeReserve, "a reserve who also misses clearance cannot be confirmed");
Check(VisaPolicy.CaseKey("major", "main", deadline, core) ==
    VisaPolicy.CaseKey("major", "main", deadline, core.Reverse()), "lineup order cannot reroll a prior visa decision");
Check(VisaPolicy.CaseKey("major", "main", deadline, core) !=
    VisaPolicy.CaseKey("major", "main", deadline, new[] { "r1", "b", "c", "d", "e" }), "a new registered five needs a new decision");
Check(!VisaPolicy.IsConfirmedRefusal(new VisaCase("c", null, deadline), appliedOn, appliedOn.AddDays(9)) &&
    VisaPolicy.IsConfirmedRefusal(new VisaCase("c", null, deadline), appliedOn, appliedOn.AddDays(10)), "the organizer only treats reviewed refusals as final");
Check(!VisaPolicy.IsConfirmedRefusal(new VisaCase("c", deadline.AddDays(1), deadline), appliedOn, deadline),
    "a pending permit alone does not revoke an AI invitation before the draw");
Check(VisaPolicy.CanClearRoster(1, true) && !VisaPolicy.CanClearRoster(1, false) && !VisaPolicy.CanClearRoster(2, true),
    "an eligible reserve can cover exactly one refused starter");
var candidates = VrsRegions.All.SelectMany(region => Enumerable.Range(1, 25)
    .Select(rank => new RegionalRoster($"{region}-{rank}", $"{region}-{rank}", region, rank, core))).ToArray();
var plan = RegionalInvitePlan.Create(candidates, MajorRegionalQuotas.ForSeason(arrival))
    ?? throw new InvalidOperationException("The synthetic Major must have all regional places.");
var refusedSeat = plan.Initial.First(seat => seat.Stage == 3 && seat.Team.Region == VrsRegion.Europe);
var field = plan.Resolve(record => record.Id != refusedSeat.Team.Id)
    ?? throw new InvalidOperationException("The fixture must have a regional reserve.");
var replacement = field.Single(seat => !plan.Initial.Any(initial => initial.Team.Id == seat.Team.Id));
Check(field.Count == 32 && replacement.Stage == refusedSeat.Stage && replacement.Team.Region == refusedSeat.Team.Region,
    "an AI visa refusal is replaced by a ranked reserve in the same Major stage and region");
Check(plan.Resolve(record => record.Region != VrsRegion.Europe) == null && plan.Resolve(_ => true)?.Count == 32,
    "the normal field stays available if visa refusals exhaust a region");
