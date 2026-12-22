# 2643. boatskireboard: a failed re-board after waterskiing no longer strips the boat's driver

2026-12-22. Built from decompiled code, self-checks and builds pass, NOT RUN in game. Switch `boatskireboard`
(tuning `kBoatSkiReboard`, ts3fixes, default ON: EA bug fix, state repair; water / boats rule of 12-22). Counters 29140-29143
(block `fixes-29140`, 29144-29149 spare). Source: `mods/ts3fixes/src/BoatSkiReboard.cs`, check `BoatSkiReboardChecks.cs`,
forced repro `boatskireboard-force` (`tools/harness/queues/force-boatskireboard-1222.json`).

## 1. Cause [verified, decompiled Boat.cs, BoatMultipleOccupancy.cs]

- `Boat.WaterskiDriverSki.Run` (the driver hands the helm to a teen-or-older passenger and skis): the driver goes into the
  water (`GetSimIntoWaterskiingPosition`), the passenger becomes driver (`BecomeDriver`), the skier runs `WaterskiSki`.
- `WaterskiSki.Run` ends by pushing `BoardBoat` (RequiredNPCBehavior, not cancellable by the player) with
  `ShouldReplaceDriverAfterBoarding` set when the skier started in the water: the old driver gets back in and takes the helm.
- `BoardBoat.Run` calls `RouteToAndGetIn`, then `BecomeDriver(Actor)` whenever `ShouldReplaceDriverAfterBoarding` is set,
  whatever the route returned.
- `Boat.BecomeDriver` handles the current driver first: cancels its interaction, fades it out, stops its animation,
  `ReleaseSimRef` (`Driver = null`) and detaches it from the seat. Only then does it read the new driver's posture and return
  when it is not `SittingInBoat`. That return skips the block that re-seats the old driver as a passenger, and the `finally`
  only fades the new driver in.
- Result when the skier could not get back aboard (route failure, the boat moved, a cancel or exit reason): the stand-in
  driver stays invisible, detached, in a `SittingInBoat` posture of a boat whose driver and passenger lists no longer hold it;
  the boat has no driver. Only a reset repairs it.
- Second shape of the same call: nobody at the helm when the skier boards, so it gets in as driver and `BecomeDriver` is
  asked to make the driver the driver. EA then waits on the caller's own running interaction (it cannot end, about 30 waits)
  and gives up; with no current interaction it would release the Sim, seat it as driver and add it again as a passenger.

## 2. Fix

A hook on `Boat.BecomeDriver(Sim)` does EA's posture check first:
- new driver null, or not seated in THIS boat while the boat has a driver: nothing happens, the driver keeps the helm
  (counter 29140);
- new driver already the driver: nothing happens (29141);
- every other call runs EA's code unchanged: the successful re-board, `WaterskiDriverSki`'s handover to a seated passenger
  (the only other caller; the old driver is already in the water, so `Driver` is null there), a call with no driver aboard.

No route, teleport, timing or tuning change; no player order is touched (the re-board is EA's own uncancellable push). It
applies to all Sims: it is an EA bug fix that leaves state as EA's success path would (CLAUDE.md household rule, docs/1024).
The hook goes in only when the switch is on at load; flipped off at runtime it counts "would" (29142) and runs EA's code.
`BecomeDriver` yields (fades, idle waits): swap-stack row "yes", stub remap.

## 3. Checked and left alone

- `WaterskiDriverSki.Run` leaves the skier faded out (`fadeIn: false`) and fades it in itself when the `WaterskiSki`
  continuation could not be pushed. Its empty `Cleanup` is deliberate (the skier must stay faded until the continuation runs).
  [verified, InteractionQueue] a queued continuation that is dropped later (run-time test failure through
  `OnValidInteractionFailed` -> `DeQueue`, a cancel, a queue clear) goes through `CleanupInteraction` -> `Cleanup`, and
  `WaterskiSki.Cleanup` fades the actor in; only a suspension skips cleanup, and the instance then stays queued. No fade-in
  repair is needed, so none is built.
- Overlap: no other switch hooks `BecomeDriver` or `BoardBoat.Run` (boatgetout / boatgetoutguard hook `GetOut`,
  boatlandstuck `GetOutOfBoat.Run`). boatdriverhandoff (docs/2644, own branch) calls `BecomeDriver` for a seated passenger
  only, so this guard never refuses it.

## 4. Proof

- Offline: `BoatSkiReboardCheck run` rows; builds, fix-repro-check, swap-stack-audit, queue dry-run.
- Forced repro `boatskireboard-force`: an NPC boards a fresh speedboat as driver (EA's Board Boat), another NPC stands on the
  shore; the agent calls EA's `BecomeDriver` for the shore Sim on a script task (the call `BoardBoat.Run` makes after a
  failed re-board). Off: driver stripped (`verdict: BROKEN`, would 29142 up). On: driver kept (`verdict: FIXED`, fixed
  29140 up). Errors 0. Not yet run in game.
- Worlds: no world-size assumption; per-call check only.
