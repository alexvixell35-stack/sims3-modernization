# Handoff: clouded other Sims, package VH: vehicles (2026-12-28), game side built, last checks open (see "Game side built")

Branch `feature/clouded-vehicles-1228` from `0e16447ff` (package P). Done: gates 2, 3 and 6 for cars, the pure rule, its selftest.
**Not done: the game side. Nothing calls the rule; vehicles hold their lot exactly as before, and package P's vehicle row is still there.**

## Gates (S = `Sims3GameplaySystems.il`, 1.69)
| Gate | Answer |
|---|---|
| 6, versions [verified] | Same IL in 1.67 and 1.69 (offsets and local types not compared): `Car.GetOut` (3), `Vehicle.GetOut` (4), `RoutingComponent.KillRoute`, `IsRouting`, `GetDestinationLot`, `VehicleScriptAdaptor.PostRoute`, `CarNpcWithNpcDriver.OnRouteFinished` / `Release`, `Vehicle.PutIn`, `OnRemoveSimFromVehicle` (Vehicle, Car), `GetSidewalkPositions`, `IsValidGetOutPosition`, `DriveAwayInServiceCar.Run` |
| 2, access [verified] | `Vehicle.GetOut(Sim)` and `(Sim[])`, `KillRoute(bool)`, `NpcDriversManager.IsNpcDriver` are public. `Release`, `ShouldRelease`, `ReleaseSim` are family, `ReleaseNpcCar` is a private class. `PutIn` sets `RoutingParent` and takes the driver or passenger slot; the parent call itself was still not seen |
| 3, service car [verified] | No double destroy by the get-out: `CarService.ShouldRelease` (S:2462527) always returns false, so only the `finally` of `DriveAwayInServiceCar` (S:1724692) destroys the car. That `finally` also fades out a worker without a virtual home and removes him from the world: EA's normal end. `DriveAwayInNpcCar` drops `DoRoute`'s result, so a killed drive ends like a finished one |

`FollowRouteAction.Kill` (S:653631) acts once, tells the steering, path and script adaptors, and wakes the action (corrected in answer 1: only once the stop event was sent). No sleep in its body; the adaptors' own `Kill` were not read.

## What the reads change in the design
1. **NPC driver (taxi).** Design step 4 takes the driver out last. EA does not: with a pool driver, `CarNpcWithNpcDriver.OnRouteFinished` (S:1494031)
   gets only the passengers out, then `Release` (S:1494068) queues `ReleaseNpcCar` on the driver, who drives off and releases the car.
   Taking him out ourselves destroys him inside `ReleaseSim`, and `Car.GetOut` then goes on to `PopPosture` and `FadeIn` on the destroyed Sim. Use passengers only.
   Open: a taxi with only its driver, and `DriveOffscreenAndRelease` (not read).
2. **Own car.** `CarOwnable.OnRouteFinished` (S:2448057) does nothing, and so does not `Park` the car, when `Driver` is already null.
   Our get-out before EA's route end therefore leaves the car unparked in the street.
3. **Proposal, to be checked first:** when a route runs, only call `KillRoute(false)` and let EA's own `PostRoute` / `OnRouteFinished` get everybody out and park the car.
   It is asynchronous: answer `kPush` and follow it with a time limit, as package P does for pairs. `GetOut` by us only for a vehicle that is not routing.
   Facts 1 and 2 are then covered by EA. It could also cover bike, boat and hover train, whose `OnRouteFinished` get their Sims out too.
   Read before: that `PostRoute` runs after a kill of type 2; whose component holds the route when a Sim drives his own car; whether `GetLotToParkAt` can pick a clouded lot.
   If it holds, `kKillGetOut` becomes "kill and wait" and the 10-minute grace stays.
4. **No good place found.** `Car.GetOut` still calls `SetPosition` with the raw sidewalk position, without any sign of failure. The lot test after the get-out is required.
   [inferred] `LotCurrent` is right in the same tick.

