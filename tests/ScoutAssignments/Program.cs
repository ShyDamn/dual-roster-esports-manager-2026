using DualRoster.ScoutAssignments;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

static bool SameCountry(string first, string second) =>
    string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

Check(ScoutAssignment.TryCreate("Poland", 0, 21, out var polishYouth),
    "Poland and an inclusive age limit of 21 form a valid assignment");
Check(polishYouth.Matches("poland", 21, SameCountry), "A 21-year-old Pole matches an under-22 assignment");
Check(!polishYouth.Matches("Poland", 22, SameCountry), "A 22-year-old Pole is outside the assignment");
Check(!polishYouth.Matches("Czechia", 19, SameCountry), "Age alone cannot admit a different nationality");
Check(!polishYouth.Matches(null, 20, SameCountry), "An unknown nationality cannot satisfy the selected country");
Check(!ScoutAssignment.TryCreate("Poland", 22, 21, out _), "Reversed age bounds are rejected");
Check(!ScoutAssignment.TryCreate("Poland\nOther", 0, 21, out _), "A multi-line country is rejected");
Check(ScoutAssignment.TryCreate(null, 18, 21, out var ageOnly) &&
      ageOnly.Matches("Denmark", 18, SameCountry) && !ageOnly.Matches("Poland", 17, SameCountry),
    "A country-free assignment respects both age bounds");
Check(ScoutAssignment.Unrestricted.Matches(null, 0, SameCountry), "The default preserves unrestricted scouting");

var directory = Path.Combine(Path.GetTempPath(), "DualRoster-scout-" + Guid.NewGuid().ToString("N"));
var firstCareer = Path.Combine(directory, "88197", "DualRoster", "scout-assignment-17.txt");
var secondCareer = Path.Combine(directory, "88198", "DualRoster", "scout-assignment-17.txt");
try
{
    ScoutAssignmentFile.Save(firstCareer, polishYouth);
    Check(ScoutAssignmentFile.Load(firstCareer) == polishYouth &&
          ScoutAssignmentFile.Load(secondCareer) == ScoutAssignment.Unrestricted,
        "A saved assignment reloads only in the selected career");
    ScoutAssignmentFile.Save(firstCareer, ageOnly);
    Check(ScoutAssignmentFile.Load(firstCareer) == ageOnly, "A new assignment replaces the previous one");
    ScoutAssignmentFile.Save(firstCareer, ScoutAssignment.Unrestricted);
    Check(ScoutAssignmentFile.Load(firstCareer) == ScoutAssignment.Unrestricted, "Clearing restores native scouting");
    File.WriteAllText(firstCareer, "bad format");
    Check(ScoutAssignmentFile.Load(firstCareer) == ScoutAssignment.Unrestricted, "A malformed sidecar preserves native scouting");
}
finally
{
    foreach (var file in new[] { firstCareer, secondCareer })
        if (File.Exists(file)) File.Delete(file);
}
