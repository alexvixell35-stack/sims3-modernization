# FS-8 handoff: far-Sim hold without take mode

### FS-8 Held alarms, on-demand guard (2026-12-04 UTC, sub-agent)
- State: built, self-tests PASS, queue written + dry-run; NOT RUN in game
- Goal (docs/340 §6.3 row FS-8): a real `FarHoldSim` / `FarReleaseSim` for FS-7's T4 gate, under the owner's rule (issue #841): no park may freeze a far Sim's timers
- Design (docs/355 §8.2): no take mode. The hold is a row in FarHold's Sim set. Hook A walks the due part of EA's alarm queue (read only) and, for a due timer owned by a held or parked Sim or by its `SimDescription`, runs FS-7's restore before EA's loop fires it. EA fires every alarm on its own tick and saves it as its own. A career level change (`Career.PromoteIfShould`, `Career.DemoteSim`, `XpBasedCareer.LevelUp`) wakes the owner first; an EA push wakes the parked Sim's task (foreign wake, inline restore)
- Changed: `mods/ts3fixes/src/FarHoldSimCore.cs` (walk + accept, no game types), `FarHoldSims.cs` (hold, wake, walk adapter, level hooks, `FarHoldSimCheck`), `FarHold.cs` (one line in Hook A, `FarHoldSim` body, comments), `FarHoldCore.cs` (comment only), `FarSimPark.cs` (`FpRestore` shared, `FpWakeNow`, `FpAsleep`, `FpPushed`; FS-7 checks no longer assume nothing parks), `QueueWake.cs` (one line in the add hook), `EaFixes.cs` (apply call), `Fixes.cs` (counter line), `tools/selftest/farholdsim/`, `tools/harness/repros.json` (6 repros; FS-7's gate notes), `tools/harness/queues/fs8-hold-1204.json`, `docs/registry.md` + reservations (`fixes-5200`), `docs/data/swap-stack-audit.csv` (3 rows), docs/355 §8.2, docs/340 row, docs/index.md
- Branch: `feature/fs8-hold-1204` on FS-7 0f36988d. Shared with FO-4 (`feature/fo4-fo5-1204`): `FarHold.cs` (Hook A line, `FarHoldSim` body, header) and `FarHoldCore.cs` (one comment line) touch no FO-4 hunk; the reservations JSON appends at the same end as FO-4 (merge by hand)
- Build: `game-copy/fs8-1204/` = far1129 native (0.36.308-m395, from fs7-1204) + ts3fixes 7ce3ab67 / ts3agent 739d77ab of this commit
- Switch: none new. `farhold` on now lets FS-7's live mode (`farsim` + `farsimt3`, shadow off) park Sims for real
- Counters: 5200-5210 (5211-5219 kept for FS-9); [5207] late fires and [5208] errors must stay 0
- Tests: `node tools/selftest/farholdsim/run.ts`: accept answers, re-timed later / earlier, a held timer below a due head, walk visits exactly the due nodes, 40 random towns: fires identical to a run with no hold, none while held, nothing taken out; mutation case (head-only walk) is caught
- Repros: `farhold-sim-due`, `farhold-sim-retime`, `farhold-sim-save`, `farhold-sim-work`, `farhold-sim-level`, `farhold-sim-player` (rows only, no FS-7 park); queue job 3 runs FS-7's `farsim-t4-gate` + `farsim-park-save` with real parks
- Not built: FarWork / FarSchool model (docs/345 §6.2 push guard undesigned): EA runs every shift; guards on career joins; churn limit for Sims with short repeating alarms
- Open for the owner: docs/355 §8.2 "Open for the owner"
- Next: run `fs8-hold-1204`; FS-10 forces real go-fars for the G-series repros; FS-9 observation hooks
