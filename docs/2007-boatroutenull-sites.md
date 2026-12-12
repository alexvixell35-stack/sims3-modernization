# 2007. boatroutenull: the other null boat routes (interaction sites, the helm cruise, the kraken, GetOutIntoWater)

Switch `boatroutenull` (tuning `kBoatRouteNull`, default off; the swaps below go in only when it is True at load, from
`ApplyBoatRouteNull2`). On the fork these parts were docs/385 §1 (branch `fix/leadsA-1211`), docs/812 §4
(`fix/unseenlotfail-1212`) and docs/385 §4 (`fix/boatgetout-1212`). Counters 9460-9462, 9652-9653, 9662-9664.

## 1. boatroutenull: BoatAround and WaterskiDrive (inside `boatroutenull`, no new switch)

**EA** [verified, decompiled `Boat.cs`, `GameObject.cs`]: `GameObject.CreateRoute()` is `RoutingComponent?.CreateRoute()`,
so a boat disposed while its driver still sits in it (the state of all 7 natural `boatroutenull` hits, `destroyed True,
inWorld True`) gives a null route. Two more bodies use that route at once:
- `Boat.BoatAround.Run` (line ~406): after the roam's `Target.DoRoute(route)` (yields) it calls
  `Target.CreateRoute().SetOption2(...)`. Its first step, `CreateRoamingBoatPath -> CreateRoamingPathInternal`, also uses
  `CreateSubPath`'s null route without a check. `BoatAround.Definition.Test` refuses a boat with no RoutingComponent, but
  Run is not tested again.
- `Boat.WaterskiDrive.Run` (line ~1231): pushed onto the driver by `WaterskiHere` / `Waterski.Run`, so it runs after the
  driver's current interaction ends; its Test is `true`. With a destination it starts with
  `Target.CreateRoute().SetOption(...)`, otherwise the same roam.

**Fix** (switch on): a boat with no RoutingComponent at entry gets EA's failed-plan answer (BoatAround: false, its result
when the roam plan fails; WaterskiDrive: its own failed-plan tail: `Finished` exit reason, `FinishLinkedInteraction(false)`,
`WaitForSyncComplete`, false, so the skier's linked interaction ends as after any failed plan). A `NullReferenceException`
out of either body while the boat is gone now returns false (WaterskiDrive also finishes the link); any other exception,
or one with a live boat, goes on. BoatAround rides boatroamcap's `BrcRunHook` (always installed); WaterskiDrive's hook
goes in only with `kBoatRouteNull` on at load. Switch off: counted in 9462, EA throws as before. Rules:
`BoatRouteNullCore` (also used by the older `RouteBoatToLandOnWayToPosition` hook now). Self-check
`tools/selftest/boatroutenull` (8 hand mutants).

Pre-mortem: a disposed boat with its driver still seated is the bug state itself; answering false leaves the Sim in it as
the older hook does (12-07 natural hit with the switch on: the Sim got out through GetOutOfBoat). A BoatAround whose
second plan threw after a good roam now ends false instead of true: only commodity scoring differs, and EA's
`Cleanup` ends the commodity updates. No natural hit of these two sites is in our logs (none searched up); the shape is
the same as the seven. Forced repro not feasible (a boat must be disposed under a seated driver between push and run).
