# 5003: pregreveal, a lost pregnancy reveal is pushed again (2026-12-22)

Status: built from code, not yet run in game. Switch `pregreveal` (tuning `kPregReveal`), **default ON** (restores EA's
intended reveal). Counters 43630-43639. Files: `mods/ts3fixes/src/PregReveal.cs`, `PregRevealChecks.cs`, agent step
`pregreveal_force`, repro `pregreveal-force`, queue `tools/harness/queues/force-pregreveal-1222.json`.

## Cause [verified, decompiled 1.67]

- `Pregnancy.HourlyCallback` `AddNext`s the hidden `ShowPregnancy` only when `mHourOfPregnancy == kHourToShowPregnantBuff`
  (24) and ignores the result. Nothing else pushes it.
- `ShowPregnancy.Run` is the reveal: `mHasShownPregnancy`, `SimDescription.ShowPregnancy` (the bump), the Pregnant buff,
  the "Announce Pregnancy" topics, `TryToGiveLeave` (maternity leave) and `Occupation.RemoveAllJobs`.
- When that queued reveal is removed before it runs (a reset, a cleared queue in that hour), the mom carries to hour 70
  unrevealed: no buff, no announcement, no leave, and the job kept.
- `Continue` (instantiation, load, travel) re-adds the Pregnant buff at hour >= 24, so after a load the mom has the buff.
  Travel does not carry `mHasShownPregnancy`, so it cannot be used alone to decide.
- `ShowPregnancy.Definition.Test` reads `a.SimDescription.Pregnancy.mHasShownPregnancy` without a null check, so a queued
  reveal whose pregnancy was cleared throws in the queue's re-test.

## Fix

- After EA's `HourlyCallback` (base `Pregnancy` only; pets have their own), for hours 25-69, a mom with
  `mHasShownPregnancy` false, no Pregnant buff and no `ShowPregnancy` queued or running gets EA's own `ShowPregnancy`. It is
  pushed as EA pushes it: ESRB priority, hidden, not cancellable, `AddNext`. The buff test keeps a travelled or loaded mom
  (buff re-added by `Continue`) from a second reveal.
- `ShowPregnancy.Definition.Test` returns false when the pregnancy is gone.

Tuning values are read, not changed. No player order changes (the reveal is not player-cancellable).

Overlap: neither method is in simler90's UPDATE242 method diff.

## Counters

| slot | meaning |
|---|---|
| 43630 | reveal pushed again (on) |
| 43631 | would: a lost reveal seen with the runtime switch off |
| 43632 | errors |
| 43633 | Test null guards |

## Proof status

Not run in game yet. Forced repro `pregreveal-force`: an NPC woman gets EA's `Pregnancy.Start` with an NPC man, then
hour 30, not shown, no Pregnant buff and no reveal queued (the state a lost hour-24 reveal leaves). EA's `HourlyCallback`
then runs once. Off: nothing queued or shown, would +1, BROKEN. On: `ShowPregnancy` queued or already run, fixed +1, FIXED.
Cleanup cancels the reveal and clears the pregnancy.
