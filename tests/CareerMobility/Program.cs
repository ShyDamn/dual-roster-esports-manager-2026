using DualRoster.CareerMobility;

static void Expect(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine($"PASS {label}");
}

var defaults = CountryMobilityPolicy.Parse(CountryMobilityPolicy.DefaultRestrictions);
Expect(defaults.Restricts("Ukraine", "Russia"), "a Ukrainian applicant refuses new recruitment by a Russian club");
Expect(defaults.Restricts("Cyprus", "Turkey"), "a Cypriot applicant refuses new recruitment by a Turkish club");
Expect(defaults.Restricts(" ukr ", "Russian Federation") && defaults.Restricts("CYP", "Türkiye"),
    "native country spellings and equivalent short codes identify the same countries");
Expect(!defaults.Restricts("Russia", "Ukraine") && !defaults.Restricts("Turkey", "Cyprus"),
    "a directional rule never silently creates a reverse restriction");
Expect(!defaults.Restricts("Ukraine", "Poland") && !defaults.Restricts("Poland", "Russia"),
    "an unrelated pair stays subject to ordinary recruitment rules");
Expect(!defaults.Restricts(null, "Russia") && !defaults.Restricts("Ukraine", "") && !defaults.Restricts("Ukraine", "Ukraine"),
    "unassigned country values and domestic recruitment never trigger the policy");

var custom = CountryMobilityPolicy.Parse(" Sweden > Poland; broken; Poland > ; Poland > Poland; Sweden > Poland ");
Expect(custom.Restricts("Sweden", "Poland") && !custom.Restricts("Poland", "Sweden") && !custom.Restricts("Ukraine", "Russia"),
    "custom directional pairs replace the default and malformed or duplicate pairs do not alter it");
Expect(!CountryMobilityPolicy.Parse(null).Restricts("Ukraine", "Russia"), "an empty setting disables mobility restrictions");
