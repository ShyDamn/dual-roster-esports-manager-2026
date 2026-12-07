using DualRoster.RegionalVrs;
using R = DualRoster.RegionalVrs.VrsRegion;

Check(VrsRegions.ForLineup(["United States", "Brazil", "Canada", "France", "Germany"]) == R.Americas,
    "Citizenship decides the region across both Americas");
Check(VrsRegions.ForLineup(["Kazakhstan", "Israel", "Kyrgyzstan", "Russia", "Türkiye"]) == R.Europe,
    "Country exceptions follow published Valve regions");
Check(VrsRegions.ForLineup(["AU", "New Zealand", "Mongolia", "South Africa", "Brazil"]) == R.Asia,
    "Oceania is Asia and unassigned countries do not vote");
Check(VrsRegions.ForLineup(["Ukraine", "France", "Brazil", "AR", "China"]) == R.Europe,
    "A tie prefers Europe before Americas and Asia");
Check(VrsRegions.ForLineup(["France", "China", "AU", "BR", "Argentina"]) == R.Americas,
    "A tie between Americas and Asia prefers Americas");
Check(VrsRegions.ForLineup(["Unknown", "South Africa", "Unknown", "South Africa", "Unknown"]) == null,
    "Unknown citizenship is not assigned to a region");
var PolishFive = VrsRegions.ForLineup(["Poland", "Poland", "Poland", "Poland", "Poland"]);
var MongolianFive = VrsRegions.ForLineup(["Mongolia", "Mongolia", "Mongolia", "Mongolia", "Mongolia"]);
Check(PolishFive == R.Europe && MongolianFive == R.Asia,
    "Replacing all five Polish starters with Mongolian starters moves the live roster from Europe to Asia");
Check(VrsRegions.ForLineup(["Mongolia", "Mongolia", "Mongolia", "Kazakhstan", "Australia"]) == R.Asia,
    "Three Mongolians, one Kazakh and one Australian form an Asian VRS roster");

var standings = new[]
{
    new RegionalRoster("europe-a", "europe-a", R.Europe, 1, ["ea1", "ea2", "ea3", "ea4", "ea5"]),
    new RegionalRoster("asia-a", "asia-a", R.Asia, 2, ["aa1", "aa2", "aa3", "aa4", "aa5"]),
    new RegionalRoster("owned", "owned", PolishFive!.Value, 3, ["p1", "p2", "p3", "p4", "p5"]),
    new RegionalRoster("asia-b", "asia-b", R.Asia, 4, ["ab1", "ab2", "ab3", "ab4", "ab5"]),
};
var europeanRank = RegionalVrsPosition.Find("owned", standings);
var updatedStandings = standings.Select(team => team.Id == "owned" ? team with { Region = MongolianFive!.Value } : team);
var asianRank = RegionalVrsPosition.Find("owned", updatedStandings);
Check(europeanRank == new RegionalVrsPosition(R.Europe, 3, 2) &&
    asianRank == new RegionalVrsPosition(R.Asia, 3, 2),
    "The live team ranking changes region while world position remains sourced from the global VRS order");
Check(RegionalVrsPosition.Find("incomplete", standings) == null,
    "An incomplete or unranked team has no regional standing");

var regionPlans = new[] { R.Europe, R.Americas, R.Asia }.SelectMany(region =>
    Enumerable.Range(1, 20).Select(rank => new RegionalRoster(region + "-" + rank, region + "-" + rank, region,
        (int)region * 100 + rank, [$"p{rank}a", $"p{rank}b", $"p{rank}c", $"p{rank}d", $"p{rank}e"])));
var pool = regionPlans.Append(new RegionalRoster("academy", "academy", R.Europe, 2, ["a1", "a2", "a3", "a4", "a5"]))
    .Append(new RegionalRoster("foreign academy", "Europe-1", R.Europe, 3, ["b1", "b2", "b3", "b4", "b5"])).ToArray();
var cologne = MajorRegionalQuotas.ForSeason(new DateTime(2026, 6, 2));
var singapore = MajorRegionalQuotas.ForSeason(new DateTime(2026, 11, 24));
Check(cologne.For(R.Europe, 3) == 6 && cologne.For(R.Americas, 2) == 3 && cologne.For(R.Asia, 2) == 0,
    "Cologne has its published three regional stage allocations");
Check(singapore.For(R.Europe, 2) == 6 && singapore.For(R.Americas, 3) == 2 && singapore.For(R.Asia, 3) == 0,
    "Singapore does not receive a direct Asian Stage 3 slot");

var plan = RegionalInvitePlan.Create(pool, singapore) ?? throw new InvalidOperationException("Fixture did not fill the Major");
Check(plan.Initial.Count == 32 && plan.Initial.Count(seat => seat.Stage == 1) == 16 &&
    plan.Initial.Count(seat => seat.Stage == 2) == 8 && plan.Initial.Count(seat => seat.Stage == 3) == 8,
    "The native Major field is full and each stage receives its intended count");
Check(plan.Initial.Any(seat => seat.Team.Id == "Europe-1") && plan.Initial.Any(seat => seat.Team.Id == "academy") &&
    plan.Initial.All(seat => seat.Team.Id != "foreign academy"), "One owned club may field both rosters");
var replacement = plan.Resolve(team => team.Id != "academy") ?? throw new InvalidOperationException("Replacement failed");
var displaced = plan.Initial.Single(seat => seat.Team.Id == "academy");
Check(replacement.Count(seat => seat.Team.Region == displaced.Team.Region && seat.Stage == displaced.Stage) ==
    plan.Initial.Count(seat => seat.Team.Region == displaced.Team.Region && seat.Stage == displaced.Stage) &&
    replacement.All(seat => seat.Team.Id != "academy"), "A vacancy is filled within the same region and stage");
Check(plan.Resolve(team => team.Region != R.Asia) == null, "A missing region is not silently filled globally");
Check(RegionalInvitePlan.HasSameFive(displaced.Team, displaced.Team.Players.Reverse()) &&
    !RegionalInvitePlan.HasSameFive(displaced.Team, displaced.Team.Players.Take(4).Append("new")),
    "An invited Major roster must keep its exact five, regardless of order");
var earned = MajorRegionalQuotas.FromPrevious([R.Americas, R.Americas, R.Asia, R.Asia, R.Europe, R.Europe, R.Europe, R.Europe],
    [R.Americas, R.Asia, R.Asia, R.Europe, R.Europe, R.Europe, R.Europe, R.Europe]);
Check(earned?.For(R.Asia, 2) == 2 && earned.For(R.Americas, 3) == 1 && earned.For(R.Europe, 1) == 6,
    "The next simulated Major inherits earned stages and fixed Stage 1 slots");
Console.WriteLine("18 regional VRS checks passed.");

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    Console.WriteLine("PASS " + name);
}