## Files
`mods/ts3fixes/src/CloudedOtherSimsVehicleCore.cs` (`Plan`, `Done`), `tools/selftest/othersims-vehicle/` (`node tools/selftest/othersims-vehicle/run.ts --mutate`: passes, 14 mutants killed).
`Plan` follows the design's table, not proposal 3.

## Next builder (old, replaced by "Corrected build list" at the end)
1. The three reads of proposal 3, then choose kill-and-wait or the design's get-out.
2. `CloudedOtherSimsVehicle.cs` (prefix `OsVh`): kind test `v is Car` (`CarMotiveMobile.GetOut` S:2453075 only adds motive clean-up, so it counts as a car); `CqHousehold` for every occupant and the owner,
   asked again before the act; `TownieUnseen` for every occupant; one record per vehicle (first round seen on the lot, last failure), memory only.
3. Shared edits: `OsRideHold` (`CloudedOtherSimsMover.cs`) asks `OsVh` instead of P's vehicle hold; `OsReset` clears the records; `OsStep` polls; the push loop in `OsPass` calls `OsPairPush` for every push and needs a vehicle branch.
   "Getting into a vehicle" (only `RoutingParent` set) stays a hold.
4. `kCloudedOtherSimsVehicleGraceMin` 10 in `Instantiator.cs` and `tools/setup/build-fixes.ts`; source rows in the selftest; the household, seen and lot tests as mutants.
5. Selftests othersims, othersims-mover, othersims-pairs, householdexempt; compile for 1.67 and 1.69.

Still on hold, `GetOut` not read: bike and motorcycle S:1487621, boat S:836411, broom S:1193305, hover train S:1284302. Parked NPC vehicles (gate 4): not read.
At the fold: `selftest-pure.txt` / `CSC` rows, docs/51, docs/12392, PLAN.md, index, game proofs.

## Answer 1: does proposal 3 hold? Only in part (S = 1.69 lines)

**Verdict: "kill the route" is the right first step, but it is not enough alone. The rule becomes: kill, wait until the route is gone, then `GetOut` for whoever still sits in the car (never the pool driver).**

- **`PostRoute` runs after a kill of type 2 (Cancel).** [verified] `PerformRoute` (S:653161) calls the steering, path and script `PostRoute` for every kill type once `PreRoute` ran; no test for a seen Sim, a camera or a lot in `PerformRoute`, `Kill`, `SteeringAdaptor.Kill` or `VehicleScriptAdaptor.PostRoute`.
- **It is not synchronous and has no time limit of its own.** [verified] The Sim's task sleeps without limit (S:653267). `Kill` wakes it only when the stop event was sent (S:653674). `SteeringAdaptor.Kill` (S:407684) calls `Route.Stop`; if that answers false the wake is immediate, if true the wake waits for the native stop event (`HandleEventStopped`, S:408385). So the earlier line "wakes the action" is only true for the first case.
- **Time.** [inferred] One pass of the native mover plus one turn of the Sim's task: seconds, not minutes. The feature `cartrip` (docs/693) uses the same kill, with type 1, on unseen NPC cars in game runs. A held native mover delays it (ledger I-202-42-2). Our limit covers the rest.
- **EA skips `OnRouteFinished` for some routes.** [verified] `VehicleScriptAdaptor.PostRoute` leaves it out when the route has option `0x80` (S:815101). `CarRoutingComponent.CreateRoute` sets that option (S:825351), so every route a car makes for itself ends with everybody still inside. A leg of a Sim's own route does not get it there. It is the only place found that sets exactly this constant; a combined constant was not searched for.
- **Which component holds the route.** [verified] A normal trip: `GetInVehicleRouteAction` (S:1775731) inserts the car leg into the list of the **Sim's** component (S:1775988-1775991). `IsRouting` only tests that list (S:820197), so `car.RoutingComponent.IsRouting` is false on a normal trip. When the car makes the route, or the Sim starts a route while `RoutingParent` is the car (S:820706), the list is the **car's**. Always test and kill both: the car's component and that of each occupant.
- **`GetLotToParkAt` cannot pick a clouded lot after our kill.** [verified] It returns null when the route did not succeed (S:828717), and type 2 is never a success (S:815114). With `KillRoute(true)` it could pick the lot at the end of the route: do not use true.
- **After Cancel the trip is over.** [verified] `PerformRoute` answers 0, `DoRoute` clears its list and returns false. The get-out before the last walk does not run.

