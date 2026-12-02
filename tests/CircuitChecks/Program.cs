using DualRoster.Circuit;

var checks = 0;
void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("FAIL " + label);
    Console.WriteLine("PASS " + label);
    checks++;
}

var clubs = new[]
{
    new CircuitClub("a", "A"), new CircuitClub("b", "B"),
    new CircuitClub("c", "C"), new CircuitClub("d", "D"),
    new CircuitClub("skip", "Skip"), new CircuitClub("late", "Late")
};
var events = new[]
{
    new CircuitEvent(2026, "major", 14, new[]
    {
        new CircuitClubEventResult("a", true, true, 1000),
        new CircuitClubEventResult("b", true, true, 800),
        new CircuitClubEventResult("c", true, true, 600),
        new CircuitClubEventResult("d", true, true, 400),
        new CircuitClubEventResult("skip", true, false, 0)
    }),
    new CircuitEvent(2026, "tier1", 12, new[]
    {
        new CircuitClubEventResult("a", true, true, 900),
        new CircuitClubEventResult("c", true, true, 700)
    }),
    new CircuitEvent(2026, "tier2", 8, new[]
    {
        new CircuitClubEventResult("a", true, true, 500),
        new CircuitClubEventResult("b", true, true, 300),
        new CircuitClubEventResult("skip", true, true, 100)
    }),
    new CircuitEvent(2026, "closed-qualifier", 8, new[]
    {
        new CircuitClubEventResult("skip", true, false, 0),
        new CircuitClubEventResult("skip", true, false, 0)
    }),
    new CircuitEvent(2026, "closed-qualifier-2", 8, new[]
    {
        new CircuitClubEventResult("skip", true, false, 0)
    }),
    new CircuitEvent(2025, "old-season", 14, new[]
    {
        new CircuitClubEventResult("late", true, true, 900000)
    }),
    new CircuitEvent(2027, "next-season", 14, new[]
    {
        new CircuitClubEventResult("late", true, true, 900000)
    })
};

var season = CircuitIncentivePolicy.Build(2026, clubs, events, allocation: 1_000);
var a = season.Standings.Single(x => x.ClubId == "a");
var b = season.Standings.Single(x => x.ClubId == "b");
var c = season.Standings.Single(x => x.ClubId == "c");
var skip = season.Standings.Single(x => x.ClubId == "skip");
var late = season.Standings.Single(x => x.ClubId == "late");
Check(a.EventsAttended == 3 && a.ViewershipPoints == 34m && a.ContributionPoints == 102m,
    "viewership rank points are multiplied by unique events attended");
Check(b.EventsAttended == 2 && b.ViewershipPoints == 22m && b.ContributionPoints == 44m,
    "event tier and audience rank determine points per club");
Check(skip.EventsSkipped == 3 && !skip.Eligible && skip.Payout == 0,
    "three missed invited events remove a club from payout eligibility");
Check(late.EventsAttended == 0 && late.ViewershipPoints == 0,
    "events outside the selected season do not change its result");
Check(season.Distributed + season.Forfeited == 1_000 && season.Standings.Sum(x => x.Payout) == season.Distributed,
    "provisional shares forfeited by ineligible top-16 clubs are withheld from the payout pool");
Check(season.Standings.Count(x => x.AwardRank.HasValue) == 4 && season.Standings.Any(x => x.ClubId == "a" && x.AwardRank == 1),
    "only clubs with positive contribution enter the award ranking");

var skips = new[] { new CircuitClub("eligible", "Eligible"), new CircuitClub("out", "Out") };
var skipEvents = new List<CircuitEvent>();
skipEvents.Add(new CircuitEvent(2026, "attended", 12, new[]
{
    new CircuitClubEventResult("eligible", true, true, 700),
    new CircuitClubEventResult("out", true, true, 600)
}));
for (var i = 0; i < 2; i++)
    skipEvents.Add(new CircuitEvent(2026, "skip-" + i, 12, new[]
    {
        new CircuitClubEventResult("eligible", true, false, 0)
    }));
