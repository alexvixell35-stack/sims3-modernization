# 2644. boatdriverhandoff: a driver who swam ashore hands the helm to a passenger

2026-12-22. Built from decompiled code, self-checks and builds pass, NOT RUN in game. Switch `boatdriverhandoff`
(tuning `kBoatDriverHandoff`, ts3fixes, default ON: improvement under the water / boats rule of 12-22, "clipping is ok if
smooth and they can be turned on by default"). Counters 29150-29156 (block `fixes-29150`, 29157-29159 spare). Source:
`mods/ts3fixes/src/BoatDriverHandoff.cs`, check `BoatDriverHandoffChecks.cs`, forced repro `boatdriverhandoff-force`
(`tools/harness/queues/force-boatdriverhandoff-1222.json`).

## 1. What EA does [verified, decompiled SwimmingInPool.OnExitPosture]

When a Sim leaves the ocean swim posture while it still is the "driver in the water" of its reserved multi-seat boat (it
jumped off and now walks ashore or is routed out), and it is not re-boarding that boat:
- every passenger gets EA's Get Out Into Water at CriticalNPCBehavior, not cancellable by the player;
- the Sim waits up to `kWaitTimeForBoatDriverToWaitForBoatOnOceanExit` (20) x 30 ticks for the boat to empty;
- empty: the boat is parked at the Sim's home lot; not empty (a passenger could not get out, e.g. holding an object): the
  boat stays at sea with no driver and EA clears its water claims, so nobody is expected back.

EA logic works as written; it plays badly: one Sim swimming ashore throws its whole family into the sea, or strands them.

## 2. Change

Before EA's `OnExitPosture` runs, for exactly that case (ocean; reserved boat is a `BoatMultipleOccupancy` with no driver;
its `DriverInTheWaterSimId` is this Sim; the Sim is not running Board Boat on it; at least one passenger), take the first
able passenger:
- human, teen or older (EA's `ValidAgeToUse` for multi-seat boats);
- seated in this boat, not already running Get Out Of Boat;
- of the boat's home lot (Board Boat's own rule for anyone who boards or takes over);
- no player-ordered (non-autonomous) interaction in its queue: such passengers are never touched (counter 29155).

Then, in EA's own order from `WaterskiDriverSki.Run`: end the passenger's current interaction (exit reason, at most 31 waits
of 30 ticks, the shape of `CancelAndWaitForInteractionToFinish`), call EA's `Boat.BecomeDriver` (fade-out, seat swap, fade-in),
and once it drives clear the swimmer's claim the way Board Boat's take-over-as-driver does (`DriverInTheWaterSimId` 0, the
swimmer's reserved boat null). EA's `OnExitPosture` then finds no reserved boat and leaves the boat where it is, with its new
driver; the other passengers stay aboard. Passengers' swimming claims (`PassengersInTheWater`) are kept, so Sims still in the
water can board again.

EA's code runs unchanged when no passenger is able (29151), when the handover fails (busy passenger, nobody seated after the
wait, or no yielding context; 29154), or on any error (29153). No tuning value, route or walk teleport; `BecomeDriver`'s seat
change is EA's own swap. Applies to all Sims: a household passenger takes the helm instead of a forced swim (EA-plausible:
EA's take-over and waterski handover do the same; no fake, no save change). The hook goes in only when the switch is on at
load; flipped off at runtime it counts "would" (29152, an able passenger was aboard) and runs EA's code.

A driver who starts a dive or windsurfing also leaves the swim posture (EA ends it with `Posture = null` in `ScubaDive.Run`; the
board's `PutInDriver` does the same), but he comes back up to his boat. The handover does not run then (29156, corrected
2026-12-22): before, a dive gave the helm and the claim to a passenger, and the diver came up without his boat. EA's own handling
of the passengers during a dive is changed by `diveboatwait` (docs/11100, own branch), where the boat waits for its diver.

## 3. Overlap

- diveboatwait (docs/11100) wraps the same method and hides the diver's claim from everything inside it for the dive. Either order
  of the two hooks gives the same result: a dive never reaches the handover.
- boatskireboard (docs/2643, own branch) guards `Boat.BecomeDriver`; this call has no driver aboard and a seated passenger,
  so that guard lets EA's code run. Each branch works alone.
- boatstaleswimmer hooks `BoatMultipleOccupancy.OnRouteStarted` (`PassengersInTheWater`), not touched here. posturepopcycle
  calls `OnExitPosture` itself; that reaches this hook the same way.

## 4. Proof

- Offline: `BoatDriverHandoffCheck run` rows; builds, fix-repro-check, swap-stack-audit, queue dry-run.
- Forced repro `boatdriverhandoff-force`: two NPCs of one home lot get the helm and a seat of a fresh speedboat (EA's
  `PutInDriver` and `PutInPassenger`); the driver jumps in (EA's get-out); once it swims with the claim, a script task ends its swim posture
  (EA's `OnExitPosture`). Off: passenger sent into the water (`verdict: BROKEN`, would 29152 up). On: passenger drives
  (`verdict: FIXED`, fixed 29150 up). Errors 0. Not yet run in game.
- Worlds: per-event check only; no world-size assumption.
