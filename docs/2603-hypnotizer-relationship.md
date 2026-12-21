# 2603. Hypnotizer trick and the volunteer's relationship (hypnotizerrel, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `hypnotizerrel` (tuning `kHypnotizerRel`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/HypnoRel.cs`, check `Fixes.HypnoRelCheck run|result`
(`HypnoRelChecks.cs`).

**This switch wires up two tunables EA tuned but never read.** With it on, a hypnotist's Perform Trick raises or lowers
liking with the volunteer, as the magician's Box of Mystery trick already does.

## What EA left unwired

- [verified, decompiled `Sims3.Store.Objects.Hypnotizer.PerformTrick`] `kLTRIncreaseOnSuccess` ("Positive number that will
  be added to LTR") and `kLTRDecreaseOnFail` ("Positive Number that will be subtracted from LTR"), 2 and 2 in code and in
  the shipped tuning [verified, extracted tuning, not committed].
- [verified, whole-tree search and an IL sweep] nothing reads either field.
- [verified] `PerformTrick.Run` calls `SuccessStageEvent` after a successful trick and `FailStageEvent` after a failed one
  (once each, directly). Both only post the show effect and the performance meter change for a magician on stage.
- Twin [verified, decompiled `BoxOfMystery`]: the Box of Mystery volunteer trick declares the same two tunables and applies
  them with `Relationship.Get(Actor, mVolunteerSim, createIfNone: true).LTR.UpdateLiking(±k)`.

## Fix

Swaps of `PerformTrick.SuccessStageEvent` and `FailStageEvent` with original stubs. After EA's body, the hook runs
BoxOfMystery's call with the Hypnotizer's own tunables, read at use: `+kLTRIncreaseOnSuccess` on success,
`-kLTRDecreaseOnFail` on failure. No EA tuning value changes.

- Player orders: untouched (a relationship change after the trick).
- Scope: all Sims, household included (a tunable restored; not a teleport, a fake or a save change beyond EA's own
  relationship update; CLAUDE.md, docs/1024).
- Overlap: `PerformTrick.Run` is swapped by `hypnotrickrelease` (StoreBatch1Logic.cs, docs/587); that hook calls EA's Run,
  which calls these two methods, so the two fixes stack without conflict.
- Cost: hooks only when the switch is on at load; one relationship update per trick.

## Counters

| Slot | Meaning |
|------|---------|
| 13730 | liking raised after a success |
| 13731 | liking lowered after a failure |
| 13732 | errors (EA's result kept, no relationship change) |
| 14350 | would: switch off at run time (hooks in), a trick with a volunteer ended and EA left the liking as it was |

## Proof status

Built 2026-12-21 from code, not yet run in game. Forced repro `hypnotizerrel-force`, queue
`tools/harness/queues/force-hypnotizerrel-1221.json`. The agent step `hypnotizerrel_force` calls EA's
`PerformTrick.SuccessStageEvent` once for two Sims. Off: the liking stays, would 14350 counts. On: it rises by
`kLTRIncreaseOnSuccess`, fixed 13730 counts. Errors 13732 stay 0.

