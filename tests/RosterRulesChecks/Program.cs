using DualRoster.RosterRules;

static void Check(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException(label);
    Console.WriteLine("PASS " + label);
}

static void Failure(RosterRuleFailure expected, RosterRuleFailure actual, string label) =>
    Check(expected == actual, $"{label}: expected {expected}, got {actual}");

var invited = new[] { "a", "b", "c", "d", "e" };
var retainedThree = new[] { "a", "b", "c", "x", "y" };
var retainedTwo = new[] { "a", "b", "x", "y", "z" };
var substitute = "sub";

var submission = new DeclaredFive(invited, substitute);
var normal = submission.Field(invited, _ => true);
Check(normal.SequenceEqual(invited), "the declared lineup keeps its five and playing order");
var temporary = submission.Field(invited, id => id != "b");
Check(temporary.SequenceEqual(new[] { "a", "sub", "c", "d", "e" }), "the named substitute fills the missing player's slot");
var chosenInSquad = submission.Field(new[] { "a", "b", "sub", "d", "e" }, _ => true);
Check(chosenInSquad.SequenceEqual(new[] { "a", "b", "sub", "d", "e" }), "the native squad can field its named substitute");
Check(submission.Field(new[] { "a", "b", "unregistered", "d", "e" }, _ => true).SequenceEqual(invited),
    "an undeclared new signing cannot silently replace a starter for this event");
Check(submission.Field(invited, id => id != "b" && id != "c").Length == 3,
    "two absences do not admit undeclared players");
Check(submission.Field(invited, id => id != "b" && id != substitute).Length == 4,
    "an unavailable substitute does not enter the native lineup");

Failure(RosterRuleFailure.None,
    RosterRulePolicy.ValidateSubmission(TournamentRosterMode.Disabled, null, null, null),
    "normal registration has no roster restrictions");
Failure(RosterRuleFailure.None,
    RosterRulePolicy.ValidateSubmission(TournamentRosterMode.DirectVrsSimulation, invited, retainedThree, substitute),
    "simulated direct invite accepts three of five invited players");
Failure(RosterRuleFailure.DirectInviteCoreNotRetained,
    RosterRulePolicy.ValidateSubmission(TournamentRosterMode.DirectVrsSimulation, invited, retainedTwo, substitute),
    "simulated direct invite rejects fewer than three retained players");
Failure(RosterRuleFailure.None,
    RosterRulePolicy.ValidateSubmission(TournamentRosterMode.MajorInvitedCore, invited, invited.Reverse().ToArray(), substitute),
    "Major accepts the same original five regardless of list order");
Failure(RosterRuleFailure.MajorCoreChanged,
    RosterRulePolicy.ValidateSubmission(TournamentRosterMode.MajorInvitedCore, invited, retainedThree, substitute),
    "Major rejects a changed original five");
Failure(RosterRuleFailure.SubstituteMustBeOutsideCore,
    RosterRulePolicy.ValidateSubmission(TournamentRosterMode.MajorInvitedCore, invited, invited, "a"),
    "named substitute cannot also be a core player");
Check(RosterRulePolicy.CanEditDraft(true, false, false), "unregistered entry can be edited before the deadline");
Check(!RosterRulePolicy.CanEditDraft(false, false, false), "deadline closes roster-rule editing");
Check(!RosterRulePolicy.CanEditDraft(true, true, false), "registered entry cannot be retrofitted");
Check(!RosterRulePolicy.CanEditDraft(true, false, true), "locked entry cannot be silently replaced");

Failure(RosterRuleFailure.None,
    RosterRulePolicy.ValidateMatchLineup(TournamentRosterMode.DirectVrsSimulation, invited, invited, substitute,
        new[] { "a", "b", "c", "d", substitute }, false),
    "direct invite may field the named substitute while retaining at least three core players");
Failure(RosterRuleFailure.CoreOfThreeNotFielded,
    RosterRulePolicy.ValidateMatchLineup(TournamentRosterMode.DirectVrsSimulation, invited, retainedThree, substitute,
        new[] { "a", "b", "x", "y", substitute }, false),
    "direct invite match rejects fewer than three invited players after one replacement");
