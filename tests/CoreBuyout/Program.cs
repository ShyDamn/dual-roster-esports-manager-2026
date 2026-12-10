using DualRoster.CoreBuyout;

var choices = new BuyoutCandidate[] { new("a", 90), new("b", 20), new("c", 30), new("d", 40), new("e", 10) };
IReadOnlyList<string>[] snapshots = { new[] { "a", "b", "c", "d", "historical" }, new[] { "a", "b", "e", "older", "fifth" } };

Check(CoreBuyoutSelection.Recommended(choices, snapshots).SequenceEqual(new[] { "b", "c", "d" }),
    "The lowest-cost available trio comes from a common VRS lineup.");
Check(CoreBuyoutSelection.Retained(new[] { "b", "c", "e" }, snapshots) == 2,
    "Players split across multiple historical lineups cannot be combined into a ranked core.");
Check(CoreBuyoutSelection.Retained(new[] { "a", "a", "b" }, snapshots) == 2,
    "Duplicate IDs cannot create a core.");
Check(CoreBuyoutSelection.Recommended(choices[..2], snapshots).Length == 0,
    "The default remains untouched when three players of a common core cannot be bought.");

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine($"PASS {message}");
}
