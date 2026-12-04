using DualRoster;

const string headers = "Id;Nick;Name;Surname;Birthdate;Country;Team;Role1;FromFaceIt;Retired;HLTV;Faceit;Gender;Earnings;CreatedBy;Skill;Potential;AWP;Rifle;Pistol;Reaction;Tactic;Leader;Creativity;Teamwork;Conflict;Morale;Loyalty;Grenades;Clutch;PR;Productivity;Stress Resistance;Perception;Health;Strength;Endurance;Bio\r\n";
const string teams = "Nick;Academy\r\nSpirit;Spirit Academy\r\nSpirit Academy;\r\nBESTIA;BESTIA Academy\r\nBESTIA Academy;\r\nNuclear TigeRES;Young TigeRES\r\nYoung TigeRES;\r\n";
var players = headers +
    Team("Spirit Academy", "VILBy", "s1nside", "Kiryasoo", "Netrix") +
    Team("BESTIA Academy", "Jotag3", "F4QQ", "Lekzi", "agt") +
    Record("busan-;busan-;;;;Argentina;;Rifler;1") +
    Record("sol;sol;Kirill;Simagin;08.08.2001;Russia;Young TigeRES;In-game leader") +
    Team("Young TigeRES", "Gashhhi4", "z3ndy", "motya") +
    Record("other;other", "\"Own text; and a \"\"quote\"\".\r\nSecond line.\"");
var delta = WorkshopRosterDelta.Load();
var patched = delta.Apply(teams, players, out var applied);
Check(applied.Count == 3, "three matching original academies are updated");
Check(patched.Contains("Tresh;Tresh;Artem;Mironov;01.01.2008;Russia;Spirit Academy;Rifler;"), "Spirit receives Tresh");
Check(patched.Contains("busan-;busan;Jeronimo;Gonzalez;01.01.2007;Argentina;BESTIA Academy;Rifler;"), "BESTIA uses existing busan ID");
Check(patched.Contains("sol;solb;Kirill;Simagin;") && patched.Contains("c0ldzy;c0ldzy;Matvey;Zarubin;18.01.2009;Russia;Young TigeRES;AWPer;"), "Young TigeRES gains both verified changes");
Check(patched.Contains(Record("other;other", "\"Own text; and a \"\"quote\"\".\r\nSecond line.\"")), "unrelated multiline record preserved byte for byte");
Check(delta.Apply(teams, patched, out applied) == patched && applied.Count == 0, "second import is idempotent");
var custom = players + Team("Spirit Academy", "myReserve");
Check(!delta.Apply(teams, custom, out applied).Contains("Tresh;Tresh;") && applied.Count == 2, "changed academy is preserved");
var duplicate = players + Record("unrelated;TREsh");
Check(!delta.Apply(teams, duplicate, out applied).Contains("Tresh;Tresh;") && applied.Count == 2, "potential duplicate prevents insertion");
var retired = players.Replace("Netrix;Netrix;;;;;Spirit Academy;;;;", "Netrix;Netrix;;;;;Spirit Academy;;;1;");
Check(!delta.Apply(teams, retired, out applied).Contains("Tresh;Tresh;") && applied.Count == 2, "retired players do not count as current members");
Check(!delta.Apply(teams.Replace("Spirit;Spirit Academy", "Different;Spirit Academy"), players, out applied).Contains("Tresh;Tresh;") && applied.Count == 2, "parent ID must match");
Check(delta.Apply(teams, players + "broken;\"text", out applied) == players + "broken;\"text" && applied.Count == 0, "malformed input does not partially apply");

static string Team(string team, params string[] ids) => string.Concat(ids.Select(id => Record($"{id};{id};;;;;{team}")));
static string Record(string partial, string bio = "") => partial + new string(';', 37 - partial.Count(c => c == ';')) + bio + "\r\n";
static void Check(bool result, string label)
{
    if (!result) throw new InvalidOperationException(label);
    Console.WriteLine("PASS " + label);
}
