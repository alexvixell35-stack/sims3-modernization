# 2135. Meditate and Sphinx plead leave a buff timer frozen (buffpauseleak, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `buffpauseleak` (tuning `kBuffPauseLeak`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/BuffPauseLeak.cs`, check
`Fixes.BuffPauseLeakCheck run|result`.

## EA's defect

- [verified, decompiled `MartialArts.Meditate.Run`] `PauseBuff(MeditativeFocus)`, the meditation loop, then
  `UnpauseBuff(MeditativeFocus)`.
- [verified, decompiled `Sphinx.Plead.Run`] `PauseBuff(MummysCurse)`, the plead loop, then `UnpauseBuff(MummysCurse)`.
- Neither `Cleanup` unpauses, and no other code unpauses these two buffs. The paused flag of a buff is saved; the
  running interaction is not.
- When `Run` does not reach its unpause (the Sim is reset, an exception, or a save and load mid-interaction), the timer
  stays frozen for good: Meditative Focus never runs out, and the Mummy's Curse countdown never moves again.

Not covered here: `OnFire` / `Torched` in `ExtinguishSim` has the same shape and belongs to `fireputout` (open as a
separate change). The Mummy's Curse travel note in docs/620 is about the buff being added again after a trip, not
about its timer.

## Fix

- Swaps of `MartialArts.Meditate.Cleanup` and `Sphinx.Plead.Cleanup` (they run on every exit of the interaction; the swap acts only when the order had started):
  before EA's body, the buff is unpaused with EA's `UnpauseBuff` when it is still paused. On the normal path `Run` has
  unpaused it already and nothing happens. A second order that is cancelled while it waits in the queue is cleaned up by EA too;
  it never started, so the buff stays paused for the one that runs.
- World load finished: a Sim that holds one of the two buffs paused and is not running that interaction gets it
  unpaused. One pass over the Sims of the world.

All Sims, household included (an EA bug fix, no teleport, no faked result). Nothing new is saved.

## Counters

| Slot | Meaning |
|------|---------|
| 28860 | would: switch off, a leaked pause was seen |
| 28861 | unpaused in Cleanup |
| 28862 | unpaused at world load |
| 28863 | errors |

The slots were picked by hand above every reservation: `tools/registry.ts` has no free contributor block left, so they
are not in `registry-reservations.json` and may need renumbering at import.

## Proof status

Not run in game. Offline: Roslyn build, refs-resolve-check, fix-repro-check, swap-stack-audit, queue dry-run.

Forced repro `buffpauseleak-force`, queue `tools/harness/queues/force-buffpauseleak-1222.json`. `setup` gives the active
Sim Meditative Focus and pauses it while no Meditate runs; `trigger` runs the load step for that Sim; `read`: off the
timer is still paused (BROKEN, would 28860), on it runs (FIXED, fixed 28862). Mummy's Curse is not forced (the buff
kills the Sim); it uses the same code with another buff name. The Cleanup swaps are covered by the hook count in `run`.
The trigger step first gives the Cleanup step an order that never started; the timer must stay paused, or the step fails.