| Car | Who gets out | Who drives off | Where the car ends |
|---|---|---|---|
| Own car (`CarOwnable`, S:2448057), Sim's own route | EA: all occupants | nobody | `Park(null, driver)` (S:2447731): into the driver's inventory. [verified] If the inventory refuses it (S:2447787, result dropped), the car stays where it stopped |
| Taxi and other cars with a pool driver (`CarNpcWithNpcDriver`, S:1494031) | EA: passengers only | the pool driver, by `ReleaseNpcCar` | destroyed with the driver at the end of `DriveOffscreenAndRelease` (S:1494120) |
| The same class, driven by the townie himself | EA: all occupants | nobody | released and destroyed after the last get-out (`ShouldRelease` S:1493997, `Release` S:1494068) |
| Taxi with only its driver (already driving off) | nobody | killing it only shortens the drive: `DriveAwayInNpcCar`'s result is dropped, then `Release`, driver released and destroyed, car destroyed | destroyed. [verified] |
| Service car, `DriveAwayInServiceCar` | nobody at `PostRoute` | nobody | the `finally` (S:1724692-1724818) removes the worker and destroys the car |
| `CarNpcWithNoDriver` (S:2461621) and other service drives | the class has no own `OnRouteFinished`: nobody [verified]; our `GetOut` afterwards | nobody | `CarNpcWithNoDriver` releases itself (`ShouldRelease` always true, S:2461840) unless a subclass such as `CarService` says no |

## Answer 2: a car that stands still with Sims in it and no route

**We take them out with the public `Vehicle.GetOut(Sim)`, one at a time: passengers first, the driver last, never the pool driver.** Check the car and the next Sim again after every call.

- `Car.GetOut` (S:1283322) does nothing for a Sim whose posture container is not this car. Otherwise: `RoutingParent` null, unparent, set the position, `ReleaseSim`, `PopPosture`, fade in. No sleep seen in the method itself. [verified]
- It must not run while a route list is still filled: EA's own route end then works on the same Sims. [inferred]
- **Taxi with a pool driver:** the last passenger out makes `ShouldRelease` true (S:1493997) and EA queues `ReleaseNpcCar` on the driver. Nothing more for us to do. [verified]
- **Taxi with only its pool driver, standing:** do not take him out. Hold for the time limit; if the car still stands, call the public `DriveOffscreenAndRelease` only from the driver's own task, by queuing EA's `ReleaseNpcCar`. That class is private, so it needs reflection. [inferred, not tried]
- **Own car:** `GetOut` alone does not park. Afterwards call `Park(null, driver)` once (S:2447731, from `IOwnableVehicle`): with a null lot it goes straight to the driver's inventory and never looks for a parking space. Pass the remembered driver: with no lot and no driver it does nothing. [verified] `CarOwnable.Release` (S:2448041), which runs after the last get-out, was not read.
- **`CarNpcWithNoDriver`:** `ShouldRelease` is always true (S:2461840), so already the first get-out calls `Release`, with others still inside. [verified] Its `Release` was not read. Until then only a car with one occupant of this class may be emptied; `CarService` and its subclasses are safe (always false, S:2462527). This is an open read, not a permanent exception.
- `FireEngine` (S:2451613) and `FoodTruckBase` (S:2282011) have their own `ShouldRelease`, not read: same limit.

### Police car with an officer and a teen

`PoliceSituation.PoliceCar` is a `CarService` (S:1166400); `CarPolice` comes from `CarServiceWithSiren`, `CarService`. So getting people out never destroys it. [verified] What destroys it is the police `CleanUp` (S:1166499), reached through `Situation.Exit` (S:383638), and it takes nobody out. [verified]

Order, all behind one household question for **every** teen of the situation, the caller, the officer and every occupant. One household, selected or unknown Sim: hold, nothing is touched, also no kill.

