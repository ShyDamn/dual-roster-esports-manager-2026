"""Verify the completed date journal and final checkpoint from a continuous career run."""

import argparse
import csv
import json
from datetime import date, timedelta
from pathlib import Path


START = date(2026, 1, 1)
END = date(2039, 12, 31)
RESUME_MARKER = ".dualroster-resume-career"


def verify(career: Path, end: date, *, checkpoint_only: bool = False) -> dict:
    if not START < end <= END:
        raise ValueError(f"Expected an end date between {START + timedelta(days=1)} and {END}.")
    target_days = (end - START).days
    checkpoint = read_checkpoint(career / ("continuous-checkpoint.json" if checkpoint_only else "continuous-result.json"))
    resume_path = career / RESUME_MARKER
    resumed = read_checkpoint(resume_path) if resume_path.is_file() else None
    resume_end = None
    if resumed is not None:
        resume_end = date.fromisoformat(resumed["Date"][:10])
        if not START < resume_end < end:
            raise ValueError("The resume checkpoint must be inside the completed date range.")
        for key in ("Slot", "Team", "Academy"):
            if resumed[key] != checkpoint[key]:
                raise ValueError(f"The final checkpoint disagrees with the resume marker for {key}.")

    totals = {"matches_resolved": 0, "club_matches_resolved": 0, "unresolved_matches": 0}
    days = 0
    with (career / "continuous-days.csv").open(encoding="utf-8", newline="") as source:
        for days, row in enumerate(csv.DictReader(source), start=1):
            expected = START + timedelta(days=days)
            if date.fromisoformat(row["date"]) != expected or int(row["completed_days"]) != days:
                raise ValueError(f"Day {days} must appear exactly once for {expected}.")
            scheduled = int(row["todays_matches"])
            resolved = int(row["resolved_by_runner"])
            club = int(row["club_matches_resolved"])
            unresolved = int(row["unresolved_matches"])
            if not 0 <= club <= resolved or unresolved < 0 or resolved + unresolved > scheduled:
                raise ValueError(f"Inconsistent match counts for {expected}.")
            totals["matches_resolved"] += resolved
            totals["club_matches_resolved"] += club
            totals["unresolved_matches"] += unresolved
            if expected == resume_end:
                check_totals(resumed, expected, days, totals, "Resume checkpoint")

    if days != target_days:
        raise ValueError(f"Expected {target_days} complete days through {end}, found {days}.")

    check_totals(checkpoint, end, days, totals, "Saved checkpoint")

    first_end = resume_end or end
    cohorts = read_cohorts(career / "continuous-cohorts.csv", START, first_end,
                           include_final=not checkpoint_only and resume_end is None)
    results = {
        "start": START.isoformat(), "end": end.isoformat(), "days": days,
        "complete_2039_run": not checkpoint_only and end == END,
        "main_team": checkpoint["Team"], "academy": checkpoint["Academy"],
        **totals, "population_checkpoints": len(cohorts), "last_population": cohorts[-1],
        "population_baseline": START.isoformat(),
    }
    if resume_end is not None:
        resumed_cohorts = read_cohorts(career / "continuous-cohorts-resumed.csv", resume_end, end,
                                       include_final=not checkpoint_only)
        if any(float(resumed_cohorts[0][field]) != 0 for field in (
            "new_active_players", "new_active_under_21", "new_active_under_21_max_potential"
        )):
            raise ValueError("The reloaded baseline has players classified as new before the first resumed day.")
        if cohorts[-1]["date"] == resume_end.isoformat() and cohorts[-1]["active_players"] != resumed_cohorts[0]["active_players"]:
            raise ValueError("Active population changed between the saved and reloaded opening snapshots.")
        results.update(
            resumed_from=resume_end.isoformat(),
            population_checkpoints=len(cohorts) + len(resumed_cohorts) - int(cohorts[-1]["date"] == resumed_cohorts[0]["date"]),
            last_population=resumed_cohorts[-1], population_baseline=resume_end.isoformat(),
            last_population_before_resume=cohorts[-1],
        )
    return results


def read_checkpoint(path: Path) -> dict:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def check_totals(checkpoint: dict, end: date, days: int, totals: dict, label: str) -> None:
    expected_values = {
        "Date": f"{end}T00:00:00",
        "DayCount": days,
        "MatchesResolved": totals["matches_resolved"],
        "ClubMatchesResolved": totals["club_matches_resolved"],
        "UnresolvedMatches": totals["unresolved_matches"],
    }
    for field, value in expected_values.items():
        if checkpoint[field] != value:
            raise ValueError(f"{label} disagrees with the journal for {field}.")


def read_cohorts(path: Path, start: date, end: date, *, include_final: bool) -> list[dict]:
    with path.open(encoding="utf-8", newline="") as source:
        cohorts = list(csv.DictReader(source))
    cohort_dates = [date.fromisoformat(row["date"]) for row in cohorts]
    expected_dates = [start]
    for offset in range(1, (end - start).days + 1):
        day = start + timedelta(days=offset)
        if day.day == 1 or (include_final and day == end):
            expected_dates.append(day)
    if cohort_dates != expected_dates:
        raise ValueError(f"{path.name} disagrees with the expected population snapshot dates.")
    return cohorts


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("career", type=Path)
    endpoint = parser.add_mutually_exclusive_group()
    endpoint.add_argument("--end", type=date.fromisoformat, default=END, help="final date, defaults to 2039-12-31")
    endpoint.add_argument("--checkpoint", action="store_true", help="verify a copied prefix against its latest saved checkpoint")
    args = parser.parse_args()
    try:
        end = date.fromisoformat(read_checkpoint(args.career / "continuous-checkpoint.json")["Date"][:10]) if args.checkpoint else args.end
        print(json.dumps(verify(args.career, end, checkpoint_only=args.checkpoint), indent=2))
    except (OSError, ValueError, KeyError) as error:
        parser.exit(1, f"Career journal verification failed: {error}\n")


if __name__ == "__main__":
    main()
