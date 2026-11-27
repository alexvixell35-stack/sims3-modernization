# 693. cartrip: an unseen NPC's car drive ended mid-trip at its leg end

Status: built 2026-11-26, default off (`cartrip`, `cartriplog`). Proof: placement proven in game (99 %); **not pushed**: Sunset Valley route fails rise (GoToLot locked-portal plans), §5.

## 1. Why

docs/691 §4: 79-90 % of NPC routes of 60 m or more have a car leg, and NPCs beyond 150 m use 62-79 % of NPC sim-thread
time. The trip shortcuts (`visit`, `visitlot`, `gotolot`, `gotocommunity`, `gohome`, `rabbithole`, docs/686 §37 and
earlier) only act at the trip's start: a Sim seen then, a replan, or a trip that is not one of the hooked interactions
drives the whole way. alibiwalk (docs/691) refuses every route with a car leg.

## 2. How a car leg runs [verified, decompiled 1.67]

- `RoutingComponent.GetRouteActionForSubPath`: a `VehiclePath` of a Sim's route becomes a `GetInVehicleRouteAction`.
- `GetInVehicleRouteAction.PerformAction`: `Sim.GetVehicle(lot, false)` (an owned car; for an NPC without one
  `GetNpcVehicle`: `Vehicle.CreateTaxi` when it cannot drive, else `CarNpcManager.CreateNpcCar` (taxi model, limo for
  celebrities, or a generic NPC car)), `vehicle.PlaceAt(leg start)`, fades, `PutInDriver` / `PutInPassenger`, then
  inserts a `VehicleFollowSubPathRouteAction` whose routing object is the car.
- `VehicleFollowSubPathRouteAction.PerformAction` -> `FollowRouteAction.PerformRoute`: adaptors' `PreRoute`
  (`VehicleScriptAdaptor.OnAboutToStartFollowingRoute`: `TriggerOnPreCarFollowRouteEvent`, `vehicle.OnRouteStarted`),
  `RouteStart`, the Sim's task sleeps until the steering adaptor's stop, `PostRoute` (`PostScriptAdaptorRoute`,
  `OnRouteFinished`: Seasons stats only for a `Car`, `TriggerOnCarSequenceFinishedEvent`: canes, backpacks,
  GoHereWith listen). `KillType.Success` -> `ContinueAndPopPath`.
- `FollowRouteAction.Kill(killType, stopMode)` sets the kill type, stops the steering and wakes the task once the stop
  event is sent; `RoutingComponent.KillRoute(true)` is the same call on the current action.
- `DoRoute` pops the leg and pushes the next path: the Sim is in `SittingInVehicle`, so its standing transition
  `Vehicle.GetOutOfVehicle` runs (`GetOut` at the car's spot; NPC cars and taxis are released and destroyed, a taxi's
  pool driver drives off through `DriveOffscreenAndRelease`, owned cars stay), then the planned last walk.
- Cars do not park at the end of a Sim's leg (`GetLotToParkAt` is used by bikes, boats, motorcycles only).

## 3. Design (as built)

`CarTrip.cs`, rules in `CarTripCore.cs` (offline selftest `tools/selftest/cartrip`).

- **Where:** the existing `VehicleLegHook` (RouteSources.cs, swaps `VehicleFollowSubPathRouteAction.PerformAction`): no
  new patch. `CtBegin` before EA's body tracks the drive; `CtAfter` after it finishes a cut drive.
