# 2001: Large fire asks to free more Sims than are trapped (firerescuecount)

Status (2026-12-12): built from code, default off, NOT RUN in game. Branch `fix/firerescuecount-1212`. Switch `firerescuecount`
(`kFireRescueCount`), counters 9730-9733, repro `fire-rescue-count`, self-check `tools/selftest/firerescuecount`.

## 1. Report

Player report (2026-12-12): a firefighter large fire (Ambitions) failed: "I was supposed to save 4 Sims but there only were 3".
The player's log shows three ConvinceToRun rescues behind three broken-down doors and four NPCs near the front door whose
`ReactToFire` routes fail on the locked front door. The log does not name the four counted Sims (the agent log has no
Sim-name map for these ids), so which Sim was the fourth is not known from the log.

## 2. How EA counts

[verified, decompiled]
- `Job.SetupTasks` rolls a count per task type and calls `SetupTask` that many times; a task is added only when `SetupTask`
  returns true. `PendingTasks` is a copy of `Tasks`.
- `FireFightingJob.SetupTask(TaskId.TrappedSims)` (FireFightingJob.cs, `case TaskId.TrappedSims`):
  1. `FindSimToTrap` picks a household Sim at home on the lot, else a random NPC who is in the world, not at work and not on a
     lot with active-household Sims.
  2. The Sim goes into `mTrappedSims`.
  3. EA calls `SetObjectToReset()`, then `Simulator.Sleep(0)`, then `SetPosition` on a random key of
     `mPossiblePlacementPositions` (one routable indoor spot per room), and removes that key.
  4. `LockDoorsInRoom` sets every door of the room (and rooms behind it) to `tLock.Nobody`.
  5. The method returns true, so the job counts one "free a Sim" task.
- The situation (`FirefighterEmergencySituation`) lists each Sim as `TrappedInRoom`. `ConvinceToRun` /
  `PlaceSimDown` complete one `TrappedSims` task and raise `kFirefighterSaveSims`.

## 3. Cause

[verified, decompiled] Nothing keeps a trapped Sim in its room after a reset:
- `Sim.DoReset` calls `AttemptToPutInSafeLocation(false)` before `Autonomy.SituationComponent.OnReset()`.
- `AttemptToFindSafeLocation` keeps the Sim where it is only if `IsInSafeLocation` passes. That check needs a route to the
  lot's corners (`IsPointInLotSafelyRoutable`), and a room whose doors are locked for everybody has none.
- So the Sim is moved, either near the lot's front door inside (`FindPositionNearFrontDoor`) or to its home lot.
- `FirefighterEmergencySituation.OnReset` then only pushes `Panic` again (`Panic.AddSimInteractionOnReset`). The Sim stays
  `TrappedInRoom` and the job keeps its task.

The count still includes a Sim who now stands in the hall, behind no locked door. The player finds one locked room fewer than
the goal says. A Sim sent home leaves the lot, and `firetrapcount` (docs/570 §5) already drops its task; a Sim moved inside
the burning lot is not covered by any existing fix.

What can reset a trapped Sim:
- [inferred] `SetupTask`'s own reset. The request goes to the native side, and EA yields only one tick before `SetPosition`.
  If the reset runs after the `SetPosition`, it moves the Sim out at once. This is not proven in game.
- [verified, decompiled] EA's stuck check (`LotManager.RunStuckCheckHelper`): three checks 20-60 sim-minutes apart on a Sim
  that has not moved. It skips only the active household's lot, and a trapped Sim does not move.
- [verified, our source] Mods' stuck checks reset a Sim that cannot plan, which a Sim behind a Nobody-locked door cannot:
  NRaas Overwatch, our stuck watchdog [49] / [46] / [48] (`RouteFixes.cs`), and the `owresethidden` backstop.
  The player had the watchdog switches and `owresethidden` on. No reset line for the fire victims is in the log, so this
  is a possible trigger, not a proven one.

Our count fixes (`firetrapcount`, `firecount`, `fireleftover`) only lower the count. None of them adds a task.

## 4. Fix (firerescuecount, default off)

