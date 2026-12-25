# 2148: water slide and diving board keep one Sim's "unsafe" route verdict for everybody (poolsafelatch)

Status: built from code, default **ON** (user rule 2026-12-22 for water / swim / dive fixes), **not yet run in game**. Switch `poolsafelatch`, tuning `kPoolSafeLatch`. Counters 28648-28652 (block 28648-28655, `fixes-28648`, `kCounterSlots` 28656). Lead A2 of the 2026-12-22 water / beach code read.

## 1. EA code [verified, decompiled]

- `WaterSlide.TestRoutabilitySafety(Sim)` and `DivingBoard.TestRoutabilitySafety(Sim)` plan one route from the **asking Sim's position** to a 2-4 m ring around the landing slot, ignoring objects that intersect the slide.
- The result goes to `mIsRouteSafe` on the object. `mIsRouteSafeDirtyCache` is cleared after a success, or after the sixth failure (`mRouteAttempts > 5`). With the flag clear the method returns the stored verdict to every Sim without planning.
- Only `OnExitBuildBuyMode` sets the flag again. The three fields are not saved.
- Callers: `Slide.Run`, `Dive.Run` (a false answer plays a route failure) and `IsAllowedThrough`, the portal test of any Sim on the lot.
- `Slide.Definition.Test` and `Dive.Definition.Test` do not look at the verdict.
- EA's own text in the diving board: a failed route test "needs to be investigated and fixed as it represents a severe performance issue".

Effect: six asks from Sims that cannot reach the pool exit from where they stand (another floor, a locked room, the far side of a fence) switch the slide or board off for every Sim for the rest of the session. Sims next to it get a route failure, and autonomy keeps picking the interaction.

## 2. Fix

A hook wraps both `TestRoutabilitySafety` methods. After EA's "unsafe" answer:

- still inside EA's six tries (flag dirty): nothing;
- latched for the first time: the sim time is remembered;
- latched for 30 sim-minutes or more (`kPslHoldMinutes`, our constant): the object's cache is put back to EA's start state (dirty, 0 attempts, what `OnExitBuildBuyMode` does) and EA's method runs again for the Sim asking now.

So the new verdict is EA's own plan. A failure starts EA's six tries again, which bounds the cost at six plans per object per 30 sim-minutes. A latched "safe" verdict is left alone: a Sim that cannot route then fails on its own walk, as in EA.

All Sims, household included: the answer is EA's computation made again, nothing is skipped or faked. Player orders run EA's path.

Counters:

- 28648 latched unsafe verdicts asked again;
- 28649 of those now safe;
- 28650 would ask again with the switch off (once per hold time);
- 28651 errors;
- 28652 unsafe latches seen.

Check: `PoolSafeLatchCheck run|result`. `result` logs one line to ts3native.log.

## 3. Forced repro

`poolsafelatch-force`, queue `tools/harness/queues/force-poolsafelatch-1222.json`. Agent step `poolsafelatch_force`, per arm:

1. setup: a diving board or water slide in the world, else one from the Buy catalogue put down near the active Sim (destroyed by undo);
2. run, one command, simulated: the three cache fields set to what EA's code leaves after six failed asks, EA's method once (the fix notes the latch), that note set two sim-hours back, EA's method once more, fields put back. Off: still unsafe with 6 attempts, 28650 up. On: asked again, 28648 up.

Neither the six failed asks nor the 30 sim-minute wait are played out. An earlier form moved the clock with `clock_hour`; in the game (r43-ip21) the clock did not move, so the hold time never passed and the switch-off arm showed nothing. The present form passes the offline checks and has not run in the game yet.

## 4. Where results differ from EA

After a latch, a slide or board works again within 30 sim-minutes for Sims that can reach it. EA keeps it off until the player enters and leaves Build/Buy.

## 5. Not done

The lead also proposed that the autonomous `Test` refuses while the verdict is unsafe. `Slide.Definition.Test` and `Dive.Definition.Test` are already swapped by `simbotwatergate` (SimbotWater.cs) and gain the tired-Sim guard in `fatigueguardpool` (docs/2167). With the latch ending on its own, the remaining autonomous route failures are bounded by the hold time, so no third rule was added to those tests.

## 6. Works with, overlap

- `poolnolane` / `poolfailmemo` cover `GetInPool`, not these methods. docs/93, 125 and 269 describe the method only.
- `slideloungerwait` (docs/2147) hooks the pool-entry method and the intersect query of the same classes; no shared method.
- No NRaas, zoezoe or other third-party code was used. No known mod changes these methods.

## 7. Larger worlds

One table entry per latched object, bounded at 512; no world scan.
