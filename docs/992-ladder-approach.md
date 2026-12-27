# 992. Ladders: where the 7.3 s goes, and the approach that is walked twice (`ladderkeep`, `spiralkeep`; 2026-12-05)

Branch `post/ladder-1205`. Follows docs/989 §5 ("the ladder approach is the open lead"). Sources: decompiled
`Sims3.Gameplay.Objects.Ladder`, `Sims3.Gameplay.Routing.PortalAction` / `PortalAnimateThroughAction` / `PathAdaptor` /
`ScriptAdaptor`, `Sims3.Gameplay.ObjectComponents.PortalComponent` (ilspycmd); the three game logs with `stairtimelog`
on (2026-11-25 forced repro s561; 2026-12-04 spool jobs `s2180-hhstairs` and `s2181-angleentry`: Isla Paradiso,
Collins at Colonial Casa, four household Sims, autonomy off): 147 ladder uses, 550 straight stair uses, 36 spiral uses.

Marks: [verified] = read in the decompiled code or counted from the logs in this session; [inferred] = concluded.

## 1. What a ladder use is [verified, code]

1. `PortalAction.PerformAction` locks a lane. `Ladder.LadderPortalComponent.GetStartSlotsForApproachingSim` ends with
   `preferredLaneSelected = false` on every call.