1. VH: `KillRoute(false)` on the car's component and on each occupant's. Wait until all lists are empty.
2. Ask the police rule again: the officer's task has run on and the situation may have changed state or ended by itself.
3. VH: `GetOut` for every teen, then for the officer. The teen goes first so that a failure on the officer never leaves the teen alone with a car that will be destroyed. [inferred: no EA rule asks for this order]
4. Check for each: parent null, `RoutingParent` null, posture no longer in the car, Sim still valid. One failure: hold, no `Exit()`.
5. Police package, its order unchanged: topic and buff, police `Exit()` (destroys the now empty car), `MakeSimGoHome(teen, false)`.

Steps 3 to 5 run in one pass without a wait between them, so nobody can get back in. The police package's own "teen in the car" hold stays as the last guard before `Exit()`.
Its 120 sim-minutes limit stays the trigger; VH's 10-minute grace does not apply to police cars.
Not read: which component drives the police car with a teen in it. Step 1 covers both.

## Answer 3: the other vehicles

Rule tested: kill, wait, then `GetOut` for whoever is left.

| Vehicle | EA's route end after our kill | Holds? | What differs |
|---|---|---|---|
| Bicycle (S:1488372, `GetOut` S:1487621) | driver out, `Park(null, driver)` (S:1488478): inventory | yes [verified, but see 1] | `GetOut` has the same shape as the car's, with a sidewalk position |
| Motorcycle, scooter (S:1489321) | all occupants out, then `Bicycle.Park` | yes [verified, but see 1] | `Motorcycle.Park` S:1489250 has its own overload, not read |
| Taxi bikes (S:2443809, child S:2444384) | driver out only | yes for the get-out [verified] | their `Release` (S:2443823, S:2444398) and `Bicycle.ShouldRelease` (S:1488360) not read: whether the bike disappears is open |
| Broom (S:1193579, `GetOut` S:1193305) | rider out, then its own `Park` | yes for the get-out [verified] | `Park` (S:1193816) may put the broom in a broom stand and checks for a yielding context (S:1193876). EA's route end runs in the rider's task, which is fine; **we must never call the broom's `Park` from our pass** |
| Hover train (S:1284642) | all occupants out | yes for the get-out [verified] | `GetOutHoverTrain` (from S:1284319) and `ShouldRelease` (S:1284282) not read; no parking |
| Boat, single (S:1484695), boat taxi (S:839867) | occupants out by `Boat.GetOut` | **not yet** | see 2 |
| Boat with several places (S:2643395) | no own `OnRouteFinished` found by name | open | read its base class first |
| Houseboat | it is a lot, not a vehicle on a lot | hold | houseboat lots are outside clouding in this release (docs/370) |

1. [inferred] Bikes, brooms and the hover train use the same `VehicleScriptAdaptor`. The boat has its own (`BoatScriptAdaptor.PostRoute`, S:655168) and its own route action.
2. `Boat.GetOut` (S:836846) looks for land when the boat is not in water deep enough for its state, then for a place in the water. If it finds neither it calls `SetObjectToReset` on the Sim (S:836921-836929). [verified] The branch before it was only read in outline. A reset is what package P dropped. A builder needs a test of the same two questions before the kill: `GetAlternativeLandPositionForSim` and `CanSimGetOutIntoWater`; their access was not read. If the answer is no, let the boat sail on and ask again. That is a wait for a better place, not an exception for boats.

The kind test therefore opens in this order: car, bike and motorcycle, broom, hover train, boat.

### Parked NPC vehicles with nobody in them

- They do not hold a lot through the "other Sims" rule: that rule only asks Sims. [verified] They did hold NPC homes as `resident vehicle` (docs/990 table and section 3.3; `CloudedCore.cs:276`).
- `kCloudedKeepVehicles` (on, `Instantiator.cs:1088`) lets such a home go out: the vehicle and its parking space or rack stay behind as kept objects. By that design unloading does not lose it. [inferred: read in our docs and the switch text, not in a run; docs/370 section 217 says NOT RUN at the time it was written]
- A vehicle that is a leftover on a lot, for example an own car that did not fit into the inventory: `CloudedLeftovers.cs:61` passes it as `keepKind`, so it is never deleted as trash. [verified] Whether it is then moved or left was not followed.
- VH does nothing for a vehicle without occupants.

