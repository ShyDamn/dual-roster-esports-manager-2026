"""Compare the August and supported-build roster CSV exports by stable fields."""

import argparse
import csv
import json
from collections import defaultdict
from datetime import datetime
from pathlib import Path


PLAYER_FIELDS = (
    "Birthdate", "Country", "Gender", "Retired", "Skill", "AWP", "Rifle",
    "Pistol", "Reaction", "Tactic", "Leader", "Creativity", "Teamwork",
    "Conflict", "Morale", "Loyalty", "Grenades", "Clutch", "Productivity",
    "Stress Resistance", "Perception", "Health", "Strength", "Endurance",
    "Role1", "Role2", "Role3", "Earnings",
)

# The archive retains some fictional identities. Club sources for these
# overrides are listed in src/Identity/IDENTITY-SOURCES.md.
PUBLIC_PLAYER_NAMES = {
    "0yaya": ("ay0k", "Maksims", "Beloglazovs"),
    "Dye4a": ("Dy4ka", "Stanislav", "Duchka"),
    "ELUSVIX": ("ELUSIVE", "Ruan", "van Wyk"),
    "Joreyy": ("Joey", "Yeray", "Serrano Pérez"),
    "Nikdoioune": ("Nikodeon", "Nikolai", "Sørensen"),
    "RozbrttMo": ("RoberttMP", "Robert-Petronel", "Maltezu"),
    "Spixen": ("Spinx", "Lotan", "Giladi"),
    "arxen": ("apEX", "Dan", "Madesclaire"),
    "deaNz": ("deaNz", "Efe Deniz", "Ocakçı"),
    "fanls": ("FalleN", "Gabriel", "Toledo"),
    "flameon": ("flameZ", "Shahar", "Shushan"),
    "korz": ("ropz", "Robin", "Kool"),
    "kragi": ("kraghen", "Tobias", "Kragh Jensen"),
    "kserto": ("KSCERATO", "Kaike", "Cerato"),
    "mezix": ("mezii", "William", "Merriman"),
    "mlodo": ("molodoy", "Danil", "Golubenko"),
    "oprduzz": ("opdust", "Tiago", "Simão"),
    "plr": ("PR", "Oldřich", "Nový"),
    "torzii": ("torzsi", "Ádám", "Torzsás"),
    "xerotn": ("xertioN", "Dorian", "Berman"),
    "xillex": ("xelex", "Adrian", "Vincze"),
    "yakirs": ("YEKINDAR", "Mareks", "Gaļinskis"),
    "yurs": ("yuurih", "Yuri", "Santos"),
    "zyvox": ("ZywOo", "Mathieu", "Herbaut"),
}
PUBLIC_TEAM_NAMES = {
    "BRAVORA": ("FURIA", "FURIA"),
    "BRAVORA Academy": ("FURIA Academy", "FURIA Academy"),
    "MAUST": ("MOUZ", "MOUZ"),
    "MAUSTNEXT": ("MOUZ NXT", "MOUZ NXT"),
    "Valtari": ("Vitality", "Team Vitality"),
    "Phoebix": ("Phoenix", "Phoenix"),
}


def read_table(folder, name):
    with (folder / f"{name}.csv").open(encoding="utf-8-sig", newline="") as handle:
        return list(csv.DictReader(handle, delimiter=";"))


def join_key(row, fields):
    return tuple(row[field].strip().casefold() for field in fields)


def original_player_names(older, current):
    past = defaultdict(list)
    present = defaultdict(list)
    for row in older:
        past[join_key(row, PLAYER_FIELDS)].append(row)
    for row in current:
        present[join_key(row, PLAYER_FIELDS)].append(row)

    aliases = []
    original_clubs = defaultdict(set)
    for key, current_rows in present.items():
        candidates = past[key]
        values = {(row["Nick"], row["Name"], row["Surname"], row["Team"]) for row in candidates}
        if len(candidates) != len(current_rows) or len(values) != 1:
            raise ValueError(f"Player group cannot be reconciled: {current_rows[0]['Id']}")
        nickname, first_name, surname, original_club = next(iter(values))
        for row in current_rows:
            if row["Team"] and original_club:
                original_clubs[row["Team"]].add(original_club)
            nick, first, last = PUBLIC_PLAYER_NAMES.get(row["Id"], (nickname, first_name, surname))
            if (nick, first, last) == (row["Nick"], row["Name"], row["Surname"]):
                continue
            alias = {"id": row["Id"], "nick": nick, "nativeNick": row["Nick"]}
            if first and last:
                alias.update(name=first, surname=last)
            if row["Name"]:
                alias["nativeName"] = row["Name"]
            if row["Surname"]:
                alias["nativeSurname"] = row["Surname"]
            if row["Birthdate"]:
                alias["nativeBirthdate"] = datetime.strptime(row["Birthdate"], "%d.%m.%Y").date().isoformat()
            aliases.append(alias)
    return sorted(aliases, key=lambda row: row["id"]), original_clubs


def original_team_names(older, current, roster_links):
    if len(older) > len(current):
        raise ValueError("Historical team rows are missing from the supported database")
    aliases = []
    for prior, live in zip(older, current):
        names_equal = (prior["Nick"], prior["Name"]) == (live["Nick"], live["Name"])
        independently_matched = join_key(prior, ("Country", "BgColor", "Earnings")) == join_key(
            live, ("Country", "BgColor", "Earnings"))
        roster = roster_links[live["Nick"]]
        if roster and roster != {prior["Nick"]}:
            raise ValueError(f"Roster contradicts the historical team row {live['Nick']}")
        if names_equal and live["Nick"] not in PUBLIC_TEAM_NAMES:
            continue
        if not independently_matched and not roster:
            raise ValueError(f"Team could not be matched: {live['Nick']}")
        nick, name = PUBLIC_TEAM_NAMES.get(live["Nick"], (prior["Nick"], prior["Name"]))
        aliases.append({
            "id": live["Nick"], "name": name, "nick": nick,
            "nativeName": live["Name"], "nativeNick": live["Nick"],
        })
    for live in current[len(older):]:
        nick, name = PUBLIC_TEAM_NAMES[live["Nick"]]
        aliases.append({
            "id": live["Nick"], "name": name, "nick": nick,
            "nativeName": live["Name"], "nativeNick": live["Nick"],
        })
    return sorted(aliases, key=lambda row: row["id"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("historical", type=Path)
    parser.add_argument("current", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    older_players = read_table(args.historical, "Players")
    current_players = read_table(args.current, "Players")
    older_teams = read_table(args.historical, "Teams")
    current_teams = read_table(args.current, "Teams")
    players, roster_links = original_player_names(older_players, current_players)
    teams = original_team_names(older_teams, current_teams, roster_links)
    catalog = {"schema": 1, "teams": teams, "players": players}
    with args.output.open("w", encoding="utf-8", newline="\n") as output:
        output.write('{"schema":1,\n')
        for index, kind in enumerate(("teams", "players")):
            output.write(f'"{kind}":[\n')
            output.write(",\n".join(json.dumps(row, ensure_ascii=False, separators=(",", ":")) for row in catalog[kind]))
            output.write("]," if index == 0 else "]")
            output.write("\n")
        output.write("}\n")
    print(f"Compared {len(current_players)} players. Restored {len(players)} renamed records.")
    print(f"Compared {len(older_teams)} historical / {len(current_teams)} current teams. Restored {len(teams)} renamed records.")
    for unmatched in current_teams[len(older_teams):]:
        print(f"Team matched using a public source instead of the archive: {unmatched['Nick']}")


if __name__ == "__main__":
    main()
