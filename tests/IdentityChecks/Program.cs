using DualRoster.Identity;

var checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL " + name);
    Console.WriteLine("PASS " + name);
    checks++;
}

void Reject(string json, string name)
{
    try { _ = IdentityAliasMap.Parse(json); }
    catch (InvalidDataException) { Check(true, name); return; }
    throw new Exception("Accepted invalid alias map: " + name);
}

var map = IdentityAliasMap.Parse("""
{
  "schema": 1,
  "teams": [{ "id": "team-17", "name": "Team Spirit", "nick": "Spirit" }],
  "players": [{ "id": "player-23", "nick": "donk", "name": "Danil", "surname": "Kryshkovets" }]
}
""");
Check(map.GetTeamName("team-17", "Original Club") == "Team Spirit", "team display name resolves by stable team ID");
Check(map.GetTeamNick("team-17", "OLD") == "Spirit", "team tag resolves by stable team ID");
Check(map.GetTeamDisplayName("team-17", "Original Club") == "Team Spirit", "team UI prefers the full alias");
Check(map.GetPlayerNick("player-23", "fictional") == "donk", "player nickname resolves by stable player ID");
Check(map.GetPlayerFullName("player-23", "Fictional Name") == "Danil Kryshkovets", "player full name resolves by stable player ID");
Check(map.GetTeamName("unknown-team", "Original Club") == "Original Club", "unmapped team keeps native name");
Check(map.GetPlayerNick("unknown-player", "fictional") == "fictional", "unmapped player keeps native nickname");
Check(map.GetPlayerFullName("player-23", "ignored") == "Danil Kryshkovets", "explicit aliases preserve stable IDs and don't require entity rewrites");

var sameTextId = IdentityAliasMap.Parse("""
{
  "schema": 1,
  "teams": [{ "id": "shared", "name": "Club" }],
  "players": [{ "id": "shared", "nick": "Player" }]
}
""");
Check(sameTextId.GetTeamName("shared", "native") == "Club" && sameTextId.GetPlayerNick("shared", "native") == "Player", "team and player ID namespaces remain independent");
var nickOnlyTeam = IdentityAliasMap.Parse("""{"schema":1,"teams":[{"id":"tag-only","nick":"Spirit"}],"players":[]}""");
Check(nickOnlyTeam.GetTeamDisplayName("tag-only", "native") == "Spirit", "team UI uses a provided tag when no full name was mapped");

var bundled = IdentityAliasMap.CreateBundled();
Check(bundled.GetPlayerNick("dnok", "dnok", "Darnii", "Krsykowets", new DateOnly(2007, 1, 25)) == "donk", "verified donk alias matches native ID, raw fields, and birth date");
Check(bundled.GetPlayerFullName("s1ho", "Dmitror Sokloow", "s1ho", "Dmitror", "Sokloow", new DateOnly(2001, 7, 15)) == "Dmitry Sokolov", "archived sh1ro full name resolves for matching native identity");
Check(bundled.GetPlayerNick("maegrixx", "maegrixx", "Boriri", "Vroobyxev", new DateOnly(2003, 6, 3)) == "magixx", "verified magixx alias matches native identity");
Check(bundled.GetPlayerNick("znot1x", "znot1x", "Myrxsolv", "Plkahotio", new DateOnly(2005, 7, 20)) == "zont1x", "verified zont1x alias matches native identity after transfer");
Check(bundled.GetPlayerNick("dnok", "dnok", "Darnii", "Krsykowets", new DateOnly(2007, 1, 24)) == "dnok", "bundled player alias rejects a birth-date mismatch");
Check(bundled.GetPlayerNick("dnok", "dnok", "Other", "Krsykowets", new DateOnly(2007, 1, 25)) == "dnok", "bundled player alias rejects mismatched raw names");
Check(bundled.GetPlayerNick("dnok", "fictional", "Darnii", "Krsykowets", new DateOnly(2007, 1, 25)) == "fictional", "bundled player alias rejects mismatched raw nickname");
Check(bundled.GetPlayerNick("unmapped-player", "anything", "Any", "Player", new DateOnly(2000, 1, 1)) == "anything", "bundled map leaves unknown player IDs unchanged");
Check(bundled.GetTeamDisplayName("Siprit", "Team Siprit", "Siprit") == "Team Spirit", "verified Team Spirit alias matches native team name and nickname");
Check(bundled.GetTeamDisplayName("Fsae", "Fsae Clan", "Fsae") == "FaZe Clan", "historic FaZe alias applies to the current club ID");
Check(bundled.GetTeamDisplayName("Falcnoi", "Falcnoi Esports", "Falcnoi") == "Falcons Esports", "ERS Falcons row resolves from its guarded native ID and raw name");
Check(bundled.GetTeamDisplayName("Valtari", "Valtari Esports", "Valtari") == "Team Vitality", "ERS Vitality row resolves from its guarded native ID and raw name");
Check(bundled.GetTeamDisplayName("unknown-ers-club", "Unmapped ERS Club") == "Unmapped ERS Club", "an unknown ERS team ID keeps the original name");
Check(bundled.GetPlayerNick("frozna", "frozna", "Daivd", "Cerniansqa", new DateOnly(2002, 7, 18)) == "frozen", "historic FaZe player matches all stable identity fields");
Check(bundled.GetPlayerNick("maj1a", "maj1a", "", "", new DateOnly(2006, 8, 1)) == "maj1me", "an archived free-agent nickname does not rely on a generated birth date");
Check(bundled.GetTeamDisplayName("Siprit", "Other Team", "Siprit") == "Other Team", "bundled team alias rejects mismatched native team name");
Check(bundled.GetPlayerNick("dnok", "dnok") == "dnok", "guarded bundled aliases do not resolve without complete native identity");
Check(!bundled.TryGetPlayer("dnok", out _), "guarded bundled player aliases are not exposed through ID-only lookup");
Check(!bundled.TryGetTeam("Siprit", out _), "guarded bundled team aliases are not exposed through ID-only lookup");