## Answer 4: the route end never comes

State then [verified, S:653631, S:407684, S:821390]:

- The kill type of the action is 2 and stays 2. **A second `KillRoute` does nothing**, also not with `true`.
- The Sim's task still sleeps without a limit. The route list is not empty, so `IsRouting` stays true on the component that holds it.
- Everybody is still seated, the car is where it stopped, `PostRoute` did not run. Nothing is half done.
- The way out is EA's own reset: `DoRoute` catches the reset and clears the list (S:821357-821374). We do not cause one.

What we do: no second kill and no `GetOut` while a list is filled. After the time limit (proposed 10 sim-minutes) the answer is hold and one log line, `why=route end did not come`, once per vehicle. The lot stays loaded.
If the lists empty later, the next pass goes on with `GetOut`. If the vehicle is destroyed or empty, its record is dropped.

Other failures, all hold with one line and the retry time:

- `GetOut` left somebody seated: `why=get-out failed`.
- The Sim is out but still on the lot: normal. He is asked under his own type in the next pass.
- He starts the trip again and gets a new car: the record must also be kept per driver, otherwise the kill repeats for ever. [inferred]
- Police: no `Exit()` in any of these cases.
- A save between kill and route end: our records are memory only. `FollowRouteAction.OnLoad` (S:653774) was not read; after a load the vehicle counts as new.

## Corrected build list (replaces "Next builder")

1. `mods/ts3fixes/src/CloudedOtherSimsVehicleCore.cs`. Changes in `Plan`:
   - `kKillGetOut` becomes `kKill` (kill only). `kGetOut` is allowed only when no route list is filled.
   - `carRunsRoute` goes: both components are always tested and killed. `routing` = any list filled, of the car or an occupant.
   - New inputs `killedMin` (minutes since our kill, below 0 = none) and `limitMin`: killed and still routing gives `kWait` below the limit, then `kHold` with "route end did not come". Never a second `kKill`.
   - New input `onlyPoolDriver`: hold. New input `oneByOneSafe` (false for a class whose `ShouldRelease` was not read, with two or more occupants): hold.
   - New input `police`: skips the grace, because the police rule's own limit has passed. Household stays the first test and seen stays before every act.
   - `Done` stays, but `offLots` is no longer needed for success: out of the vehicle is enough.
   - Test: `tools/selftest/othersims-vehicle/`, one case and one mutant per line above, order of the tests included.
2. New `mods/ts3fixes/src/CloudedOtherSimsVehicle.cs`, prefix `OsVh`:
   - `OsVhAsk(Vehicle, Lot, out OsAnswer)`: kind, occupants, owner, `CqHousehold` and `TownieUnseen` for each, lists of the car and the occupants, then `Plan`.
   - `OsVhPush`: asks again, then for `kKill` `KillRoute(false)` on each component with a filled list; for `kGetOut` passengers, then the driver, never `IsNpcDriver`; car and Sim checked after each. Then `Park(null, driver)` for a `CarOwnable` only.
   - Records by vehicle id and by driver id: first seen, killed at, last failure, line written. Memory only.
   - `OsVhEmptyPolice(car, teens, officer)`: answer 2, steps 1 to 4; returns done, wait or hold.
   - Test: source rows for "asked again before the act", "no `KillRoute(true)`", "no `GetOut` before the routing test", "`Park` only for `CarOwnable`"; household, seen and pool driver as mutants.
