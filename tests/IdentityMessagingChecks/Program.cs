using DualRoster.IdentityMessaging;

var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("FAIL " + name);
    Console.WriteLine("PASS " + name);
    checks++;
}

var aliases = IdentityNameRewriter.Create(new[]
{
    new IdentityTextAlias("Team Siprit", "Team Spirit"),
    new IdentityTextAlias("Siprit", "Spirit"),
    new IdentityTextAlias("Falcnoi Esports", "Falcons Esports"),
    new IdentityTextAlias("Falcnoi", "Falcons"),
    new IdentityTextAlias("dnok", "donk"),
    new IdentityTextAlias("Danil Kryshkovets", "Danil Kryshkovets"),
    new IdentityTextAlias("shared", "First Team"),
    new IdentityTextAlias("shared", "Second Team"),
    new IdentityTextAlias("Custom Club", "Real Club", IsCustom: true)
});

Check(aliases.Rewrite("Team Siprit qualified; Siprit won.") == "Team Spirit qualified; Spirit won.", "team full names and tags restore in normal mail prose");
Check(aliases.Rewrite("Falcnoi Esports signed dnok.") == "Falcons Esports signed donk.", "multiple distinct verified identities restore in one event message");
Check(aliases.Rewrite("<link=\"dnok\">dnok</link>") == "<link=\"dnok\">donk</link>", "rich-text display changes while link IDs remain byte-for-byte intact");
Check(aliases.Rewrite("<b>Team Siprit</b> and <color=#fff>dnok</color>") == "<b>Team Spirit</b> and <color=#fff>donk</color>", "markup tags stay intact and enclosed visible names restore");
Check(aliases.Rewrite("{dnok} [Team Siprit] <link=id>dnok</link>") == "{dnok} [Team Siprit] <link=id>donk</link>", "format placeholders and bracket tokens stay intact");
Check(aliases.Rewrite("mailto:dnok@example.com https://example.test/dnok dnok@example.com") == "mailto:dnok@example.com https://example.test/dnok dnok@example.com", "mail addresses and URLs are never rewritten");
Check(aliases.Rewrite("superdnok dnok_2 dnok.") == "superdnok dnok_2 donk.", "nickname matches require whole-token boundaries");
Check(aliases.Rewrite("DNOK and dnok") == "DNOK and donk", "matching is case-sensitive to the verified native value");
Check(aliases.Rewrite("shared Custom Club") == "shared Custom Club", "ambiguous and custom team names are excluded");
var customNameCollision = IdentityNameRewriter.Create(new[]
{
    new IdentityTextAlias("dnok", "donk"), new IdentityTextAlias("dnok", "dnok", IsCustom: true)
});
Check(customNameCollision.Rewrite("dnok") == "dnok", "a custom team's raw name reserves its exact token from another entity alias");
Check(aliases.Rewrite("No known identity") == "No known identity", "unmapped prose is preserved");
Check(aliases.ContainsVisible("<link=\"dnok\">donk</link>", "donk"), "visible-name check sees link text");
Check(!aliases.ContainsVisible("<link=\"dnok\">unknown</link>", "dnok"), "visible-name check ignores rich-text link IDs");
Check(!aliases.ContainsVisible("[dnok] mail@example.test", "dnok"), "visible-name check ignores placeholders and addresses");

Console.WriteLine($"{checks} identity messaging checks passed.");
