# 2159: a scuba diver out of air surfaces at once (gaspsurface)

Status: built from code, default ON (water/beach rule 2026-12-22: smooth changes in this area may ship on), **not yet run in game**. Switch `gaspsurface`, tuning `kGaspSurface` (True). Counters 28688-28695 (block reserved for water-1222, `kCounterSlots` 28696). Lead B2 of the 2026-12-22 water/beach sweep.

## 1. EA code [verified, decompiled]

- `EndScubaDive.Run` ("Return to surface"): finds the surface spot, requests the posture's `Idle` state, then `DoTimedLoop(ScubaDiving.kScubaEndScubaDiveIdleTime - time spent in that request)`; the shipped tuning is 8 sim-minutes (10 is only the code default). Then `InScuba`; a `UserCanceled` exit reason ends the Run there; else `Surface`, the posture becomes `SwimmingInPool`.
- `BuffGaspingForAir`: 60 sim-minutes; `OnTimeout` kills the Sim (`ScubaDrown`). Its idle (every 5-10 sim-minutes) pushes `EndScubaDive` with chance `kChanceToSurface` (0.5), UserDirected, AddNext. `Shark.SharkAttack` adds `GaspingForAir` + `MauledByShark` to a diver who loses.
- The buff is removed only in `ScubaDiving.Reset`, at the posture change after `Surface`. So a Sim out of air treads water for up to 8 more sim-minutes before it surfaces, and a Sim whose push came late can run the buff out, and drown, inside that idle.

## 2. Fix

Whole-method wrap of `EndScubaDive.Run` (EA's body runs unchanged; installed at ApplyTuned only when `kGaspSurface` is True at load). When the Run starts for a Sim in `ScubaDiving` posture with `GaspingForAir` or `MauledByShark`, and the switch is on, the Sim gets `ExitReason.Finished` before EA's Run. The Run's only exit-reason test before `Surface` is that `DoTimedLoop` (`ExitReason.Default` includes `Finished`), so the idle ends on its first pass and EA's own `InScuba` / `Surface` / posture swap follow. Our `Finished` is removed after the Run.

- Player cancel: EA's `UserCanceled` test after the loop is untouched; a cancel during the `Idle` request still stops the Run as today.
- EA tuning: `kScubaEndScubaDiveIdleTime` is never written.
- Difference from EA: the loop ends on an exit reason, so EA's flag is false and `EndCommodityUpdates(false)` runs (an `ImmediateDelta` output not marked "update even on failure" would be skipped [inferred: EndScubaDive's ITUN not checked]). The hook returns true when the Sim surfaced and was not cancelled, as EA's Run does after a full idle.
- Scope: all Sims (no teleport, no fake, no save change; docs/1024). No route change.

## 3. Counters and checks

| slot | meaning |
|---|---|
| 28688 | idle skipped, Sim surfaced (switch on) |
| 28689 | gasping or mauled diver entered EndScubaDive with the switch off (would skip) |
| 28690 | errors |
| 28691 | armed, but the Run did not surface (cancel or EA's early false) |
| 28692 | length of the last such Run, tenths of a sim-minute (either arm) |
| 28693-28695 | spare |

`Ts3Fixes.Fixes.GaspSurfaceCheck run|result` (GaspSurfaceChecks.cs): rule rows, swap state, live divers; `result` logs one line `gaspsurface result (switch on|off): would 28689=..., fixed 28688=..., not surfaced 28691=..., last run 28692=... tenths sim-min, errors 28690=...`.

## 4. Forced repro

Repro `gaspsurface-force`, queue `tools/harness/queues/force-gaspsurface-1222.json`, agent step `gaspsurface_force` (ForceGaspSurfaceHandlers.cs). SIMULATED, one command, nobody dives: for one call the active Sim on land has EA's `ScubaDiving` posture and `GaspingForAir`, and EA's `EndScubaDive.Run` is called for him. The step listens for the exit reason that ends EA's idle. Off: none comes, `verdict: BROKEN`, would 28689 up. On: the hook gives it before EA's Run, `verdict: FIXED`, fixed 28688 up. Errors 0.

This tests that the fix ends the idle. The idle itself, the animation and the way up are read in EA's code, not run.

## 5. Unbounded worlds

Per-interaction, no world scan, no fixed sizes; behaves the same on a 4x or streamed world.