3. `CloudedOtherSimsMover.cs`, `OsRideHold`: ask `OsVhAsk` instead of P's vehicle hold. "Getting into a vehicle" stays a hold. Test: `othersims-mover`.
4. `CloudedOtherSims.cs`: push loop in `OsPass` (line 181) gets a branch for vehicles, one push per vehicle and pass; `OsReset` clears the records; `OsStep` polls. Test: `othersims`, `othersims-pairs`.
5. After the join with the police package (`feature/clouded-police-teen-1228`), in `CloudedOtherSimsHeld.cs`: where it now holds for "teen in the car" or an officer in it after the limit, call `OsVhEmptyPolice`; only "done" goes on to its topic, buff, `Exit()`, `MakeSimGoHome`. Its test before `Exit()` stays. Test: `cloudedheldkinds`: a household teen in any slot means no kill, no get-out, no exit; exit never before the last get-out.
6. `Instantiator.cs` and `tools/setup/build-fixes.ts`: `kCloudedOtherSimsVehicleGraceMin` 10, `kCloudedOtherSimsVehicleKillLimitMin` 10. `vehicle` stays in `kCloudedOtherSimsHold` until the game proof.
7. `householdexempt` rows, compile for 1.67 and 1.69. Then game proofs, one each: own car, taxi with passenger, service car, bike, police car with an NPC teen, and one with a household teen that must not be touched.
8. Later kinds, after their reads: broom, hover train, boat (answer 3).

Reads still open: `CarNpcWithNoDriver.Release`, `CarOwnable.Release`, `ShouldRelease` of `FireEngine`, `FoodTruckBase`, `Bicycle`, `HoverTrain`; `GetOutHoverTrain`; the taxi bikes' `Release`; boat with several places and the two boat place tests; `FollowRouteAction.OnLoad`.

## Versions, second round

[verified] Text equal in 1.67 and 1.69 (all overloads, custom attributes and comments left out): `PerformRoute`, `Kill`, `Wake`, `OnStopEventSent`, the adaptors' `Kill` and `PostRoute` named above, `HandleEventStopped`, `RouteStop`, `DoRoute`, `KillRoute`, `IsRouting`, `GetInVehicleRouteAction` and `VehicleFollowSubPathRouteAction.PerformAction`, `CarRoutingComponent.CreateRoute`, `GetLotToParkAt`,
`GetOut` of `Vehicle`, `Car`, `Bicycle`, `MagicBroom`, `HoverTrain`, `Boat`, `OnRouteFinished` and `Park` of the own car, bike, motorcycle, broom, single boat, hover train and boat taxi where they exist, `CarNpcWithNpcDriver`'s `ShouldRelease` and `DriveOffscreenAndRelease`, `ShouldRelease` of `CarService` and `CarNpcWithNoDriver`, `ReleaseNpcCar.Run`.
Not compared: `DriveAwayInNpcCar`, `Situation.Exit`, the taxi bikes. Police `CleanUp`: compared by the police package.

## Core built (item 1 of the corrected list, replaces "Files" above)

`mods/ts3fixes/src/CloudedOtherSimsVehicleCore.cs`; test `tools/selftest/othersims-vehicle/` (`run.ts --mutate`: passes, 41 mutants, all caught). Still nothing calls it.

Calls for `CloudedOtherSimsVehicle.cs` (class `OtherSimsVehicleCore`):

| Call | Wiring |
|---|---|
| `Plan(kind, Occupant[] sims, routing, oneByOneSafe, policeRule, Record rec, now, grace, killLimit, retryMin, out why)` | every pass and again right before the act. Returns `kHold`, `kWait`, `kKill`, `kGetOut`, `kDone` (nobody in it) |
| `Killed(rec, now)` | after `KillRoute(false)` |
| `Order(sims)` | indexes to `GetOut`, in order; never the pool driver |
| `Out(parentNull, routingParentNull, postureGone, simValid)` | after each `GetOut` |
| `After(kind, allOut, rec, now, out why)` | same pass: `kPark`, `kExit`, `kDone` or `kHold` |
| `Line(rec, step, why)` | true when the log line is due |

