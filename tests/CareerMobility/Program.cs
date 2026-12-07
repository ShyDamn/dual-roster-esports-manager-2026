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

var varied = CountryMobilityPolicy.Parse(CountryMobilityPolicy.DefaultRestrictions,
    CountryMobilityPolicy.DefaultModerate, CountryMobilityPolicy.DefaultHigh, CountryMobilityPolicy.DefaultSevere);
Expect(varied.Barrier("Belarus", "Lithuania") == MobilityBarrier.Moderate &&
    varied.Barrier("Russia", "Poland") == MobilityBarrier.High,
    "the two relocation barriers have independent strengths");
Expect(varied.Barrier("Russia", "Latvia") == MobilityBarrier.High &&
    varied.Barrier("Turkey", "Cyprus") == MobilityBarrier.High &&
    varied.Barrier("Belarus", "Latvia") == MobilityBarrier.High &&
    varied.Barrier("Pakistan", "India") == MobilityBarrier.High &&
    varied.Barrier("Russia", "Czechia") == MobilityBarrier.Severe &&
    varied.Barrier("Belarus", "Czech Republic") == MobilityBarrier.Severe,
    "the career defaults include high and severe new relocation routes");
Expect(varied.Barrier("Lithuania", "Belarus") == MobilityBarrier.None &&
    varied.Barrier("Poland", "Russia") == MobilityBarrier.None &&
    varied.Barrier("India", "Pakistan") == MobilityBarrier.None,
    "relocation friction is directional");
Expect(varied.Barrier("BLR", "LT") == MobilityBarrier.Moderate && varied.Barrier("RU", "PL") == MobilityBarrier.High,
    "the new presets accept equivalent source and destination country codes");
Expect(varied.Barrier("RUS", "LVA") == MobilityBarrier.High &&
    varied.Barrier("TUR", "CY") == MobilityBarrier.High &&
    varied.Barrier("BLR", "Latvia") == MobilityBarrier.High &&
    varied.Barrier("RUS", "Czech Republic") == MobilityBarrier.Severe &&
    varied.Barrier("PAK", "IND") == MobilityBarrier.High,
    "new aliases resolve configured mobility routes");
Expect(!varied.Restricts("Russia", "Poland") && !varied.Restricts("Belarus", "Lithuania") &&
    varied.Restricts("Ukraine", "Russia"), "a relocation barrier allows negotiations while a refusal still blocks them");
Expect(CountryMobilityPolicy.Parse("Ukraine > Russia", "Ukraine > Russia; Belarus > Lithuania", "Belarus > Lithuania")
    .Barrier("Ukraine", "Russia") == MobilityBarrier.Refusal &&
    CountryMobilityPolicy.Parse("", "Belarus > Lithuania", "Belarus > Lithuania")
    .Barrier("Belarus", "Lithuania") == MobilityBarrier.High &&
    CountryMobilityPolicy.Parse("", "Ukraine > Russia", "Ukraine > Russia", "Ukraine > Russia")
    .Barrier("Ukraine", "Russia") == MobilityBarrier.Severe,
    "the strongest configured barrier wins overlaps");
var migratedOverrides = CountryMobilityPolicy.Parse(
    "Sweden > Norway", "Belarus > Lithuania", "Russia > Poland", CountryMobilityPolicy.DefaultSevere);
Expect(migratedOverrides.Restricts("Sweden", "Norway") &&
    migratedOverrides.Barrier("Belarus", "Lithuania") == MobilityBarrier.Moderate &&
    migratedOverrides.Barrier("Russia", "Poland") == MobilityBarrier.High &&
    migratedOverrides.Barrier("Russia", "Czechia") == MobilityBarrier.Severe &&
    !migratedOverrides.Restricts("Ukraine", "Russia"),
    "adding the severe setting preserves saved overrides for the existing restriction levels");
Expect(CountryMobilityPolicy.MigrateLegacyDefault(CountryMobilityPolicy.LegacyDefaultRestrictions,
        CountryMobilityPolicy.LegacyDefaultRestrictions, CountryMobilityPolicy.DefaultRestrictions) ==
        CountryMobilityPolicy.DefaultRestrictions &&
    CountryMobilityPolicy.MigrateLegacyDefault(CountryMobilityPolicy.LegacyDefaultModerate,
        CountryMobilityPolicy.LegacyDefaultModerate, CountryMobilityPolicy.DefaultModerate) ==
        CountryMobilityPolicy.DefaultModerate &&
    CountryMobilityPolicy.MigrateLegacyDefault(CountryMobilityPolicy.LegacyDefaultHigh,
        CountryMobilityPolicy.LegacyDefaultHigh, CountryMobilityPolicy.DefaultHigh) ==
        CountryMobilityPolicy.DefaultHigh &&
    CountryMobilityPolicy.MigrateLegacyDefault("Sweden > Norway", CountryMobilityPolicy.LegacyDefaultHigh,
        CountryMobilityPolicy.DefaultHigh) ==
        "Sweden > Norway" &&
    CountryMobilityPolicy.MigrateLegacyDefault("", CountryMobilityPolicy.LegacyDefaultHigh,
        CountryMobilityPolicy.DefaultHigh) == "" &&
    CountryMobilityPolicy.MigrateLegacyDefault(null, CountryMobilityPolicy.LegacyDefaultHigh,
        CountryMobilityPolicy.DefaultHigh) ==
        CountryMobilityPolicy.DefaultHigh,
    "exact legacy defaults migrate while custom, empty, and missing config values retain distinct behavior");
Expect(CountryMobilityPolicy.NegotiationWage(1200, MobilityBarrier.None) == 1200 &&
    CountryMobilityPolicy.NegotiationWage(1200, MobilityBarrier.Moderate) == 1320 &&
    CountryMobilityPolicy.NegotiationWage(1200, MobilityBarrier.High) == 1500 &&
    CountryMobilityPolicy.NegotiationWage(1200, MobilityBarrier.Severe) == 1680,
    "moderate, high, and severe barriers raise native wage references by ten, twenty-five, and forty percent");
Expect(CountryMobilityPolicy.NegotiationWage(1201, MobilityBarrier.Moderate) == 1322 &&
    CountryMobilityPolicy.NegotiationWage(int.MaxValue, MobilityBarrier.High) == int.MaxValue &&
    CountryMobilityPolicy.NegotiationWage(1201, MobilityBarrier.Severe) == 1682 &&
    CountryMobilityPolicy.NegotiationWage(int.MaxValue, MobilityBarrier.Severe) == int.MaxValue &&
    CountryMobilityPolicy.NegotiationWage(0, MobilityBarrier.High) == 0,
    "wage friction rounds up without overflowing or inventing missing salary data");