for (var i = 0; i < 3; i++)
    skipEvents.Add(new CircuitEvent(2026, "out-skip-" + i, 12, new[]
    {
        new CircuitClubEventResult("out", true, false, 0)
    }));
var skipSeason = CircuitIncentivePolicy.Build(2026, skips, skipEvents, allocation: 100);
Check(skipSeason.Standings.Single(x => x.ClubId == "eligible").Eligible,
    "two missed invitations remain within the annual skip allowance");
Check(!skipSeason.Standings.Single(x => x.ClubId == "out").Eligible,
    "the third missed invitation exceeds the annual skip allowance");

var rollingClubs = new[] { new CircuitClub("three", "Three"), new CircuitClub("four", "Four") };
var rollingEvents = new List<CircuitEvent>
{
    new(2025, "old-three", 12, new[] { new CircuitClubEventResult("three", true, false, 0) }),
    new(2025, "old-four-a", 12, new[] { new CircuitClubEventResult("four", true, false, 0) }),
    new(2025, "old-four-b", 12, new[] { new CircuitClubEventResult("four", true, false, 0) }),
    new(2026, "attend", 12, new[]
    {
        new CircuitClubEventResult("three", true, true, 900),
        new CircuitClubEventResult("four", true, true, 800)
    }),
    new(2026, "current-three-a", 12, new[] { new CircuitClubEventResult("three", true, false, 0) }),
    new(2026, "current-three-b", 12, new[] { new CircuitClubEventResult("three", true, false, 0) }),
    new(2026, "current-four-a", 12, new[] { new CircuitClubEventResult("four", true, false, 0) }),
    new(2026, "current-four-b", 12, new[] { new CircuitClubEventResult("four", true, false, 0) })
};
var rollingSeason = CircuitIncentivePolicy.Build(2026, rollingClubs, rollingEvents, allocation: 100);
Check(rollingSeason.RollingDeclineLimit == 3 && rollingSeason.Standings.Single(x => x.ClubId == "three").Eligible,
    "three known declines across two seasons remain eligible when no Major is present");
Check(!rollingSeason.Standings.Single(x => x.ClubId == "four").Eligible,
    "four known declines exceed the standard two-year allowance");

var majorClubs = new[] { new CircuitClub("major-two", "Major Two"), new CircuitClub("major-three", "Major Three") };
var majorEvents = new[]
{
    new CircuitEvent(2025, "major-2025", 14, new[]
    {
        new CircuitClubEventResult("major-two", true, false, 0),
        new CircuitClubEventResult("major-three", true, false, 0)
    }, isMajor: true),
    new CircuitEvent(2026, "major-attend", 12, new[]
    {
        new CircuitClubEventResult("major-two", true, true, 900),
        new CircuitClubEventResult("major-three", true, true, 800)
    }),
    new CircuitEvent(2026, "major-two-decline", 12, new[] { new CircuitClubEventResult("major-two", true, false, 0) }),
    new CircuitEvent(2026, "major-three-decline-a", 12, new[] { new CircuitClubEventResult("major-three", true, false, 0) }),
    new CircuitEvent(2026, "major-three-decline-b", 12, new[] { new CircuitClubEventResult("major-three", true, false, 0) })
};
var majorSeason = CircuitIncentivePolicy.Build(2026, majorClubs, majorEvents, allocation: 100);
Check(majorSeason.RollingDeclineLimit == 2 && majorSeason.Standings.Single(x => x.ClubId == "major-two").Eligible,
    "a Major in the two-season window reduces the rolling allowance to two declines");
Check(!majorSeason.Standings.Single(x => x.ClubId == "major-three").Eligible,
    "three declines in a Major window remove the club from eligibility");

