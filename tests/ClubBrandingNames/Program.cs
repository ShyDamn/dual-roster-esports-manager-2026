using DualRoster.ClubBranding;
using DualRoster.IdentityMessaging;

var valid = ClubNamePolicy.Normalize("  Z\u0307o\u0301łta Strzała  ", "  ŻS  ");
Check(valid.Problem == ClubNameProblem.None && valid.FullName == "Żółta Strzała" && valid.ShortName == "ŻS",
    "local characters are preserved and names are normalized");
Check(ClubNamePolicy.Normalize("Zespół", " ").Problem == ClubNameProblem.ShortNameRequired,
    "a short name is required");
Check(ClubNamePolicy.Normalize("<b>Test</b>", "T").Problem == ClubNameProblem.InvalidText,
    "a team name cannot enter rich text as markup");
Check(ClubNamePolicy.Normalize("Zespół", "T\n").Problem == ClubNameProblem.InvalidText,
    "a control character cannot pass through trimming");
Check(ClubNamePolicy.Normalize(new string('a', ClubNamePolicy.MaxFullNameLength + 1), "TAG").Problem == ClubNameProblem.FullNameTooLong,
    "the full name respects the stored alias limit");
Check(ClubNamePolicy.IsTitleTaken("  zespół  ", new[] { "ZESPÓŁ" }),
    "a name matching another club is detected regardless of letter case");

var rewriter = IdentityNameRewriter.Create(new IdentityTextAlias[]
{
    new("Team Siprit", "Team Siprit Rebels"),
    new("Team Siprit Academy", "Team Spirit Academy"),
    new("Team Siprit Rebels", "Team Siprit Rebels", IsCustom: true),
    new("Phantom Esports", "Team Siprit Rebels"),
    new("Obsolete Club", "Team Spirit Academy"),
    new("Obsolete Club", "Team Siprit Rebels")
});
Check(rewriter.Rewrite("Team Siprit Rebels / Team Siprit Academy") == "Team Siprit Rebels / Team Spirit Academy",
    "the chosen name and other clubs survive overlapping aliases");
Check(rewriter.Rewrite("<link=\"team:Phantom\">Phantom Esports</link>") ==
    "<link=\"team:Phantom\">Team Siprit Rebels</link>",
    "historical visible names update while the native ID remains in the link");
Check(rewriter.Rewrite("Obsolete Club") == "Obsolete Club",
    "an ambiguous historical team name is not assigned to another club");
Console.WriteLine("Nine club name policy and identity checks passed.");

static void Check(bool expected, string message)
{
    if (!expected) throw new InvalidOperationException(message);
}