- **Tracked drives (CarTripCore.Track):** a human NPC (never household or selected: `IsPlayerSim`) in a `Car` that is not
  a UFO, carpool / limo / school bus (`CarpoolWithDriver`, they serve household Sims), service car (`CarService`),
  moving van or driverless traffic car (unseentraffic's), a Sim not created by a service, no rider but EA's pool driver
  (a taxi), no followers, no GoHereWith group, and a route with a walk after the leg (a car-only route has no get-out
  for EA to finish with). The leg end, its direction and the route end are read from EA's plan at the start.
- **Pass:** an alarm every `kCarTripCheckMin` (0.25) sim-min (NeverPersisted, restarted on a new world) runs over the
  tracked drives (64 max; drives whose Sim task never came back are swept). A drive still the Sim's current route action,
  not killed, with at least `kCarTripMinM` (80) m of the leg left, with the car, the leg end and the route end off the
  active lot and the active household's lot, is asked of camsafe.
- **Camera (camsafe):** `CsDecideRider(sim, car, legEnd, routeEnd)`, new in CamSafe.cs: CsDecide's NPC rule for a Sim
  seated in a vehicle (TownieUnseen refuses any posture but standing): IsPlayerSim / selected refused, seated in this
  car, not in a hidden room, the camera half by `CsTownieCamera` (camsafe's margin, recently-seen hold and jump pause;
  camsafe off = the old test, `UcOnScreen` + `FarFromViewers`), the car off screen, both ends away from every viewer.
  It is asked on every pass, so a drive seen at its start (the Sim left its home lot in view) is cut once it is out of
  view: the mid-trip case.
- **The cut (v2, s676):** the car, with the Sim seated, is first set at the leg end (`CtPlace`: `Car.PlaceAt`, behind a
  fade when `CsSnap` says the Sim or the end came into view), then `Kill(Success, kStop_Hard)` on the drive's action. v1
  killed first and moved the car afterwards: EA's stop gets the Sim out of the car where it stands (s675: Sim parent null
  after every kill), so every v1 Sim stepped out mid-road (§5). v1 detail: `Kill(Success, kStop_Hard)` on the drive's action (RoutingComponent.KillRoute(true)'s call): EA's
  `PostRoute` and the car-sequence events run as for any finished drive. In the Sim's own task, after EA's body
  returns `ContinueAndPopPath` (or `...AndReplan`), the car is set at the leg end facing the planned stop direction with
  `Car.PlaceAt` (EA's get-in call for putting a car on the road: `PlaceVehicleAt` + idle audio), behind a 0.3 s fade
  when `CsSnap(sim, legEnd)` says the Sim or the end came into view since the decision. Any other result (cancel, route
  fail, the Sim no longer seated) keeps EA's result and the car where it stopped (`kill lost`).
- **End state:** EA's own: DoRoute pops the leg, `GetOutOfVehicle` at the curb the plan picked, EA's car release (NPC
  car / taxi destroyed, the taxi's pool driver drives away, an owned car stays), the planned last walk to the lot, the
  interaction's arrival. A camera that arrives sees a Sim getting out of a car near its lot or walking from the curb.
- **Not touched:** motives, the interaction, EA's driver pool and car managers, tuning, saves (nothing saved; a load
  starts with an empty table: a drive in progress at save time is EA's after the load).
- **cartriplog** alone (compare mode): the same tracking and passes, counts what would be cut, and measures every
  tracked drive (real s, sim-min, metres), concurrent drives per pass and the NPC car spawn (`Sim.GetVehicle`, timed in
  VehicleLeaks' existing hook). Behaviour unchanged.

Rejected alternatives: (a) cutting the car leg at DoRoute (alibiwalk's place) would also skip the spawn and get-in, but
acts only at the route's start, the shortcut the trip shortcuts already cover; (b) skipping `PerformRoute` outright
(killing before the route starts) skips `PreRoute` / `PostRoute` and the car-sequence events that canes, backpacks and
GoHereWith pair; (c) a teleport of the Sim out of the car leaves EA's get-out and car release undone.

## 4. Tunables, counters, check

| Tunable | Default | Meaning |
|---|---|---|
| `kCarTrip` / `kCarTripLog` | false / false | switches `cartrip` / `cartriplog` |
| `kCarTripMinM` | 80 | least metres of the leg left for a cut |
| `kCarTripCheckMin` | 0.25 | sim-minutes between passes |

Counters 4960-4979 (docs/registry.md). `CarTripCheck result` prints them with the side statistics; `run` evaluates
CarTripCore. Repro `cartrip-check`.

## 5. Measurement and A/B

Setup (all arms): s642's (merged asi ci-45754579321 + its ini through storm-ab-ini.sh, heap 512, 30 min route storm seed
156, new game from the world file, camsafe ON, alibiwalk off, probes `[UnseenProbe] Bands` + TaskSeam + AnimPhase Split,
camera still 15 min, then the forced camera case). One game at a time; after each arm another agent's queued run went
first. "Bin pair restored" in every arm.

### 5.1 What an unseen NPC car trip costs (off arms s670a SV, s670c BP, `cartriplog`) [measured]

| | Sunset Valley | Bridgeport |
|---|---:|---:|
| NPC car legs followed (30 min) | 5,146 | 6,105 |
| tracked (plain NPC car, no riders) | 4,281 | 5,398 |
| refused: bike / UFO, carpool / service / traffic, riders / group | 544, 51, 270 | 399, 194, 114 |
| finished drives: mean length | 468 m | 677 m |
| mean drive time, sim-min (real s, truncated per drive) | 15.2 (1.5) | 20.6 (2.6) |
| NPC drives on the road at once | 5.0 | 9.2 |
| **car spawn `Sim.GetVehicle`, per NPC get-in** | **3.4 ms** | **3.0 ms** |
| car spawn, sim thread total | 17.3 s / 30 min = **~9.6 ms/s** | 18.2 s = **~10.1 ms/s** |
| would cut (unseen, >= 80 m left) | 1,335 (536 km) | 3,363 (2,291 km) |
| of them at the first pass / later in the drive (mid-trip) | 635 / 700 | 2,973 / 390 |
| NPC sim-thread ms/s, all bands (unseen bands loco + pose + Sim task + autonomy) | 278 | 368 |

Not isolated: the drive's own per-tick car update (cars are "other" agents, no per-car probe in the storm setup; docs/143
measured all unseen other agents at 11.4 ms/s in BP before unseentraffic), the Sim's pose while seated (inside the bands),
get-out (animation and fade waits), the car plan (route worker). The Sim's task sleeps during the drive (no script cost).

### 5.2 A/B (on arms)

| run | world | build | cut | placed | kill lost | NPC route fails (sim_health) | GoToLot locked-portal plan fails | NPC band ms/s | game hitches (ms) | late-seen |
|---|---|---|---:|---:|---:|---:|---:|---:|---|---:|
| s670a | SV | log (off) | - | - | - | 415 | 97 | 278 | 3 (1,174) | - |
| s670b | SV | v1 | 1,259 | 0 | 1,259 | 765 | - | - | - | 0 |
| **s676b** | SV | **v2** | 1,189 | **1,173** | 16 | **607** | **538** | 269 (-3 %) | 3 (1,566) | 1 |
| s670c | BP | log (off) | - | - | - | 305 | 0 | 368 | 2 (664) | - |
| s670d | BP | v1 | 3,690 | 0 | 3,690 | 248 | - | - | - | 0 |
| s676d | BP | v2 | crash at 6 min (no fault line; not the known 12-15 min BP crash pattern, unattributed) | | | | | | | |
| **s677d** | BP | **v2** | 3,657 | **3,618** | 38 | **206** | 0 | 376 (+2 %) | 3 (1,419) | 1 |

(s671b-s674b: diagnostic runs that by a script slip ran the v1 package; s675b (8 min, numeric reasons) found the cause of
v1's lost kills: result ContinueAndPopPath 309 / AndReplan 8, Sim parent null 313 of 317.)

Readings:
- **Placement works (v2):** 98.7 % (SV) / 98.9 % (BP) of cut drives end with the car at the leg end and the Sim out of it
  there (EA's stop gets it out beside the car: "ends out" 1,173 / 3,618; "seated" 0); the rest are cars or Sims gone
  before the stop (27) and a few results EA terminated (11). Errors 0. Late-seen (on screen within 3 s after a move) 1
  per arm; snaps 1 (SV) / 0.
- **Sim-thread cost:** no measurable change (-3 % SV, +2 % BP NPC band time; run-to-run noise is larger). As expected from
  5.1: the drive itself is cheap on the sim thread; the cut saves trip time (~2,500 km / ~3,000 sim-min of driving per
  30 min in BP), not CPU.
- **Route fails: SV up, BP down.** SV 415 -> 607 (v1 765); the rise is GoToLot plans failing with
  FailedBecauseDestinationPortalLocked (97 -> 538, spread over many NPCs, top Sim 47). BP 305 -> 206, no such fails in either
  arm. Cause [inferred]: an NPC whose GoToLot target is closed to it (locked door) retries the trip; EA's drive spaced the
  retries ~15 sim-min apart, the cut makes them back to back. Not checked per Sim.
- **Not pushed** (task rule: SV route fails must be no higher than the off arm). Next: confirm the retry loop per Sim
  (log the GoToLot target lot and its lock state at each r18 fail), then either leave drives whose trip target refuses
  the Sim (`Lot` portal locked for it) to EA, or ask EA's own GoToLot test before cutting; rerun SV.

Proof status: **built, placement proven in game (SV + BP), no CPU gain measured, SV route-fail regression open; default off.**

## 6. Lead: NPC car spawn cost (not built)

`Sim.GetVehicle` for an NPC get-in (timed in VehicleLeaks' existing hook, cartriplog arms s670a / s670c, 30 min each)
costs 3.0-3.4 ms per call on the sim thread: 5,148 calls / 17.3 s (SV), 6,105 / 18.2 s (BP), about 10 ms/s in both
worlds [measured]. Most of it is `CarNpcManager.CreateNpcCar` / `Vehicle.CreateTaxi` building a new car object for an NPC
without an owned car, destroyed again at the get-out [inferred: spawn and fetch are not split]. Reusing or pooling NPC
cars for unseen drivers (keep a released car out of world and hand it to the next NPC get-in of the same model) is a
lead for a separate fix; not built here.