var manyClubs = Enumerable.Range(0, 20).Select(i => new CircuitClub($"club-{i:00}", $"Club {i:00}")).ToArray();
var broad = CircuitIncentivePolicy.Build(2026, manyClubs, new[]
{
    new CircuitEvent(2026, "wide", 12, manyClubs.Select((club, i) =>
        new CircuitClubEventResult(club.Id, true, true, 10_000 - i * 100)).ToArray()),
    new CircuitEvent(2026, "second-wide", 14, manyClubs.Skip(8).Select((club, i) =>
        new CircuitClubEventResult(club.Id, true, true, 12_000 - i * 100)).ToArray())
}, allocation: 1_000);
Check(broad.Standings.Count(x => x.AwardRank.HasValue) == CircuitIncentivePolicy.AwardLimit,
    "the award table is capped at sixteen clubs");
Check(broad.Distributed == 1_000 && broad.Standings.Sum(x => x.Payout) == 1_000,
    "sixteen selected clubs share the pool without losing rounded currency");
Check(broad.Forfeited == 0, "the full fund remains available when every provisional top-16 club qualifies");

var provisionalClubs = manyClubs.Take(17).ToArray();
var provisionalEvents = new List<CircuitEvent>
{
    new(2026, "provisional-a", 12, provisionalClubs.Select((club, i) =>
        new CircuitClubEventResult(club.Id, true, true, 20_000 - i * 100)).ToArray()),
    new(2026, "provisional-b", 14, new[] { provisionalClubs[0] }.Concat(provisionalClubs.Skip(5).Take(11))
        .Select((club, i) => new CircuitClubEventResult(club.Id, true, true, 30_000 - i * 100)).ToArray()),
    new(2026, "provisional-c", 14, provisionalClubs.Skip(5).Select((club, i) =>
        new CircuitClubEventResult(club.Id, true, true, 30_000 - i * 100)).ToArray())
};
for (var i = 0; i < 3; i++)
    provisionalEvents.Add(new CircuitEvent(2026, "provisional-drop-" + i, 12, new[]
    {
        new CircuitClubEventResult("club-00", true, false, 0)
    }));
var provisionalSeason = CircuitIncentivePolicy.Build(2026, provisionalClubs, provisionalEvents, allocation: 1_000);
Check(!provisionalSeason.Standings.Single(x => x.ClubId == "club-00").AwardRank.HasValue &&
    provisionalSeason.Standings.Single(x => x.ClubId == "club-04").AwardRank == CircuitIncentivePolicy.AwardLimit,
    "removing an ineligible provisional winner lets the next eligible club enter the final top sixteen");
Check(provisionalSeason.Forfeited > 0 && provisionalSeason.Distributed + provisionalSeason.Forfeited == 1_000,
    "the excluded winner's provisional share reduces the distributable fund");

Check(CircuitIncentivePolicy.IsPayoutWindow(new DateTime(2027, 1, 1), 2026), "payout window opens on January 1");
Check(CircuitIncentivePolicy.IsPayoutWindow(new DateTime(2027, 3, 31), 2026), "payout window includes March 31");
Check(!CircuitIncentivePolicy.IsPayoutWindow(new DateTime(2027, 4, 1), 2026), "payout window expires after March 31");
Check(!CircuitIncentivePolicy.IsPayoutWindow(new DateTime(2027, 1, 1), 2027), "current season is never paid before the next calendar year");

var tag = CircuitIncentivePolicy.ReceiptTag(2026);
var transactions = new[]
{
    new CircuitTransaction("Annual bonus", true, 12),
    new CircuitTransaction(tag + " annual bonus", false, 100),
    new CircuitTransaction(CircuitIncentivePolicy.ReceiptTag(2025), true, 50),
    new CircuitTransaction(tag + " paid", true, 321)
};
Check(CircuitIncentivePolicy.HasReceipt(2026, transactions), "matching native year-bonus receipt makes payment idempotent");
Check(CircuitIncentivePolicy.ReceiptAmount(2026, transactions) == 321, "receipt lookup returns the recorded native amount");
Check(!CircuitIncentivePolicy.HasReceipt(2024, transactions), "unrelated annual bonuses do not suppress another season");

Console.WriteLine($"{checks} circuit incentive checks passed.");
