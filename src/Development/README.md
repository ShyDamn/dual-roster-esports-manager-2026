# Player development diagnostics

`DevelopmentDiagnostics.ObserveWorld(date)` samples the native player database. Call it once per simulated month in a copied-career runner, then save `ExportCohortCsv()` to compare age bands, average under-21 potential, new IDs, new under-21 IDs and retirement transitions through 2039. Repeated samples for the same date replace that date's row. New-ID counts are registry differences; they do not prove that `PlayerGeneration` was the insertion source.

`ScoutingReport.Build(main, academy)` returns world cohort totals and a progress-ranked prospect list, placing the player's own main and academy prospects first. Progress history is sampled monthly in a bounded JSON sidecar under the BepInEx config directory, keyed by save slot and career seed/start date. The journal tracks active players through age 23 and keeps at most 13 observations per player. A six-month delta is hidden until six months of observations exist.

Native entry points are attached to game pages, with no separate Dual Roster hub: `SquadWindow.Renew` adds academy actions to the player's visible academy section or selected owned academy page; it requires `PageTeamId == _team.Id` and that ID to match the player's main or linked academy. `ScoutingWindow.ShowPlayer` adds `DualRosterNativeYouthReportButton` beside the native Player tab, and `ShowStaffs` hides it. The three contextual sheets (`DualRosterClubOperations`, `DualRosterAcademyPathway`, `DualRosterScoutingReport`) mount through `NativeUi.InPage` beneath the active native view so page navigation closes them.

The optional native correction is off by default. When enabled, it temporarily raises the native wonderkid share by at most 0.10 when the active under-21 share is below 12% and at least one native retirement replacement is owed. The share is capped at 0.75, and the original value is restored after `PlayerGeneration.ChecForCreateEvent`; birth counts, `MaxBirthsPerDay`, retirement and player IDs remain under the native pipeline. `DevelopmentDiagnostics.SetPopulationCorrectionOverride(true)` is an in-memory switch for isolated checks; reset it to `null` in `finally` to return to the saved setting. `PopulationCorrectionApplications` counts actual prefix applications.

## Current evidence and gaps

- The native creation path consumes `RetirementRoll.TakeBirthsOwed(10)` and generates only those owed players.
- The 2039-07-01 isolated run created six new IDs with ages 14–20 and birth years 2019–2025. Their dates align with their generated ages; no birth-date correction is justified.
- The isolated run did not establish that 2039 lacks players. It measured new players but did not yet prove whether the wonderkid share or future career ceiling causes the lack of a new star.
- The correction is a bounded experiment, not a proven 2039 balance fix. Compare CSV snapshots with it off/on before enabling it in a normal career.
