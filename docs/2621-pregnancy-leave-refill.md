# 2621. Pregnancy leave is refilled on every re-instantiation (pregleaverefill, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `pregleaverefill` (tuning `kPregLeaveRefill`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/PregLeaveRefill.cs`, check `Fixes.PregLeaveRefillCheck run|result`.

## EA's defect

- [verified, decompiled `Pregnancy`] EA grants the leave when the bump shows: the ShowPregnancy interaction calls
  `Pregnancy.TryToGiveLeave()`. That runs `TakePaidTimeOff(Max(0, kPregnantDaysOff - PaidDaysOff))`, with
  `kPregnantDaysOff` = 4 (shipped; 5 is only the code default). `TakePaidTimeOff` adds to `mDaysOff`, sets `mUnpaidDaysOff = 0`, and the grant shows a TNS.
- [verified] `Pregnancy.Continue` calls `TryToGiveLeave()` again whenever `IsVisuallyPregnant`. It runs on every fresh Sim
  object of the mother: from `Sim.OnCreation`, and from the world-builder import. A fresh Sim object comes from an NPC
  re-spawn, the return from a trip, a household switch or move, and similar events.
- Effect in play [inferred from code]: a pregnant working mother whose leave is down to 1 day gets back to 4, with a fresh
  TNS, each time she is re-instantiated. Any unpaid days off are wiped.

## Fix

Swaps of `Pregnancy.Continue` and `Pregnancy.TryToGiveLeave`:
- The `Continue` hook only marks that it is running (a depth count; `Continue` does not yield).
- Inside `Continue`, the `TryToGiveLeave` hook skips EA's grant when the occupation still has paid days off. In that case
  the leave from ShowPregnancy is still running.
- With 0 paid days left (no job at ShowPregnancy, or a new job since), EA's grant runs as before.
- The ShowPregnancy grant is never touched.

Scope: all Sims (EA bug fix, docs/1024). Nothing new is saved, and no player order is involved.

A pregnancy lasts `kHoursOfPregnancy` (72 h). The bump shows at hour 24, so the 4 days never run out before the birth in
normal play, and "paid days off > 0" means "the leave is still running".

## Counters

| Slot | Meaning |
|------|---------|
| 13810 | refill skipped inside `Continue` |
| 13811 | EA's grant let through inside `Continue` (0 paid days left) |
| 13812 | errors (EA's grant runs) |
| 14450 | would: switch off, leave still running inside `Continue`, EA refilled it |

## Proof status

Not run in game. Offline: Roslyn build. In game, `PregLeaveRefillCheck run` checks the pure rows and lists visibly
pregnant Sims with a job.

Forced repro `pregleaverefill-force`, queue `tools/harness/queues/force-pregleaverefill-1221.json`. The agent step
`pregleaverefill_force` makes a working NPC woman visibly pregnant with 1 paid day off, then calls EA's `Continue`.
Off: days go 1 -> 4 and `pregleaverefill_would` (14450) counts. On: days stay 1 and `pregleaverefill_fixed` (13810) counts.
Errors (13812) stay 0. `PregLeaveRefillCheck result` logs the line. Built from code, not yet run in game.

Overlap: none (no switch or ilpatch touches `TryToGiveLeave`; `tripregnancymerge` is the trip merge path).