- `kind`: `kOwnCar` (only `CarOwnable`), `kCar`, `kPolice`, `kBike`, `kMotorcycle`, `kBroom`, `kHoverTrain`, `kBoat` (holds), `kOther` (holds).
- `sims`: everyone in the vehicle with role `kPassenger`, `kDriver`, `kPoolDriver`, `kTeen`, `kOfficer`, plus `kNotInCar` for every other involved Sim (owner, caller, teen outside). `Scope` 0 is unknown and holds: set `kOtherSim` only after both household tests. The police officer is `kOfficer`, never `kPoolDriver`.
- `oneByOneSafe` false: `CarNpcWithNoDriver` and its subclasses except `CarService`, `FireEngine`, `FoodTruckBase`. Bike, motorcycle and hover train with two or more inside hold in the core.
- `policeRule` only counts for `kPolice`: the police rule's answer of this pass.
- Broom and hover train are in the rule (get-out read, answer 3), not left for later as item 8 said; never call the broom's `Park`.
- `Record`: one per vehicle id and per driver id, memory only.

## Game side built

`mods/ts3fixes/src/CloudedOtherSimsVehicle.cs` (prefix `OsVh`), called from `OsRideHold`, the push loop in `OsPass` and `OsReset`. Package switches unchanged: `vehicle` stays in `kCloudedOtherSimsHold`, so nothing acts until the game proof. Tunables `kCloudedOtherSimsVehicleGraceMin` 10 and `...KillLimitMin` 10 (also the retry time). Never run in the game.

Checked: compile 1.67 and 1.69 passed BEFORE the last edit (record expiry, `sOsVhAsked`); `othersims-vehicle --mutate` passes (41 core, 14 wiring mutants, all caught); 4 household sites listed in `sites.json`.

Open (stopped by a quiet window):
1. Compile 1.67 and 1.69 again: `TS3_REF_DIR=<main>/game-copy/assemblies` (and `assemblies-ea169`) `TS3_BUILD_DIR=<worktree>/build/ov-x node tools/setup/build-fixes.ts`.
2. `othersims`, `othersims-mover`, `othersims-pairs` with `--mutate` (started, stopped, no result).
3. `householdexempt --quick`: 19 unlisted sites remain in `CloudedOtherSimsTied.cs`, `CloudedScope.cs` and others, none in the vehicle file; [inferred] they predate this work.

### Calls the join must add

In `CloudedOtherSimsHeld.cs` (after the join with `feature/clouded-police-teen-1228`), where it holds for "teen in the car" or an officer still in it after the limit:

<!-- docs-code: ok -->
```csharp
string why;
int r = OsVhEmptyPolice(car, officer, teensAndCaller, lot, policeRuleAskedAgainThisPass, out why);
if (r != OtherSimsVehicleCore.kExit && r != OtherSimsVehicleCore.kDone) { /* wait or hold: lot stays */ return; }
// same step, no wait: topic, buff, police Exit() (its own tests stay), then MakeSimGoHome(teen, false)
```

`officer` must not be null; `teensAndCaller` holds every teen of the situation and the caller, in the car or not, and no null entry. Call again every pass while it answers `kWait`. No other shared file needs a call. Without this join a police car always holds (`police rule does not ask`).

### Game queue must prove
- Own car: kill, occupants out, car in the driver's inventory; also the case where our `GetOut` runs (route with option 0x80).
- Taxi with passenger: passenger out, pool driver drives off, car destroyed. Taxi with only its driver: hold.
- Service car: get-out without destroy; bike: parked by EA; broom and motorcycle: rider out.
- Police car, NPC teen: officer and teen out before `Exit()`; household teen in any slot: no kill, no get-out, no exit.
- Household passenger, selected Sim, household-owned vehicle, seen vehicle, Sim getting in: nothing touched.
- Route end that never comes: one `why=route end did not come` line, no second kill. Save between kill and route end.

### Limits and inferred points
- Owned vehicle (`IOwnableVehicle`) with no owner lot counts as household (as `BoatPlace` does): a homeless townie's own car holds its lot. Not measured.
- A taxi caller standing outside is not read; only Sims seated in or boarding the car (and the police call's list).
- Record expiry: a vehicle not asked for `kCloudedOtherSimsRideMin` starts a new record. A shorter gap keeps the old `FirstSeen`, so a second trip in it gets no grace.
- `OsVhLook` scans all Sims per vehicle asked; cost not measured.
