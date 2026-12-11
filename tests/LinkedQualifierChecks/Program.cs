using DualRoster.CareerQualifiers;

static void Verify(bool result, string outcome)
{
    if (!result) throw new InvalidOperationException(outcome);
    Console.WriteLine(outcome);
}

var cups = EclSeason52.EuropeCups;
Verify(cups.Count == 14 && cups.Select(cup => cup.Key).Distinct().Count() == 14
    && cups[^1].FinalDay == new DateTime(2026, 12, 9)
    && EclSeason52.EuropeFinals.FinalDay == new DateTime(2026, 12, 18),
    "The European ECL calendar contains fourteen uniquely dated open cups and the regional finals.");

var fields = new Dictionary<string, QualifierCandidate>
{
    ["a"] = new("a", "a"),
    ["b"] = new("b", "b"),
    ["b-academy"] = new("b-academy", "b"),
    ["c"] = new("c", "c"),
    ["d"] = new("d", "d"),
    ["own-main"] = new("own-main", "own-main"),
    ["own-academy"] = new("own-academy", "own-academy"),
};
var results = new CupResult[]
{
    new("a", "c"),
    new("a", "b"),
    new("b", "d"),
    new("b-academy", "c"),
    new("own-main", null),
    new("own-academy", null),
    new(null, "d"),
};
var earned = QualifierSeatPolicy.EarnedSeats(results, fields);
Verify(earned.SequenceEqual(new[] { "a", "b", "own-main", "own-academy", "c" }),
    "Distinct winners stay ahead of runner-ups; AI organization duplicates collapse and the player's two rosters remain separate.");
Verify(QualifierSeatPolicy.EarnedSeats(results, fields).SequenceEqual(earned),
    "The same native results deterministically restore the same qualification seats.");

var field = QualifierSeatPolicy.FinalField(3, new[] { "own-academy", "b" },
    new[] { "a", "b-academy", "b", "own-academy", "d" }, fields);
Verify(field.SequenceEqual(new[] { "own-academy", "b", "a" }),
    "An earned seat stays ahead of ranked candidates and consumes a single slot.");
Verify(QualifierSeatPolicy.FinalField(2, new[] { "missing" }, new[] { "b-academy", "b", "d" }, fields)
    .SequenceEqual(new[] { "b-academy", "d" }), "Withdrawn seats are replaced from the same ranked pool without duplicates.");

AtlantaChecks.VerifyTopology(Verify);
