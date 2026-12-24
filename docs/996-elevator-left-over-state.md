# 996. Elevators: what the soak lines mean, state a reset Sim leaves behind, and cancels the line swallows

2026-12-05. Source: Bridgeport soak of the night 2026-12-05 (35 min wall, about 65 sim-hours, `lanewaitlog`,
`linewaitlog`, `elevtriplog` on), decompiled Sims3GameplaySystems (ilspycmd: `ElevatorDoors`, `ElevatorInterior`,
`PortalComponent.AcquireLaneRouteAction`, `PortalAction`, `RoutingComponent`, `SimQueue`). Managed only (ts3fixes).
Built, default off, **not yet run in game**. Counters 7360-7372, `kCounterSlots` 7400. Related: docs/686 §19 (crowdport),
§33 (elevskip), docs/952 (elevhold, PR #914), docs/989 (lanegone, PR #936).

## 1. The lead and what it turned out to be [measured + verified]

The soak showed 32 waits in an elevator line with 27 "timed out", and 137 elevator lane waits that "gave up", 64 of them
"held then by: nobody". Read against the code, most of this is our own log wording, not stuck Sims:

| Log line | Count | What it is |
|---|---|---|
| `lanewait ... gave up, held then by: nobody`, 0.3 sim-min, unseen | 63 | The car was in use on another floor, so the doors gave no start slots (`GetStartSlotsForApproachingSim`). That refusal has no lane holder. `elevskip` then set the Sim through. The lane wait ends without a lane, which the log calls "gave up". |
| `lanewait ... gave up`, named holder, 0.3-1.6 sim-min, unseen | 59 | The same, with another Sim holding the one door lane. Also set through by `elevskip`. |
| `lanewait ... gave up`, in view | 15 | 11 NPC, 3 household, 1 with no holder (16.5 sim-min, then it rode). In view `elevskip` does not act (`elevskiphh` is off); most end by EA's own skip into the open car. |
| `lanewait ... got a lane` | 52 | Real waits: mean about 5, max 11.2 sim-min. EA's timing: 7 sim-min of arrive effects at closed doors, a 5 sim-min hold per rider, 7 leave, 7 arrive on the far floor. 347 car launches, 1.07 riders per launch, mean 6.4 sim-min in the car (PR #914 `elevhold` works on that hold). |
| `linewait ... timed out`, 1.1 sim-min | 27 | `crowdport` cuts the line's 15 sim-minute timeout to about 1 so the Sim tries for the lane again. "Timed out" is that short timeout, each time followed by a new try. Three NPCs at one lounge (two bouncers, a bartender) made 26 of the 27 while the car served the floor below. |

No lane row or car entry of a gone Sim shows in this soak. `lanegone` (PR #936) does not look at elevator doors (exact
portal types only), so it would not have changed these lines either.

Log change (always on, wording only): a `lanewait:` line with no lane holder at elevator doors now names the Sims in the
car's use list ("car in use on other floors by: ...") and says when the Sim itself is already in the car.

## 2. `elevgone` / `elevgonehh`: state left by a reset or destroyed Sim [verified code, no log evidence yet]

- `RoutingComponent.OnReset` calls `OnReset` only on the current route action (`mRouteActions[0]`), then clears the list.
- The elevator's cleanup hangs on the portal action: `PortalAction.OnReset` frees the lane row and calls
  `ElevatorDoorsPortalComponent.OnPortalActionReset`, which drops the car entry, the column's use lists and the Sim's
  record in the doors' line.
- So a Sim reset or destroyed while another action is current keeps state:

| Where the Sim was | What stays | Effect on others |
|---|---|---|
| In the lane wait (`AcquireLaneRouteAction`, which has no `OnReset`) | its record in `ElevatorDoors.Line` | The line is ordered by distance to the doors. Every Sim that stands farther away than the record's Sim waits the line's whole timeout (15 sim-min) before each try for the lane, so it tries twice in the 30 sim-minute give-up window instead of every quarter minute. |
| Between the lane wait and the portal action | its row in the doors' lane table | An elevator door has one lane and the row closes it (`LaneInfo.ElevatorDoor`): everybody waits 30 sim-min and gives up. |
| Walking inside the car, between the doors' action and the ride | its entries in the use lists of the other floors' cars | Every other floor reads "car in use" and gets no start slots. |

- The state heals only when that same Sim uses the same doors again, when the doors object is reset, or at a load.
- **Fix:** when a Sim asks the doors' line (`SimQueue.WaitForTurn`, existing hook) or the doors' lanes
  (`GetFreeRoutingLane`, existing hook), state of Sims that no longer belong to this elevator is removed with the game's
  own calls: the line record, `FreeRoutingLane`, `RemoveElevatorColumnFromUseList`. No new swap. Nobody is moved.
- **Left over** (`ElevGoneCore.Stale`) means: the Sim's object is gone; or the Sim is alive but not registered in a car of
  the column, has no current route through an object of the column, and its interaction is not on the elevator.
  A live Sim must look so on two looks at least half a sim-minute apart (`ElevGoneCore.Confirmed`).
- **Scope:** the asking Sim, whoever it is. docs/1024 dropped the household exemption for relaxed routing (`ShlScope` is always
  true), so `elevgonehh` changes nothing. The fix only removes stale state.
- With the switch off the counter [7364] counts what it would have removed, so a soak shows how often this happens.

## 3. `elevcancelkeep` / `elevcancelkeephh`: a cancel is lost in the elevator line [verified code]

- `AcquireLaneRouteAction.WaitInLine`: when the line answers no, it tries the teleport skip and then calls
  `Sim.ClearExitReasons()`. That clears every exit reason, not only the line's own two (object in use, timed out).
- A cancel that arrived while the Sim stood in the line (the player's X, a script cancel such as `npcstallend`'s, a
  higher-priority push) is gone. The interaction stays marked cancelled and runs on: the Sim keeps waiting for the car.
- EA's line answers no after 15 sim-minutes; with `crowdport` on (default) after about 1, so the loss is more frequent
  with our own fix on.
- **Fix:** the reasons other than the line's own that the Sim holds when the line answers no are put back when the game
  asks for the lane in the same tick (the next thing `WaitInLine`'s caller does). A route's default interrupt mask is
  `ExitReason.Default`, so the lane wait then ends as after any cancel.
- Not covered: a refusal where EA's own teleport skip then succeeds (the Sim is set into the car; the cancel is still
  lost there), and the give-up path (the route ends anyway).
- **Scope:** the Sim itself, whoever it is (docs/1024: no household exemption, `elevcancelkeephh` changes nothing). For household
  Sims this restores the player's own cancel.

## 4. Siblings

Rules: `tools/static/elev-siblings.astgrep.yml` (three ast-grep rules), run over the decompiled gameplay code and `mods/`
(semgrep's C# parser read only about a quarter of the decompiled code and missed the known case, so the rules are ast-grep).

- **Wait, then every exit reason cleared:** 7 hits. `AcquireLaneRouteAction.WaitInLine` (3, the bug). Not siblings:
  `Phone` (2137) and `HauntedHouse` (193) save the reasons and add them back after their route; `BuffExhausted` (156,
  169) clears only after it has checked that no reason other than `RouteFailed`/`UserCanceled` is set (EA's intent:
  an exhausted Sim retries its route to the floor). Nothing in `mods/`.
- **SimQueue fields:** 43 hits; the portal ones (`Ladder`, `TubeElevator`, `FirefighterPole`, `StaircaseSpiral`) are
  waited in interactions that target the object and are its `SimLine`, so the shared cleanups reach them.
- **A line that is not the object's `SimLine`:** `BoxStall.mGateQueue`, `MiniFridge.Line`, `FutureFoodSynthesizer.Line`,
  `GreetingCardPhotoBooth` (two queues), `AcademicBusinessPlanner.Line`. All of them remove their records in their own
  interactions; none is asked from a route action. Leads only, nothing changed. (`ElevatorDoors.Line` is the doors'
  `SimLine`, but a Sim in the lane wait is not in the doors' use list and its interaction targets another object, so
  the shared cleanups do not reach it.)
- **State freed only in a route action's `OnReset`:** `PortalAction.OnReset` is the only one. The same gap exists for
  the lane rows of every portal (doors, gates, stairs): a Sim reset between the lane wait and the portal action keeps
  its row. On other portals such a row only blocks Sims from the other end. Lead for `lanegone` (PR #936), which so far
  frees rows of destroyed Sims only; not built here to keep the two PRs apart.

## 5. Counters and checks

| Slot | Meaning |
|---|---|
| 7360 | looks that found confirmed left-over state |
| 7361 / 7362 / 7363 | line records taken out / lane rows freed / car use-list entries taken out |
| 7364 / 7365 | would (switch off) / exempt (stays 0 since docs/1024) |
| 7366 | errors |
| 7367 | of the removed: state of destroyed Sims |
| 7368 | first looks (live Sim seen once, not yet confirmed) |
| 7369 | `elevcancelkeep`: reasons put back |
| 7370 / 7371 | would (off) / exempt |
| 7372 | kept reasons dropped (no lane search in the same tick) |

- Offline: `node tools/selftest/elevgone/run.ts` (27 checks).
- In game: `ElevSkipCheck` ends with the `elevgone` and `elevcancelkeep` counters and last lines.
- Spool job `s2420-elevgone-bp`: Bridgeport soak, switches off / on / on / off.
- Expected: errors [7366] 0. [7364] in the off firings says how often left-over state occurs at all; if it stays 0 over
  several soaks the fix is a guard for a rare case, not a smoothness gain.

## 6. Forced repros (2026-12-21)

- `elevgone-force` (queue `tools/harness/queues/force-pr942-1221.json`, Baseline-BP-Spring). The agent step `elevgone_force` makes a
  temporary Sim take an elevator door's only lane with EA's LockRoutingLane, destroys it, then runs EA's GetFreeRoutingLane for
  another Sim. Three arms: NPC off, NPC on, household on (the arm "household exempt" went out with docs/1024;
  the game run of 2026-12-24 showed both fixes acting on a household Sim with the hh switch off, as that rule wants).
- `elevcancelkeep-force` (same queue). The agent step `elevcancelkeep_force` puts a Sim with a cancel behind another Sim in the
  doors' line, runs EA's WaitForTurn, WaitInLine's ClearExitReasons and the lane search, and reads whether the cancel is back.
  Same four arms. elevskip and crowdport are off in both repros.
- `ElevGoneCheck result` / `ElevCancelKeepCheck result` log `elevgone_would`, `_fixed`, `_errors`, `_exempt` and the
  `elevcancelkeep_*` counters. Built from code, not yet run in game.