2. So `PortalAnimateThroughAction.DoPortal` always plans its own walk to the lane start (`GetPathToLane`, a plan to
   the *slot*, with the slot's facing: `PlanToSlotNotPosition`), puts it in place of the route's first path and walks
   it with the stop animation. `DestinationObstructedEnabled` is off for this walk.
3. `OnPortalStart` runs the interaction `PortalClimb`: wait for the turn in `Ladder.Line` (one climber at a time, wait
   where you stand), then, climbing up, `SetPosition` / `SetForward` to the shared bottom slot (EA's own snap), the
   state machine `ladder` from `EnterBottom` / `EnterTop` to `Exit`, and the Sim is placed on the lane's far slot.
4. Because of 1, `DoPortal` returns `ContinueAndPopPathAndReplan`: the rest of the route is planned again after
   every climb (102 of 102 climbs; the plan itself takes 2-5 ms).

## 2. Where the time goes [verified, logs; the split by subtraction is inferred]

The `stairtime:` figure of docs/989 ("approach 7.3 s") is the whole portal action: for a ladder the line says
`climb included`. Its parts:

| Part | Climb up (51) | Climb down (51) | Whose |
|---|---|---|---|
| Plan of the walk to the lane start | ms | ms | EA |
| Walk to the lane start, stop, face the slot | 0-3.3 s over 0.0-2.0 m (mean 0.9 m) | about 2 s over 1.3-2.0 m (mean 1.9 m) | EA; nothing measured to remove (docs/686 §32.3: the stop flag is under 0.03 s) |
| Turn in the ladder's line | 0 of 51 | 13 of 51 waited about 5 s (4.7-5.9) for one other climber (12.3-13.5 s in all) | EA rule; `laddershare` (on for other Sims), `laddersharehh` (off) |
| Climb animation | 6.4 s (the use with a 0.0 m walk: 6.43 s) | about 5-5.5 s (7.31-7.9 s less the walk) | EA's animation, kept |
| Replan after the climb | ms | ms | EA |
| Whole action without a line wait | median 7.5 s (6.4-9.7) | median 7.6 s (7.3-8.9) | |

So about 85% of the 7.3 s is EA's climb animation and is not ours to shorten. The walk in front of it is 1-2 s.

What is waste:

| Finding | Count | Cost per case | Fix |
|---|---|---|---|
| **The walk to the lane start is stopped and walked again** (§3) | 37 of 147 ladder uses (25%); spiral stairs 1 of 36; straight stairs 12 of 550 (2%) | 1.19 s walked (median 1.07, up to 3.25), then a stop, a replan of the whole route and a second approach | `ladderkeep`, `spiralkeep` (new) |
| Line wait behind one climber, household Sims | 13 of 51 climbs down | about 5 s | `laddersharehh` exists, off (two Sims in the `ladder` state machine: docs/686 §8); not changed here |
| The portal action ends with `Terminate` at the foot | 8 of 147 (7 of them 0.03 s after the start: `GetPathToLane` failed) | route failure, the order starts over (about 2 s) | lead, §6 |

## 3. The approach that is walked twice [verified, code + logs]

`PathAdaptor.FootprintReplanCallback` (a footprint on the route changed, e.g. another Sim stopped or started near the
foot), `PartReplanCallback` and `ScriptAdaptor.RouteExitReasonsAddedCallback` (`ExitReason.Replan`) call
`ForceReplan(false)` on the current route action. For a portal action that sets `mbReplan`, and
`PortalAnimateThroughAction.ForceReplan` adds `InterruptionRequested` while the animation has not begun. `DoPortal`
then stops the walk, queues a `ReplanRouteInterruptAction` and returns `Continue` (the only way `DoPortal` returns
`Continue`). The new plan leads to the same ladder (the Sim keeps its lane lock), `DoPortal` runs again, plans the walk
to the lane start again and walks it.

Once the climb has begun the game keeps such a request for after the portal (`PerformAction`: `mbReplan` turns the
result into `...AndReplan`). For a ladder the replan after the climb happens anyway (§1.4). So in the last steps the
stop buys nothing: the only part of the route not replanned a few seconds later is the 0-2 m walk it interrupts, and
that walk runs with `DestinationObstructedEnabled` off already.

Logs: every `stairtime:` line of a ladder with `result Continue` is such a stop: 37 (both lanes; 0 of 10 with one Sim
alone in s561, 37 of 137 with four Sims using the ladder). Path lengths at the stop 0.3-1.9 m.

## 4. `ladderkeep`, `ladderkeephh`, `spiralkeep`, `spiralkeephh` (new)

`LadderKeep.cs`, rules `LadderKeepCore.cs`. One swap: `PortalAnimateThroughAction.ForceReplan`. The request is dropped
(the game's replan after the climb stands in for it) only when all of these hold:

- the portal is a ladder or spiral stairs (exact `LadderPortalComponent` / `StaircaseSpiralPortalComponent`);
- `load` is false (replans after loading or build mode stay the game's), the portal still exists;
- the action is inside `DoPortal`'s walk to the lane start: after `DoPortal` began, before the climb asked its line
  (`SimQueue.WaitForTurn`, the existing line hook), animation not begun;
- the Sim is within `kClipPortalNear` (1.5 m, the existing portal clipping distance) of the lane start, on its level;
- the walk is not older than `kLadderKeepMinutes` (10 sim-minutes; the longest approach in the logs is 3.3): a Sim that
  something holds for longer gets EA's stop and replan.

Nobody is moved, no lane rule and no animation changes, nothing is teleported. What appeared in those last steps is
walked through: clipping at the portal. A player's cancel or new order does not come through `ForceReplan` and is
untouched. Scope: the walking Sim; a household or selected Sim needs the `hh` switch. Off = compare mode ("would").

| Switch | Default | Why |
|---|---|---|
| `ladderkeep` | off | new, not yet run in game |
| `ladderkeephh` | **off** (the contributor had it on; imported off, no household run) | portal clipping only, the same kind as the stair variants of docs/989 §3; does nothing while `ladderkeep` is off |
| `spiralkeep` | off | sibling (§5), 1 case in the logs, not yet run in game |
| `spiralkeephh` | off | no household spiral use in the logs |

Counters 7240-7248 (`kCounterSlots` 7280; block 7240-7279, 7249-7279 spare): ladder kept / would (off) / exempt /
too far / spiral kept / spiral would / approach too old / errors / uses timed in parts. Check
`LadderKeepCheck result | run`. Selftest `tools/selftest/ladderkeep` (62 checks).

`stairtimelog` now gives the parts for ladders and spiral stairs:
`climb included (walk 1.05 s, line 0.00 s, climb 6.43 s)`, from the moment the climb asks its line and the moment the
line answers (two marks in the existing `SimQueue.WaitForTurn` hook, no new swap). The next run measures §2's split
instead of inferring it. A `ladderkeep:` line is written per kept (or would-keep) request while `stairtimelog` is on.

Proof status: built from code + log evidence (3 runs, 37 cases), compiled (Roslyn), selftest ok, swap audit ok,
**not yet run in game**. Expected read in a run: `result Continue` ladder lines go from about 25% of uses to 0 in
the on arm, counter 7240 equals the off arm's 7241 rate, no `Terminate` increase, errors (7247) 0.

Spool job `s2230-ladderkeep` (queued, not waited for): the `s2181-angleentry` trips (four Collins Sims, stairs and
ladder, crossing Go Heres), arms `ladderkeep` + `spiralkeep` off / on (ABBA), `stairtimelog` on.

## 5. Same shape elsewhere

Rule `tools/static/portal-lane-replan.semgrep.yml`: a `GetStartSlotsForApproachingSim` that clears
`preferredLaneSelected` on every call. Run over the decompiled gameplay code and `mods/` (30 files with that method):
2 hits, `Ladder` and `StaircaseSpiral`. `StaircaseSpiral` is fixed here (`spiralkeep`). The conditional cases
(`ElevatorInterior`, a lane that was busy) are the game's lane-switch case and keep EA's behaviour. Straight stairs
report the planned lane, so a replan request there is not covered by a later replan: not touched.

## 6. Leads, not fixed here

- **`Terminate` at the foot** (8 of 147): seven came 0.03 s after the start (`GetPathToLane` failed), four of them on
  lane 0 with the approach heading 132 deg off the lane, i.e. the Sim was handed the other lane than the planned one
  and the plan to its foot slot failed; the route fails with EA's failure animation. [inferred] the planned lane was
  held from the top and `GetFreeRoutingLane` gave lane 0 without a path test; with four Sims at the foot a standing
  Sim may also close the slot. No lane-0 climb completed in the three logs (26 lane-0 uses: 22 stopped by §3, 4
  terminated). Needs a run with `ladderkeep` on to see whether lane 0 then works at this ladder.
- **Household line waits** (13 of 51 climbs down): `laddersharehh`, see §2.
- `angleentry` (ladder from below: point plan instead of slot plan) ran as `s2181-angleentry` (PASS, 2 + 2 firings); its
  arms are not marked in the game log, so the parts log of §4 is what a rerun needs to show a gain.

## 7. Checks

`node tools/selftest/ladderkeep/run.ts`, `build-fixes.ts`, `build-agent.ts`, `swap-stack-audit.ts` (one new row,
appended), `fix-repro-check.ts`, `proven-fixes.ts`, `interaction-sweep-report.ts`, `pr-preflight.ts --base upstream/main`.