var userOverride = IdentityAliasMap.Parse("""
{"schema":1,"teams":[{"id":"Siprit","name":"My Spirit"}],"players":[{"id":"dnok","nick":"Danila's Alias"}]}
""");
var merged = bundled.WithOverrides(userOverride);
Check(merged.GetTeamDisplayName("Siprit", "Team Siprit", "Siprit") == "My Spirit", "user team config overrides bundled aliases");
Check(merged.GetPlayerNick("dnok", "dnok", "Changed", "Record", new DateOnly(2000, 1, 1)) == "Danila's Alias", "user player config overrides bundled aliases and their native guard");
Check(merged.GetPlayerNick("s1ho", "s1ho", "Dmitror", "Sokloow", new DateOnly(2001, 7, 15)) == "sh1ro", "unmodified bundled aliases survive config overlay");

Check(IdentityCaptionAlias.ReplaceNick("dnok", "dnok", "donk") == "donk", "profile title with only the raw nickname restores exactly");
Check(IdentityCaptionAlias.ReplaceNick("Профиль игрока | dnok", "dnok", "donk") == "Профиль игрока | donk", "profile title changes only the nickname after a recognized separator");
Check(IdentityCaptionAlias.ReplaceNick("Player profile · dnok  ", "dnok", "donk") == "Player profile · donk  ", "profile caption keeps its prefix and whitespace");
Check(IdentityCaptionAlias.ReplaceNick("Профиль игрока: dnok", "dnok", "donk") == "Профиль игрока: donk", "colon-delimited profile title restores nickname");
Check(IdentityCaptionAlias.ReplaceNick("Team dnok supporters", "dnok", "donk") == "Team dnok supporters", "nickname text inside a longer title is not rewritten");
Check(IdentityCaptionAlias.ReplaceNick("Профиль игрока | dnok", "other", "donk") == "Профиль игрока | dnok", "caption remains when native nickname does not match");
Check(IdentityCaptionAlias.ReplaceNick("Профиль игрока | dnok", "dnok", "") == "Профиль игрока | dnok", "caption remains when alias is blank");
Check(IdentityCaptionAlias.HasNickSuffix("Профиль игрока | donk", "donk"), "profile title can be checked by its exact aliased suffix");
Check(!IdentityCaptionAlias.HasNickSuffix("Team donk supporters", "donk"), "profile check does not match an embedded nickname");
Check(IdentityCaptionAlias.ReplaceFullCaption("Darnii \"dnok\" Krsykowets", "Darnii", "dnok", "Krsykowets", "Danil Kryshkovets", "donk") ==
    "Danil Kryshkovets (donk)", "profile details restore the full name and nickname when the stock row matches");
Check(IdentityCaptionAlias.ReplaceFullCaption("Previous player", "Darnii", "dnok", "Krsykowets", "Danil Kryshkovets", "donk") ==
    "Previous player", "profile details preserve unrelated captions");

Reject("{}", "schema and collections are required");
Reject("""{"schema":2,"teams":[],"players":[]}""", "unsupported schema rejected");
Reject("""{"schema":1,"teams":[{"id":"x","name":"A"},{"id":"x","name":"B"}],"players":[]}""", "duplicate team IDs rejected");
Reject("""{"schema":1,"teams":[],"players":[{"id":"x","nick":"A"},{"id":"x","nick":"B"}]}""", "duplicate player IDs rejected");
Reject("""{"schema":1,"teams":[{"id":"  ","name":"A"}],"players":[]}""", "blank ID rejected");
Reject("""{"schema":1,"teams":[{"id":"x"}],"players":[]}""", "entry without any display alias rejected");
Reject("""{"schema":1,"teams":[{"id":"x","name":"   "}],"players":[]}""", "blank display alias rejected");
Reject("""{"schema":1,"schema":1,"teams":[],"players":[]}""", "duplicate JSON properties rejected");
Reject("""{"schema":1,"teams":[{"id":"x","name":"A","unknown":"B"}],"players":[]}""", "unknown entry fields rejected");

Console.WriteLine($"{checks} identity alias checks passed.");
