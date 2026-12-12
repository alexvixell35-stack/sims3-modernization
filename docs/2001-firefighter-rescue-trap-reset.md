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

## 6. Leads (not fixed here)

- `PlaceSimTaskFunction` checks `if (i > posResults.Length)` where `>=` is meant.
- A reset of a rubble victim makes a second pile (EA's `OnReset`). `firecount` counts it once.
- A mod that moves a Sim after its reset (not via `OnReset`) is not covered.
- EA's `GoToOccupationJobLocation` goal can lie inside a locked room: the player's log shows 78+ route attempts there.
