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

## Proof status

Not run in game. Offline: build, refs-resolve-check, check-live-map, and the check rows. Force test to run later: give a
Sim the store Hypnotizer, push Perform Trick on a volunteer, and read the pair's liking before and after (force a success
with a test-only `kChanceOfSuccessBase` 100, and a failure with 0). Off: no change. On: +2 after a success, -2 after a
failure, and 13730/13731 count up.
