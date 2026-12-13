# Handoff: household job / school lots clouded between commutes (docs/370 §56), 2026-12-05

Branch `gaps/rh-household-1205` (on `gaps/rh-live-1205` 7bde24f6e), worktree `.claude/worktrees/rh-household-1205` (game-copy junction made).

## Done
- Pass 1-3 (§56.1-56.7): rule core, census (90 rows), park redesign, work-trip stand-in `RhHhWaitWork`, beepers, ProSports no-park.
- Pass 4 (§56.8): inline waits (`RhHhWaitSim`) for both teleporters, Film age-up, phone call-in-sick, debug carpool, beg-for-job (+ its
  test as bound); beeper NRE catch narrowed (`BeepIsOurs`); performance credit (`LostWorkMinutes`, `PerfCredit`); commute record needs no
  subtraction (timer starts after the stand-in [V]); map-view page-in as a fallback only (off when `kCloudedMapTags` exists and is on).
  52 of 73 built; selftest 27/27 mutants. Fingerprint change explained in §56.8 (expected).
- Pass 5 (§56.9): lend (`RhHhLend`): known EA readers run with the parked job bound to the paged-in building for the call (LeaveJobNow x2,
  holiday bonus, assign, opportunities x4, worklot, graduation x2, restaurant, OfficeLocation, Sim.CareerLocation); transfer = policy; job
  search via rh-live Locations; map tags via fallback / design C. 70 of 73.
- Pass 6 (§56.10): generic rabbit-hole readers via a `Career.get_CareerLoc` hook keyed on the caller frame; car menu stand-in pairs
  (`RhHhCarDef`, pick = `RhHhWaitWork`, then EA's car definition). 73 of 73, census 90 = 90. Digest change explained: the -1205 entry
  was the all-off package (hollow). Build `ts3fixes.clouded-rhhh-1205b` (`game-copy/ts3fixes.package.clouded-rhhh-1205b`), queue
  `clouded-rhhh-1205` repinned to it, NOT ARMED.

## Next (in order)
1. ProSports (`RhHhNoPark` old hold still on): readers §56.7 (PlayGame push :650, `ScheduleGameDayCarpool` :746/750,
   `GamesTillSeasonEnds` :483, `GameDayEndAlarmHandler` / `StartGame`, `Stadium.PlayerWinPercentage`, UI career panel). Known EA
   readers: lend or serve from a record; unknown readers page in. Then drop `RhHhNoPark` and its selftest must.
2. Queue `clouded-rhhh-1205`: add steps for leave job (quit on a parked Sim), car menu (pie on the household car: stand-in shown, pick ->
   arrives at work), a rabbit-hole visit by a parked Sim on a fake-sick evening (the getter hook: `rhhh rabbit-hole read served`),
   ProSports Sim, save + reload; `scriptErrorsMax: 0`. Dry-run. **Done 12-07 (L4)**: queue `clouded-rhhh-steps-1207` (repro `clouded-rhhh-bp` extended, new `clouded-rhhh-bp-save`; car-menu label and quit are optional steps, interaction text [inferred]); save job needs `backup-docs.ts --full` first.
3. After the first armed run: `rhhh late page-in` / `rhhh read before init` lines; raise `kPageInMarginMinutes` if any wait > 0.