Failure(RosterRuleFailure.MoreThanOneSubstitution,
    RosterRulePolicy.ValidateMatchLineup(TournamentRosterMode.DirectVrsSimulation, invited, invited, substitute,
        new[] { "a", "b", "c", substitute, "x" }, false),
    "a named substitute cannot mask multiple missing core players");
Failure(RosterRuleFailure.None,
    RosterRulePolicy.ValidateMatchLineup(TournamentRosterMode.MajorInvitedCore, invited, invited, substitute,
        new[] { "a", "b", "c", "d", substitute }, true),
    "Major match accepts one predeclared same-region replacement");
Failure(RosterRuleFailure.MajorSubstituteRegionChanged,
    RosterRulePolicy.ValidateMatchLineup(TournamentRosterMode.MajorInvitedCore, invited, invited, substitute,
        new[] { "a", "b", "c", "d", substitute }, false),
    "Major match rejects an unverified regional assignment");
Failure(RosterRuleFailure.MoreThanOneSubstitution,
    RosterRulePolicy.ValidateMatchLineup(TournamentRosterMode.MajorInvitedCore, invited, invited, substitute,
        new[] { "a", "b", "c", substitute, "x" }, true),
    "Major match rejects more than one core replacement");
Check(RosterRulePolicy.IsValidSubstitute(TournamentRosterMode.MajorInvitedCore, substitute, "France", "France"),
    "same-country Major substitute is conservatively safe");
Check(!RosterRulePolicy.IsValidSubstitute(TournamentRosterMode.MajorInvitedCore, substitute, "France", "Germany"),
    "different-country Major substitute needs separate regional verification");

var majorCoreRegions = new[]
{
    MajorVrsRegion.Europe, MajorVrsRegion.Europe, MajorVrsRegion.Americas,
    MajorVrsRegion.Americas, MajorVrsRegion.Asia
};
Check(MajorRegionalAssignment.Of(majorCoreRegions) == MajorVrsRegion.Europe,
    "Major regional tie resolves to Europe");
var allowedReplacements = majorCoreRegions.Select((_, index) =>
    RosterRulePolicy.IsValidSubstitute(TournamentRosterMode.MajorInvitedCore, substitute,
        majorCoreRegions, index, MajorVrsRegion.Asia, false)).ToArray();
Check(allowedReplacements.SequenceEqual(new[] { false, false, true, true, true }),
    "all five Major substitutions are checked against regional assignment");
Check(RosterRulePolicy.IsValidSubstitute(TournamentRosterMode.MajorInvitedCore, substitute,
        new[] { MajorVrsRegion.Europe, MajorVrsRegion.Unknown, MajorVrsRegion.Americas,
            MajorVrsRegion.Americas, MajorVrsRegion.Asia }, 1, MajorVrsRegion.Unknown, true),
    "unmapped Major region falls back to exact-country match");

var team = new FakeSquad("original-main", "original-full");
var replacement = "temporary-lineup";
using (new TemporarySquadScope<string>(team.Main, team.Full, replacement, value => team.Main = value, value => team.Full = value))
{
    Check(team.Main == replacement && team.Full == replacement, "temporary match lineup overrides both native squad lists");
}
Check(team.Main == "original-main" && team.Full == "original-full", "temporary match scope restores exact original squad references");

var failureTeam = new FakeSquad("before-main", "before-full");
try
{
    using var scope = new TemporarySquadScope<string>(failureTeam.Main, failureTeam.Full, replacement,
        value => failureTeam.Main = value,
        value => throw new IOException("simulated native setter failure"));
}
catch (InvalidOperationException) { }
Check(failureTeam.Main == "before-main" && failureTeam.Full == "before-full",
    "failed temporary override restores originals before propagating the error");

Console.WriteLine("ROSTER RULE CHECKS PASSED");

sealed class FakeSquad(string main, string full)
{
    public string Main { get; set; } = main;
    public string Full { get; set; } = full;
}
