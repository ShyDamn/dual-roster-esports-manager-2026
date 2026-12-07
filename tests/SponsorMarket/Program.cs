using DualRoster.SponsorMarket;

using var stream = typeof(SponsorIdentityCatalog).Assembly.GetManifestResourceStream("DualRoster.SponsorMarket.Identities.tsv")
    ?? throw new InvalidOperationException("The production sponsor catalog was not linked.");
using var reader = new StreamReader(stream);
var catalog = new SponsorIdentityCatalog(reader);

Check(catalog.Find("30", "StilSeries") is { Name: "SteelSeries", Country: "Denmark" }, "restores SteelSeries");
Check(catalog.Find("31", "Corseir") is { Name: "CORSAIR" }, "restores CORSAIR");
Check(catalog.Find("375", "LOT") is { Name: "LOT Polish Airlines", Country: "Poland" }, "identifies LOT as Polish");
Check(catalog.Find("312", "Tymbark") is { Country: "Poland" }, "identifies Tymbark as Polish");
Check(catalog.Find("194", "EzBet") is { Name: "GG.BET", Country: "" }, "restores GG.BET without assigning an unverified country");
Check(catalog.Find("210", "Sportsbat") is { Country: "Australia" }, "repairs a foreign brand tagged Poland in the original save");
Check(catalog.Find("375", "Local airline") is null, "keeps unrelated custom sponsors with reused numeric IDs");
Check(catalog.Find("375", "LOT Polish Airlines") is { Country: "Poland" }, "recognizes an already migrated sponsor after reload");
Check(catalog.Find("9001", "LOT") is null, "does not transform an unrelated ID based on the display name alone");

static void Check(bool success, string message)
{
    if (!success) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}
