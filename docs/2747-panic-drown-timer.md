# 2747: the drowning Sim's timeout reset is written to a copy (panicdrowntimer)

Status: built from code, default **ON** (EA-intent fix), **not yet run in game**. Switch `panicdrowntimer`, tuning `kPanicDrownTimer`. Counters 28516-28518 (28519 spare, reservation `fixes-28516`, `kCounterSlots` 28520). Found by the 2026-12-22 value-semantics sweep (writes to a by-value struct parameter).

## 1. EA code [verified, decompiled]

`Lifeguard+PanicAttack` (Island Paradise): the drowning Sim loops in `DoLoop(ExitReason.Default, DrownDelegate, ...)` until the lifeguard arrives. `DrownDelegate(StateMachineClient smc, LoopData loopData)`:

- lifeguard arrived: end the loop;
- `loopData.mLifeTime < kDrownTimeout` (shipped 90 sim-minutes; 30 is only the code default): keep waiting;
- past the timeout, and the lifeguard's `CurrentInteraction is Rescue`: `loopData.mLifeTime = 0f; return;`
- otherwise: add the `Finished` exit reason (the Sim gives up and may complain to the lifeguard).

`InteractionInstance.LoopData` is a `struct`, and the delegate takes it by value. The write of 0 changes the delegate's own copy; `DoLoop` keeps its lifetime. EA's intent is plain: a lifeguard who is on the way restarts the timeout.

What happens instead: while Rescue stays the lifeguard's current interaction, the check repeats every pass and the Sim waits. But once the first timeout has passed, the first pass on which Rescue is not current ends the wait at once (Rescue interrupted, re-queued, or between two interactions), where EA meant a further `kDrownTimeout`. With 90 minutes this takes a rescue that is still under way after an hour and a half and is then interrupted, so it is rare.

## 2. Fix

`PanicDrownTimer.cs` swaps `DrownDelegate`. The hook keeps, per running interaction, the lifetime at EA's last reset point and hands EA's body a `LoopData` whose lifetime counts from there (`PanicDrownTimerCore.Effective`). EA's body always runs; only the lifetime it sees changes.

- Reset point: past the timeout (counted from the last reset) with the lifeguard in Rescue. Recorded; EA's body takes its Rescue branch.
- Rescue no longer current inside the restarted timeout: the body gets the short lifetime and keeps waiting.
- Restarted timeout out: the body gets the full lifetime and ends the wait, as EA does.

No tuning value changes. The reset points sit in a small static table (at most 32 entries, dropped when the lifeguard arrives or the wait ends). They are not saved: after a load the timer counts from the loop's own lifetime, as EA's does. The delegate does not yield.

EA's body dereferences the lifeguard's `CreatedSim` without a null check. That is a separate fix (docs/582 on another branch); this hook treats a missing lifeguard Sim as "not rescuing" and leaves EA's body as it is.

Gameplay change: a drowning Sim waits up to one more timeout for a lifeguard whose Rescue was interrupted. All Sims.

The hook installs only when `kPanicDrownTimer` is True at load. The runtime switch decides per call.

## 3. Counters

- 28516: waits EA ended inside the restarted timeout, switch off (once per interaction).
- 28517: waits kept on the restarted timeout (once per reset).
- 28518: errors (EA's lifetime kept).

## 4. Checks

- Offline: `node tools/selftest/panicdrowntimer/run.ts` (effective lifetime, reset point, early give-up, wiring by source text, 7 mutants).
- Forced repro `panicdrowntimer-force` (queue `tools/harness/queues/repro-panicdrowntimer-1222.json`): the agent step `panicdrowntimer_force` calls EA's `DrownDelegate` on an interaction made for the call: at the reset point with a Rescue instance at the head of the lifeguard's queue, one pass later without it, then past the restarted timeout. Off: the wait ends at call 2, would 28516 up. On: it goes on, fixed 28517 up, and ends at call 3. Errors 0. Built, not yet run in game.
- Not covered: a real rescue at a beach (needs the lifeguard career and a drowning event).

## 5. Unbounded worlds

Nothing here depends on the world size.

## 6. Overlap

No NRaas, zoezoe or other third-party code was used. simler90's core mod carries its own copy of `Lifeguard` with the same `DrownDelegate` body (the same lost write). With that mod installed its class replaces EA's; this swap is by type and method name and applies to it the same way.
