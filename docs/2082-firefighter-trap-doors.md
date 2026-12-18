# 2082: Firefighter trap doors stay locked after the trapped Sim is gone, `firetrapdoors`

2026-12-18 (UTC), static (EA code read in a local decompile, not committed). Fix built from code, default off, **not yet run
in game**. Follows docs/864 (`firedoorkeep`, the job's end) and docs/2001 (`firerescuecount`, PR #1064: the count and the
trapped Sim's reset); not redone here.

## 1. Question

In a large fire (Ambitions firefighter), the lot's front door was locked too, and NPCs that EA's reset moved out
(`Sim.DoReset` -> `AttemptToPutInSafeLocation`) were then shut out of the house or in it. Why does the front door get locked,
does EA ever unlock it during the job, and what can be given back without touching a lock the player set?

## 2. Trace [verified, decompiled]

| Where | What |
|---|---|
| `FireFightingJob.SetupTask(TrappedSims)` | picks a Sim (`FindSimToTrap`), adds it to `mTrappedSims`, `SetObjectToReset`, `Sleep(0)`, `SetPosition` on a spot of `mPossiblePlacementPositions` (any routable indoor room, `Lot.GetRoutableIndoorPositions`), then `LockDoorsInRoom(World.GetRoomId(spot), new List<int>())` |
| `LockDoorsInRoom(roomId, traversed)` | returns for room 0 or a room already walked; for each `IPortalConnectionObject` of `Lot.GetObjectsInRoom(roomId)`: a `Door` that is not locked and not `IAmNotAFrontDoor` (arches, gates, shell and gender doors) is set to `tLock.Nobody` (`IBreakDoorNotAllowed` doors into `mPreLockedDoors`, the others get the axe effect); any other portal (stairs, elevators, ladders) recurses into its other rooms. Doors do not recurse. |
| `Lot.GetObjectsInRoom<T>` | a portal is "in" a room when `GetRoomConnections()` lists it: a door belongs to both rooms it joins |

So the front door is locked whenever it opens from the trap room, or from a room joined to it by stairs or an elevator. The
room-0 guard only stops the walk into the outdoors; it does not spare the door between a room and outside. This is the trap
as EA built it: a room with an unlocked outside door holds nobody, and the firefighter is meant to break a door down
(`Door.BreakDownDoor`). Leaving the front door out would leave every hall or living-room trap open, so that option is not
taken (it is not EA's intent).

Who unlocks:
- a firefighter's `BreakDownDoor` (per door, sets Anybody);
- `UnlockEntrances` (`Cleanup`, and the WindowFires task's end): only `mPreLockedDoors` (the `IBreakDoorNotAllowed` trap doors
  and the window-fire entrances);
- `CleanUpJob` at the job's end, large fires only: every locked door of the lot (docs/864; `firedoorkeep` keeps the lot's own
  locks there).

Nothing unlocks a trap's doors while the job runs, whatever happens to the trapped Sim.

What moves the trapped Sim out (docs/2001 §3): `Sim.DoReset` -> `AttemptToPutInSafeLocation(false)` ->
`AttemptToFindSafeLocation`. `IsInSafeLocation` needs a route to the lot corners, which a Nobody-locked room has none of.
The fallbacks:
1. `FindGoodLocation` near the Sim, which must also pass `IsPointInLotSafelyRoutable`.
2. `FindPositionNearFrontDoor` -> `FindRoutablePointInsideNearFrontDoor`. It starts inside the front door, 1.5 m in, with
   `IsPointSafelyRoutable` as the placement check.
3. Then the mailbox (the last step places there unchecked).
4. Then the home lot.

The resets that reach a trapped Sim are SetupTask's own reset, EA's stuck check, and mods' and our stuck watchdogs.

After such a move the doors stay `Nobody` with nobody behind them, and the front door may be one of them. Two kinds of Sim
are then caught:
- Sims the emergency tells to flee, and Sims that a later reset puts inside near the front door. If they stand in the locked
  area, they are shut in. This is the player's log in docs/2001 §1: four NPCs whose `ReactToFire` routes failed on the
  locked front door.
- Sims placed at the mailbox, or arriving. They are shut out until a firefighter breaks the door or the job ends.

## 3. Fix: `firetrapdoors` (ts3fixes `FireTrapDoors.cs`, `FireTrapDoorsCore.cs`, tuning `kFireTrapDoors`, default off)

This is the "give back when the trapped Sim is moved out" option. It only reverses the job's own locks. It has no swap of
its own: it rides firedoorkeep's two swaps (`LockDoorsInRoom`, `CleanUpJob`; `FireDoorKeep.cs`), which are installed in
`Apply`. `ApplyFireTrapDoors` (called from `ApplyTuned`) arms the recording only when the package has `kFireTrapDoors` True.

**Record.** Each top-level `LockDoorsInRoom` call (empty traversed list) records one trap:
- its Sim: the last of `mTrappedSims`, which SetupTask has just added;
- its rooms: EA's traversed list after the body;
- its doors: every door EA's body moved to bare Nobody, with its state just before. The before-state comes from firedoorkeep's
  `FdkRead`.

**Check.** A 5 sim-minute alarm runs while any trap is open. On each check, a trap's Sim counts as outside when it is outside
all of its rooms, off the lot, or out of the world. `FtdCore.Decide` releases the trap after 2 checks in a row with the Sim
outside. A put-back (`firerescuecount` acts inside the reset) or a Sim passing a doorway is never taken for a move-out.

**Release** (`FtdCore.DoorBack`). Each door of the trap goes back to its state before the trap only when all of these hold:
- it still has the trap's bare Nobody lock. A door a firefighter broke, or the player re-locked (owner, household, pets), is
  not touched;
- its rooms are not in a trap that still holds its Sim. Traps released in the same check do not hold each other;
- its state before the trap was unlocked. EA only locks unlocked doors, so anything else was never the trap's lock.

The door gets `SetLockTypeAndOwner(Anybody, null, one-way room)` and `StopEffect` (the axe effect, as EA's own unlocks do).

**Job end.** `CleanUpJob` drops the job's traps before EA's body. From there the doors are EA's and firedoorkeep's: a released
door is Anybody before the cleanup, so firedoorkeep leaves it alone.

What it leaves alone:
- player locks, before or during the job;
- broken doors;
- the task count, the rescue interactions and the victim itself (no teleport);
- window-fire entrances.

Household victims are included: this is an EA bug fix and no Sim is moved (household rule in CLAUDE.md). Records are not
saved, so a game loaded mid-job keeps EA's outcome.

With the switch off at run time (package True), a trap that would be released counts once in [9934].

## 4. Counters

Reservation `fixes-9920`, slots 9930-9937:
- [9930] traps recorded
- [9931] traps released
- [9932] doors given back
- [9933] doors kept (another trapped Sim behind them, or no longer the trap's lock)
- [9934] would release (switch off)
- [9935] errors
- 9936-9937 spare

`ts3agent` maps them to `firetrapdoors_*`.

## 5. Branch choice

This fix is on its own branch, `fix/firedoors-1218`, from upstream/main. It does not depend on #1064's code:
- It only needs firedoorkeep's hooks and `FireTrapCount.cs`'s `mTrappedSims` field, both on main.
- With #1064's `firerescuecount` on, a Sim that is put back is inside its rooms by the next check, so the trap stays.
- With firerescuecount off, or when it does not act (household victims, or a Sim sent home), the doors open after about
  10 sim-minutes.

## 6. Checks and proof status

- Offline: `node tools/selftest/firetrapdoors/run.ts`. It runs 25 rule rows, the wiring checked by source text, and 9 hand
  mutants, all killed. It runs on Linux with `TS3_CSC`.
- `Ts3Fixes.Fixes.FireTrapDoorsCheck("run")` is a read-only pure-rule check: off gives `verdict: BROKEN`, on gives
  `verdict: FIXED`. `"result"` gives the counters and the open traps.
- No forced repro yet (fix-repro-check EXEMPT). One would need these steps:
  1. a staged LargeFires job (`testingcheatsenabled`, debug Spawn Job) on an NPC lot whose trap room opens onto the front door;
  2. a reset of the trapped Sim;
  3. off: the front door stays Nobody until the job ends, [9934] goes up;
  4. on: the door is Anybody about 10 sim-minutes after the reset, [9931] and [9932] go up.
- Proof status: **built from code, not yet run in game.**

## 7. Unverified / leads

Unverified:
- [inferred] Shut-out Sims: Sims placed at the mailbox are kept out by the locked front door. This is read from EA's fallback
  order, not seen in a log.
- [inferred] The exact Sims the player saw are not named in the log (docs/2001 §1).

Leads from the siblings sweep. ast-grep over the decompiled gameplay code for `SetLockType(…Nobody)` /
`SetLockTypeAndOwner(…Nobody, …)` finds four sites:
- `FireFightingJob.SetupTasks` (window-fire entrances): released by `UnlockEntrances`. A one-way door loses its room there
  (docs/864 §6, open).
- `FireFightingJob.LockDoorsInRoom`: this doc.
- `Door.MakeNPCDoor`: a deliberate toggle.
- `PrivateEyeInteractions.BreakIntoHouse`: already fixed by `privateeyecase` (docs/562 (d)).

Also still open:
- A trapped Sim who dies in the trap keeps its doors locked until the job's end. EA's `SimDied` drops the task. This is not
  covered here, because the body is still in the room.
- Bystanders inside the trap area at setup stay shut in while the victim is held. That is EA's trap design and is left as is.