`FireRescueCount.cs` / `FireRescueCountCore.cs`. It has three hooks, installed only when `kFireRescueCount` is True at load
(`ApplyTuned`):
- `FireFightingJob.SetupTask`: after EA's `TrappedSims` case, it records the Sim, its spot (the one key EA removed from
  `mPossiblePlacementPositions`) and its room.
- `FirefighterEmergencySituation.OnReset(Sim)`: EA runs this after the reset's placement. Before EA's body, a recorded Sim is
  put back on its spot (`SetPosition`, `SetForward`, footprint update, as `SetupTask` placed it) when all of these hold:
  - it is still `TrappedInRoom`;
  - it was never freed (`kFirefighterSaveSims`);
  - it is alive and in the world;
  - it is not a household or selected Sim;
  - it now stands outside its trap room (lot, level, room).
- `FireFightingJob.SetupTasks`: after EA's body, the same check runs for every recorded Sim of the job. This covers Sims moved
  before the situation existed.

What it leaves alone:
- A Sim EA re-traps after a failed run (`Panic.InteractionFail`) was freed once, and stays where it is.
- Doors, tasks, rescue interactions and the count stay EA's.
- Earthquake rubble victims are not touched.
- Household victims (a fire on a household's lot while it is at home and not active) are exempt, with no hh variant.

Counters: [9730] put back after a reset, [9731] put back at the end of setup, [9732] would put back (runtime gate off after
the hooks were installed), [9733] errors.

## 5. Checks

- Offline: `node tools/selftest/firerescuecount/run.ts` (rule rows, wiring by source text, 11 hand mutants).
- In game (repro `fire-rescue-count`):
  - `FireRescueCountCheck run` is the pure rule: off gives `verdict: BROKEN`, on gives `verdict: FIXED`.
  - `FireRescueCountCheck probe` is the forced repro. It makes the active Sim a firefighter, creates a LargeFires job on an
    occupied non-active residential lot, runs EA's `SetupTasks`, resets one NPC victim and reads its room 90 ticks later.
  - `FireRescueCountCheck result` gives `probe verdict: BROKEN` with the all-off package and `FIXED` with only
    `kFireRescueCount` on. `NOT-REPRODUCED` means EA's reset left the Sim in place this time.

Probe setup (fixed after the first in-game run, which failed before any verdict):
- The hire was called with the UI on, so EA's "leave your old career?" Yes/No dialog came up; the hire now forces the
  change (`ForceAutomaticChange`) with no UI.
- `SetupTasks` ran on a plain task and set up no task on any lot. The probe body now runs inside a probe interaction on the
  active Sim, which is that Sim's own task, as in EA's `GoToOccupationJobLocation.Run`.
- Lots with household Sims at home come first. Each failed lot reports its static tasks, spots, trapped Sims, or the
  exception with its first frames.
- A probe that cannot set up answers `NOT-REPRODUCED`.
- `run` with the runtime switch on but no hooks installed says `RULE-ONLY`, not `FIXED`.

Second in-game run: every lot's setup threw a NullReferenceException in `ActiveFireFighter.GetVehicle`.
- The throw came from the first route the setup plans: `FindPossiblePositions` → `Lot.GetRoutableIndoorPositions` →
  `Sim.CreateRoute` → route options → `Sim.GetOwnedAndUsableVehicle` → `GetVehicle`.
- With a job current and no fire engine at hand, `GetVehicle` reads `LotManager.GetLot(mLotId).CommercialLotSubType`. That
  lot was null.
- `mLotId` is the firefighter's station. It is set at the end of `ActiveFireFighter.SetAttributesForNewJob`, after
  `XpBasedCareer` has already made the career the Sim's occupation. A hire that throws partway through leaves a firefighter
  with station lot 0, and the probe swallowed that exception.
- The probe now always reports the hire's exception.
- A firefighter whose station lot does not exist is moved with EA's `TransferToLot`: to a fire station, else to the Sim's
  home lot. These are EA's own choices in `SetAttributesForNewJob`.
- `spots left -1` means `mPossiblePlacementPositions` was never assigned, so `FindPossiblePositions` did not finish.
- Each failed lot also reports EA's `mSetupState`. `FinishedSetupFailure` with no exception means the job was shut down
  before or during setup (see the third run).

Third in-game run: with the station repaired, every setup threw a NullReferenceException in
`Job.AddToProtectedSimDescriptionList`, called from `SetupTask(TrappedSims)`.
- [verified, decompiled] The list it reads is created in the `Job` constructor. It is nulled only by
  `RemoveStoryLineProgressionProtection`, which runs from `ShutDown` / `Cleanup`, so the job had been shut down mid-setup.
- The cause is the probe's own shortcut.
  - `Occupation.TryCreateJobForCustomer` sets a `SpawnRandomJob` alarm at the job's start time ("now").
  - That alarm calls `FireFightingJob.MakeMapTagForRandomJobVisible`, which drops the job with `LeaveJob(kDebug)` when
    `ActiveFireFighter.sActiveJob` is already set.
  - The probe had set `sActiveJob` to the job itself. The alarm fired during `SetupTask`'s `Sleep(0)` and shut the job
    down under it.
  - In the second run, the same drop explains "setup False" with no exception on the place probe: it happened during the
    NPC move's sleep, and `ShutDown` marks the setup failed.

EA's path from a new emergency to its setup, which the probe now follows:
1. `TryCreateJobForCustomer` (as `ActiveFireFighter.PushEarthquakeSubJob` and the debug spawn use it) creates the job via
   `CreateJob` and adds it with `AddJob`. The `Job` constructor creates the spec and the protected list; `AddJob` applies
   story-progression protection to the lot's household. It then sets the spawn alarm.
2. The spawn alarm runs `MakeMapTagForRandomJobVisible`. For `LargeFires` it sets `sActiveJob`, starts the firefighters'
   alarms (`StartAlarms`) and sets the timeout. For `Earthquake` it starts a TNS alarm chain that sets `sActiveJob` minutes
   later (`OnEarthquakeStartAlarmCallback`).
3. `GoToOccupationJobLocation.Run` on the firefighter's own interaction calls `CloseNewJobNotification`,
   `OnSimActivatedJob(actor)`, `SetCurrentJobLocation` and then `SetupTasks`. If the setup fails, it calls `job.Cleanup()`.

The probe does step 1 with EA's call and waits up to 200 ticks for step 2 from EA's alarm.
- For `Earthquake` it removes the TNS alarm and invokes EA's own `OnEarthquakeStartAlarmCallback`, so it does not wait
  minutes.
- It does step 3 in EA's order on the active Sim's probe interaction, but does not push the drive to the lot.
- A job EA drops is reported as "EA dropped the job before setup".
- Jobs left by an earlier probe in the same session are ended first, because a live probe job would make EA drop each new
  one. A current job the probe did not make stops it with that reason.
- It tries at most 6 lots.
- A running probe's `result` names its stage, and the fire-leads probe publishes its place/goal line before the rubble part
  runs.
- Both repros now read `result` three times: 40 s apart for fire-rescue-count, 60 s apart for fire-leads.

What setup reads for `TrappedSims` / `LargeFires` / `Earthquake`, and what sets it ([verified, decompiled]). "probe" = test
aid, otherwise EA's code.

| Read | Where | Set by |
| --- | --- | --- |
| `mSituation`, `mSetupState` | `SetupTasks` entry | `Job` constructor (null / `None`); `ShutDown` sets `FinishedSetupFailure` |
| `Lot`, `Id`, `Specification.mLot`, `StaticTasks` | throughout | `TryCreateJobCreationSpec` + `TryCreateJobForCustomer` |
| `Lot.FireManager` | `SetupTasks` | the lot |
| `Sim.ActiveActor` (`GreetSimOnLot`; `LotHome` in `FireManager.AddFire`) | `SetupTasks`, `SetupTask(Fires)` | game; an active Sim with a home lot |
| `Occupation.OwnerDescription.CreatedSim` | `FindPossiblePositions`, `FindIsolatedFirePosition` | hire (`AcquireOccupation`) |
| that Sim's route options → `ActiveFireFighter.GetVehicle` → `LotManager.GetLot(mLotId)` | `CreateRoute` in both | `SetAttributesForNewJob` (station or home); probe repairs it with `TransferToLot` |
| `ActiveFireFighter.sActiveJob` (`CurrentJob`) | `GetVehicle`; `MakeMapTagForRandomJobVisible` | step 2 (EA's spawn alarm) |
| `mPossiblePlacementPositions` | `SetupTask(TrappedSims / TrappedRubble)` | `FindPossiblePositions` (never null once it returns) |
| `ActiveSimLotIds` (each active Sim's `LotCurrent`) | `FindSimToTrap`, second branch | `SetupTasks` |
| `Lot.Household.Sims`, `Household.EveryHumanSimDescription()` | `FindSimToTrap` | game |
| `mTrappedSims`, `mRubbleTrappedSims` | `SetupTask`, situation constructor | created on first use |
| `mProtectedSimDescriptionIds` | `AddToProtectedSimDescriptionList` | `Job` constructor; nulled by `ShutDown` / `Cleanup` (the third run's NRE) |
| `InvalidFireLocations` | fire spread | `StoreInvalidFireLocations` (null when the lot has no stairs) |
| `PendingTasks` / `mTasks` | `SetupTasks` (`WindowFires` doors) | base `Job.SetupTasks` (`AddTask`) |
| `Lot.GetSims()`, `IsActiveFirefighter` | situation constructor | game |

### Counter audit (2026-12-21)

- `FireRescueCountCheck result` and `FireLeadsCheck result` now also write one line per fix to ts3native.log:
  `<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n, ...`.
- New counter 20960 `fireplacesim_would`: with both place switches off at runtime, the hook runs EA's road search once,
  counts the case when EA would throw, then runs EA's body. Built from code, not yet run in game.
- No new repro: `firerescuecount` and `firerubblereuse` are proven in game (4 pairs each). `fireplacesim` and `firejobgoal`
  stay on the `fire-leads` probe: the native road search and `LotDestination` cannot be forced to fail in a short job.

## 6. fireplacesim / fireplacesimhh: the place task reads past its spot list

[verified, decompiled] `FirefighterEmergencySituation.PlaceSimTaskFunction` (FirefighterEmergencySituation.cs:789-847) is a
`OneShotFunctionTask` the situation's constructor starts (line 713).
- For a large fire it asks `World.FindPlacesOnRoad` for one sidewalk spot per Sim on the lot. If the call fails, it uses one
  spot: the lot's entry point.
- It moves the i-th Sim of the lot's Sim list to spot i. The list includes the trapped Sims; they are skipped, but they still
  use up an index.
- Its fallback for "fewer spots than Sims" tests `if (i > posResults.Length)` (line 825), where `>=` is meant. The Sim at
  index `posResults.Length` reads `posResults[Length]`, which throws `IndexOutOfRangeException`.
- `OneShotFunctionTask.Simulate` swallows the exception (OneShotFunctionTask.cs:54). The effects:
  - That Sim and every later one are never moved off the lot and never listed as victims.
  - `SetState(new Panic(this))` (line 846) never runs. No victim gets Panic, and a reset no longer re-pushes it, because
    `OnReset` tests `Child is Panic`.
- [verified, decompiled] When `FindPlacesOnRoad` succeeds, it returns exactly the count asked for (SimIFace `World.cs`
  sizes the result from `requestCount`), so no index runs past the list. The throw therefore needs two things:
  - the call fails, which leaves one spot;
  - the Sim at index 1 is a bystander. If index 1 is a victim or firefighter, EA skips it before the test, and EA then
    places every later Sim at its own fallback, so nothing throws.

Fix (`fireplacesim`): the same task body with `i >= spots`, which goes to EA's own fallback: spot 0 plus
`FindGoodLocationInSameRoom`. It also guards an empty Sim list.
- Sims EA reaches before its throw are handled exactly as EA handles them. This includes EA's own fallback when index
  `Length` was skipped.
- From the Sim where EA would throw on, the behaviour is new. A household or selected Sim there is moved only with
  `fireplacesimhh`; without it, the Sim stays where it is and is still listed as a victim.
- Correction after the first in-game run: the hook used to count, and gate on the household switch, every fallback
  placement, including those EA makes itself.
- Counters: [9734] runs, [9735] fallback placements from EA's throw on, [9736] household Sims kept in place, [9737] errors.
- Status: a guard only. The bug is not reproducible in Sunset Valley. The second in-game run tested EA's own
  `FindPlacesOnRoad` call from all 24 residential lots, for 2 and for 10 Sims, and it found spots every time. So EA's throw
  has no trigger there. The fix covers worlds or lots where the call fails.

## 7. firerubblereuse / firerubblereusehh: a reset rubble victim gets a second pile

[verified, decompiled]
- `FirefighterEmergencySituation.OnReset` (line 780) calls `Panic.AddSimInteractionOnReset` (line 86). For a
  `TrappedUnderRubble` victim that calls `AddRubbleTrappedPerson` (line 70). That method creates a new `fireRubblePile` where
  the reset left the Sim and adds it to `RubblePiles`.
- The old pile stays in `RubblePiles` with the same Sim, together with its dig progress and its dig interaction.
- `RubbleTrapped.Run` (lines 612-630) puts the Sim on each of its piles in turn, so the last pile wins.
- Each dig completes a `TrappedRubble` task (`FireRubblePile.ClearFireRubble`). `firecount` counts the second dig once
  (docs/868).

Fix (`firerubblereuse`): when the situation still holds a pile in the world for the Sim, `AddRubbleTrappedPerson` runs EA's
steps after the pile is made, without making a new pile:
- `CancelAllInteractions`;
- `ForceSituationSpecificInteraction(RubbleTrapped)` with EA's own `InteractionRubbleTrappedDone`.

`RubbleTrapped.Run` then puts the Sim back on its pile with EA's own `SetPosition`. Household victims are covered only with
`firerubblereusehh`.
- Counters: [9738] reused, [9739] household Sims left to EA, [9740] would (switch off), [9741] errors.

## 8. firejobgoal / firejobgoalhh: the firefighter's goal behind a locked door

[verified, decompiled] Two EA paths plan a route to a lot that can end behind a locked door:
- **The firefighter's own trip.** `GoToOccupationJobLocation.Run` pushes the job's go-to-work interaction. For a fire job
  this is `RespondToEmegency` (`FireFightingJob.GetInteractionDefinitionAndTargetToGoToWork`), then it runs `SetupTasks`,
  which locks the rooms. `RespondToEmegency.Run` then plans `Lot.PlanToLot` with `EnablePlanningAsCar`.
  - `PlanToLot` (Lot.cs:7136-7154) goes straight to `Route.PlanToLotCore` (Route.cs:989-1000). That is a `LotDestination`
    that can be any point of the lot, with no entry-point step.
  - If the trip fails, it is pushed again.
- **Other visits.** `VisitLot` plans `Lot.PlanToLotEx` (VisitLot.cs:200, 340). That tries the lot's entry points (room 0)
  first, else `PlanToLotCore`.
- On a lot whose rooms the fire job locked, the `LotDestination` point can sit behind a Nobody-locked door. The plan then fails
  with `FailedBecauseDestinationPortalLocked`.
- An earlier version of this section said the firefighter went through `VisitLot` / `PlanToLotEx`. That was wrong: its trip
  uses `PlanToLot`, which the first hook never saw.

Player's log: the player's firefighter route (GoToOccupationJobLocation target Lot) made 81 `Plan` calls in about 185 ticks,
all failing with goals inside the house (room 16 behind locked portal 14>16). A later plan got through, 945 m long.
- The failures are `Plan` calls, not in-place `Route.Replan` calls. `SimRoutingComponent.DoRoute` replans a moving route with
  `r.Replan()`, reusing its `LotDestination`, but that is every route's path, so it is not hooked.
- [inferred] Why the NPC probes (3 stagings: entry points hidden, and up to 17 doors locked including the front door) always
  planned fine: the native `LotDestination` picks a reachable goal at plan time. The player's case needs a condition
  the probe does not have.

Fix (`firejobgoal`, and `firejobgoalhh` for household and selected Sims; the player's firefighter is one): when `Lot.PlanToLot`
(the firefighter's trip) or `Lot.PlanToLotEx` returns `FailedBecauseDestinationPortalLocked`, the same route is replanned in
this order:
1. to the outside of the lot's front door: EA's `RouteToDoor` destination for `wantToBeOutside`, valid rooms the outdoor
   side and room 0;
2. else to the lot's entrance point in room 0;
3. if both fail, EA's own plan runs again and EA's result is kept.

Status: a guard backed by the player's log only. Staging did not reproduce it. In the fourth pair's off arm, 17 doors were
locked Nobody (front door included) and the entry points were hidden. All 40 plans still came back ok: 20 `PlanToLotEx`
and 20 car `PlanToLot` plans, from the NPC farthest from the lot. The probe's plans are null-safe: a plan the NPC cannot
make (no route, mid-reset) or one that throws is counted as "not made". The fourth pair's on arm hit such a throw in the
probe, not in the hook (hook errors 0).

It is an ordinary route: nothing teleports and no door is unlocked.
- Counters: [9742] seen, [9743] replanned to the front door, [9744] replanned to the entrance point, [9745] both failed,
  [9746] would (switch off), [9747] errors.
- In the first in-game run the on arm showed "goal seen 2 … failed 2": two NPC plans outside the probe, neither replan
  succeeded, and EA's plan ran again with its result kept. The run did not record who made those plans.
  - [inferred] The likely source is a Sim standing in a locked room of the fire lot, such as a trapped victim or an NPC the
    probe moved onto the lot before setup. From there neither goal is reachable, and keeping EA's result is correct.
  - The `result` line now names the last such Sim, where it stood, and whether its room is behind locked doors. A failure
    from outside the lot would be a real gap in the fix.

Checks: `node tools/selftest/fireleads/run.ts` (79 rule rows, wiring by source text, 13 mutants). The in-game repro is
`fire-leads`:
- `FireLeadsCheck run` checks the rules: BROKEN when a switch is off, FIXED when it is on.
- `FireLeadsCheck probe`:
  1. Place. It first tests EA's own `FindPlacesOnRoad` call from each residential lot's entry point, for 2 Sims and for 10.
     The LargeFires job goes on a lot where that call fails. Lots whose household is away come first, and up to 8 NPCs are
     moved onto the lot before setup, so index 1 is likely a bystander.
     - The line reports whether the call failed, index 1's role, and whether EA would throw.
     - It also reports whether Panic is set and the fallback placements. A run where EA would not throw is NOT-REPRODUCED.
  2. Goal. 20 `PlanToLotEx` plans, then 20 `PlanToLot` plans with `EnablePlanningAsCar` (the firefighter trip's own plan), by
     the NPC farthest from the lot. It uses a residential lot whose point inside (`World.LotGetPtInside`, the hint `PlanToLotCore` passes) is in a
     room that has doors and no open portal to the outside.
     - That room is locked the way the fire job locks a trap room: every unlocked door is set Nobody, following open
       portals, with `IAmNotAFrontDoor` skipped.
     - The lot's front door is locked too, as in the player's case: the hall's front door was locked and the goal was
       behind it.
     - The room's doors are found from every portal object's own room connections, plus each door's two sides. In the
       second run, `Lot.GetObjectsInRoom` found no portal for room 16, so no door was locked.
     - The lot's entry points are hidden, and an NPC off the lot plans onto it 20 times. Doors and entry points are
       restored afterwards.
     - The line reports locked-goal results and the hook's seen, replanned and failed counts during those plans. If no door
       was locked, the result is NOT-REPRODUCED.
  3. Earthquake: one NPC rubble victim is reset; reads how many piles it has after.
- First in-game run (on real jobs, both arms): firerubblereuse off 1 → 2 piles BROKEN, on 1 → 1 reused 1 FIXED. Place and
  goal were NOT-REPRODUCED, which led to the restaging above.
- `FireLeadsCheck result` gives `place verdict`, `goal verdict` and `rubble verdict`. A verdict can be NOT-REPRODUCED when
  the native picks did not hit the bug this time.

## 9. Leads (not fixed here)

- A mod that moves a Sim after its reset without going through `OnReset` is not covered by `firerescuecount`.
- In the player's log the lot's front door (portal 14>0) was locked as well. NPCs in the hall (room 14) could not leave. Not
  examined here.
