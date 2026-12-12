# 704. A Sim on the phone on a door's lane end: `laneplanclip` / `laneplancliphh`

2026-12-11, branch `fix/laneplanclip-1211` (on `test/combo-1211`), default off, **built from code, not yet run in game**.
Source: player log 2026-12-11 (v0.3.4, France, home lot, issue 1). Code: `mods/ts3fixes/src/LanePlanClip.cs`,
`LanePlanClipCore.cs`, the rule call in `BlockedUse.cs` (`BuRouteHook.RouteLanePlan`), the companion in `LaneIdle.cs` /
`LaneIdleCore.cs` (§3). Counters 9380-9396 (`docs/registry.md`). Self-checks `tools/selftest/laneplanclip`,
`tools/selftest/laneidle`. No forced repro: a standing holder does not close the door to a fresh plan (§8); proof by
soak counters 9380-9392.

## 1. What the log shows

- An NPC's walk ended on the door spot (0.1 m from the door's centre) and he took a phone call there. In the next minutes
  12 replans of one household Sim, two Go Here / Visit orders of another (player orders) and a third Sim's social and
  Come And See all failed `FailedBecauseDestinationPortalLocked` (18) from the room behind the door, "locked 0", no
  privacy line. The player's Go Here of the NPC away ended it; every route after that succeeded.
- None of our fixes saw it: these are plan failures, not stand-and-waits (standwait family), and laneidlenudge's step
  runs at the holder's `Sim.LoopIdle`, which a phone call never reaches.

## 2. What EA does [verified, decompiled with ilspycmd]

- `Phone.CallChat.DoChat`: `while (!actor.WaitForExitReason(...)) { if (!Call.CanStayInCurrentLocation(actor) ...) Wander(...) }`.
  No `LoopIdle`. The caller wanders only when `Route.IsOkToIdleAtCurrentLocation` says no (EA's own "do not phone in a
  doorway" intent); a spot on a lane end can pass that test and he then stands there for the whole chat.
- `RoutingComponent.PushSimsStatic`: a standing Sim with an interaction gets `BePushed` only when that interaction is
  `IBePushedCanCancel` (bar, tanning booth, treehouse) or the caller passes `bForceAllowPushOutOfInteraction`. Phone.Call
  is neither, so the door's push is refused.
- `Door.DoAdditionalLaneChecks` (the only EA code that pushes lane holders) runs after a plan that **succeeded**; here
  every plan fails first.
- The 18 itself (docs/686 §7a, docs/895 §2a/§2b, verified bytes): the goal step's lane-end cell test `0x6338A0` reads the
  holder's footprint. That test skips the route's ignored objects (`O+0x38`); a Sim's footprint is class 1, which is never
  cached, so a replan with the Sim ignored reads the cell again (no probe plan needed).
- `OnPortalPathPlan` puts only a refusing door (`DoorRestriction`: the player's lock, a hidden room) or a script lock
  (`args.Locked`: privacy, tomb mummy) into `LockedDoorsDuringPlan`; "locked 0" means none.

## 3. Fix

**Trigger** (`LanePlanClipCore.Decide`), in the game's DoRoute (the one DoRoute hook, `BuRouteHook.RouteBlocked`, first
rule; on the walker's own task, where its walk is):
1. the plan failed 18;
2. no door refuses the walker: `ClipEngine.CcPortalLock` for the walker's room and the goal's room
   (`LockedDoorsDuringPlan`, `CommonDoor.IsAllowedThrough` of each door of those rooms) plus `IsAllowedThrough` of the
   holder's own door;
3. no privacy situation holds for it (`CcPortalLock`'s StandWaitLocked rule, every room of the lot);
4. a standing Sim (not the walker, not walking) within 0.5 m (`Door.DoAdditionalLaneChecks`' radius) of a lane end of a
   door of the walker's room or the goal's room, then the other doors of those lots (32 doors, 3 Sims at most);
5. scope: a human walker; household, selected and unknown-scope walkers only with `laneplancliphh` (which acts only with
   `laneplanclip`); a clip plan that failed less than 1 sim-min ago for this walker waits (no replan loop).

**Action:** the same route planned again (`Route.Plan`, the route's own destinations) with only those Sims on the
route's ignore list (`AddObjectToIgnoreForRoute`, the clip engine's way). Walls, objects, other Sims, the door's own lock
callback and privacy still count. Walked only when the plan succeeded and ends on no Sim (`BuSimAt`, 0.5 m) and in no
crib. The walker walks through the holder at the door: a portal, so no grace (movement rules). After the walk the
ignores are removed on every path (a `finally` round the walk); if a Sim stands where it ended (a holder that moved there
meanwhile) it takes laneidlenudge's short in-room step (`LinPlan`, under 1 m; a player's order under 0.5 m). A player's
order keeps its goal: only the way changes. Nothing is cancelled, pushed or teleported.

**Companion (laneidlenudge, `LaneIdle.cs`, under its existing switches):**
- `LaneIdleCore.AtObject` treats an interaction whose target sits in an inventory (the phone, a handheld) as not at an
  object, so such a holder is stepped at its idle when it has one.
- A phone call has no idle point, so at a new mark (the blocked Sim's failed plan) such a holder gets EA's door push
  (`PushSimsStatic` with the door's distances) forced out of its interaction at the blocked Sim's inherited priority
  (`LaneIdleCore.PushDue`). EA's queue takes it only for a higher priority (`AddNextIfPossible` +
  `HigherPriorityNext`): a player's order beats an autonomous call, an autonomous walker does not. Same gates as the
  step: NPC (household with `laneidlenudgehh`), standing, not walking, no privacy, not a player's order (that one gets a
  shift under 0.5 m only, never a push), one per Sim per 5 sim-min. Counters 9393-9396.

**Off at load:** nothing runs (one static test in RouteBlocked). On at load, then off: compare mode ("would clip").

## 4. Where the results differ from EA

| Case | EA | laneplanclip on |
|---|---|---|
| Plan through a door whose lane end a standing Sim covers, no lock, no privacy | 18, the walker's route-fail balloon; a player's order fails | the walker walks through the holder at the door to its own goal |
| Same, a player-locked door, a hidden room, a refusing door rule | 18 | 18 (unchanged) |
| Same, a privacy situation that holds for the walker | 18 | 18 (unchanged) |
| Household walker without `laneplancliphh` | 18 | 18 (unchanged) |
| The clip plan would end on a Sim or in a crib, or still fails | 18 | 18 (unchanged; this walker's next case waits 1 sim-min) |
| An NPC on the phone on a lane end, a blocked Sim with a higher priority (laneidlenudge on) | stays, the call goes on | EA's push is taken: the call ends and he steps away |

## 5. Pre-mortem

- **The walker stops at the holder while following** (the follower's own obstacle test may not read the ignore list):
  then the stand-and-wait cycle runs with the same route (its replans keep the ignores) and standwaitfix / standwaitlaneclip
  take it as before. The repro's clip arm tells (reached=True or a standwait line).
- **The ignore list stays on a route EA keeps** (a route reused after the walk): removed in a `finally` on every path,
  including a reset's unwind; an exception in the plan step removes them before rethrowing.
- **A holder in the middle of the house** (the blocked door is neither in the walker's nor the goal's room): read after
  the room doors (lot-wide, 32 doors). A door on another lot in between is not read: the case stays EA's.
- **Clipping elsewhere than at a portal:** the ignored Sims stand within 0.5 m of a lane end; the path passes them there.
  If a holder walks off into the walker's path during the walk, the walker can pass through it there (rare; the end test
  after the walk still steps it off a Sim).
- **iafailmemo / reachcache** (both off by default) can answer the replan from a memo with no plan; then the case is kept
  (counted "no plan"). Not changed here.
- **A plan that never reaches DoRoute** (a caller that tests the plan first and gives up): not covered; those callers
  keep EA's answer. laneidlenudge's mark (RflPlan) still runs for them.
- **The forced push ends an NPC's call** (companion): EA's own fire and object pushes do the same; only NPCs (household
  with `laneidlenudgehh`), never a player's order, only when EA's priority rule takes it.
- **Pets** are out of scope (petrelax has its own lane rules).

## 6. Checks and repro

- `node tools/selftest/laneplanclip/run.ts`: Decide / Holder / EndOk / After / PrivacyRoom / ToHolder with controls, 28 hand mutants caught.
- `node tools/selftest/laneidle/run.ts`: AtObject with inventory targets, PushDue, 34 hand mutants caught.
- In game: `LanePlanClipCheck run|result`, aids `mop:<waiter>:<holder>`, `stage:<waiter>`, `call`, `go`, `where` (TEST-ONLY).
- Repro `laneplanclip-force` (tools/harness/repros.json), arms off (would, not reached) and clip (clip walks with a player's
  order, reached): a two-room layout; Ana (household) set on the far lane end of the inner door, EA's puddles
  (`PuddleManager.AddPuddle`) on the far room's tiles beside it (0.9-1.3 m, not ahead) and EA's `Terrain.MopPuddle`
  ordered: the soaks' holder (§7). [verified, decompiled `Terrain.Mopping`] `MopTile` routes to a
  `RadialRangeDestination` of min 1 m and no max, then `DoTimedLoop(PuddleManager.TimeToMopPuddle = 5 sim-min)` per tile, so
  a mopper already 1 m or more from each puddle mops them in place. Gate: Ana in MopPuddle within 0.5 m of the lane end 3 s
  later; the off arm must show the 18. Ben's Go Here goes past the door, not to the puddle or the mopper (§7 `ToHolder`).
  Run d (2026-12-11) was VOID: "MopPuddle refused by the queue". `InteractionQueue.Add` refuses only when the entry's
  `Test()` fails; MopPuddle's test wants `World.GetTerrainType(hit) == LotFloor` and a puddle on the hit's own tile, and the
  hit came from `World.GetWorldPosition` (height not read: inferred cause). The aid now orders through Terrain's own entry
  (as the player's click), tries each puddle at the lane end's floor height first, and names the test result, tooltip and
  tile reads of every refusal.
  Run e (2026-12-12) named it: `test GenericFail (terrain LotTerrain, puddle True)` at both tile points from
  `World.GetWorldPosition`, although build_layout reported every house tile floored (same native terrain read at its own
  tile centres). The aid now samples points 0.9-1.4 m beside the lane end and keeps, per side, the first one EA's own
  `Terrain.MopPuddle.TestMoppingTile` accepts after `AddPuddle`; that point is the click.
  Run f (2026-12-12) showed the real cause: "the lane end reads terrain LotTerrain". The stage's door was the front door
  (map X, on the waiter's own tile 1,4, nearer than the map door), so the "far room" was outdoors, where EA's mop is
  never offered; the phone runs a-c staged the caller on the same outdoor spot. `LpcStageDoor` now takes inner doors
  only: both lane ends in an indoor room (room 0 is outdoors) on a floor (`World.GetTerrainType == LotFloor`).
  Run g (2026-12-12) staged Ana mopping on the far slot end of the inner door, but Ben's Go Here planned and walked through
  (off: would clip 0; laneholderpush1211 d alike). Docs/686 §7a: a Sim footprint is passable to the lane-end cell test unless
  the route blocks on people, so where a standing holder closes the door is read in game: the stage sets the holder on each
  candidate spot (far/near slot end, threshold midpoint, door position, 0.25 m past each end), plans the waiter's own route
  to the goal (no walk, plain and with `BlockedByPeople`), names every answer and takes the first spot that answers 18; a
  `probe` gate re-plans with the holder mopping. No spot answering 18 is the evidence that a standing Sim alone does not
  close the door here, and the case goes to soak counters.
- Repro `laneplanclip-phone` (optional, its own held job): the nudge arm (laneidlenudge's push of an NPC in
  `Phone.CallChat`). It is HOLLOW where no spot within 0.4 m of a lane end passes `Call.CanStayInCurrentLocation`, and a
  HOLLOW there does not block `laneplanclip-force`.
- Why the phone left the main repro: three VOIDs of laneplanclip1211 (2026-12-11), each on another gate.
  (a) set on the lane end, the caller was walked 4.2 m off by `MoveToSafePositionBeforeCall` (a cell phone's
  `ShouldSimMoveBeforeUsing`; DoChat's loop does the same). (b) CallChat refused for Cornelia Goth -> Artie Page while the
  first load's Judy Bunch queued: `Call.CallDefinition.Test` refuses an autonomous call on the world lot, outside
  PhoneService's call hours or with no relationship to a Sim `CanCallSim` allows, and `PhoneCell.TestPerPhone` during a
  fire; the call step now tries holders x callees and names every refusal. (c) no spot within 0.4 m of the map door's lane
  ends passed `CanStayInCurrentLocation` (native `Route.IsOkToIdleAtCurrentLocation`, 0.5 m; what it reads is not read).
  So EA itself walks a caller off a lane end its idle test refuses; the player's caller stood where that test passed.
  Package built `--on kLanePlanClip,kLanePlanClipHousehold,kLaneIdleNudge,kLaneIdleNudgeHousehold`.
- Siblings: `tools/static/exit-reason-wait-loop.astgrep.yml` lists EA loops that stand on `WaitForExitReason` with no
  `LoopIdle` (49 in the decompiled gameplay code, Phone.cs DoChat among them): each is a holder with no idle point that
  only laneplanclip (the waiter) or the forced push (the holder) can resolve. Lead, not changed: standwaitfix's own push
  of a lane holder (StandWait.cs) is not forced, so it is refused by the same holders.

## 7. combo1211g Isla Paradiso, Collins: kept for a bath in another room (2026-12-11, built from code, NOT RUN)

**Log (combo1211g-all-ip, laneplanclip + laneplancliphh on).** Counters 9380-9392: 17 cases, 0 clip walks, 14 kept for
"a privacy situation holds for it", 2 "no plan with the holders ignored", 1 cooling. 15 of the 17 are the upstairs
`DoorSingleCountry` at 932.4,58.0,1202.5 (rooms 9 > 15). Every privacy that kept them is a `BathtubPrivacySituation` in room
6 (the tub at 931.5,58.0,1209.5; standwait: "on the way, room 6" / "start room 6"), never room 15, and no walk went into room 6.

**Why [verified, decompiled].** `PrivacySituation.OnPortalPathPlan` locks only a portal whose `RoomTo` is its owner's room.
`ClipEngine.CcPortalLock` (shared with tendclip) reads the privacy situations of every room of the lot, so any bath in the
house kept every lane case on that lot, a walk out of a bathroom included.

**Change (inside laneplanclip, no new switch).** Up front only the goal room's privacy counts
(`LanePlanClipCore.PrivacyRoom`; goal unknown: every room, as before). A bathroom in use elsewhere is left to the replan: the
planner still asks EA's handler at every portal, so a way through it fails again and nothing is walked.
A walk to a Sim that is itself a holder (a social's starter routing to the partner waiting in the doorway, 21-25 sim-min
timeouts here) is kept without a replan (`LanePlanClipCore.ToHolder`, counted in 9386): the walk would end on that Sim.

**The two "no plan" cases.** Both walks ended on the holder: Rosemarie's `SocialInteractionA` to Christopher, who stood on the
lane end, and Martina's `MopPuddle` of the puddle Rosemarie was mopping. The puddle at 932.4,58.0,1201.5 lies 1 m inside
room 15. EA's `RouteToPuddle` ring (min 1 m, the puddle's room only) leaves the lane end (932.4,58.0,1202.5) as the mop spot:
`PlanFromPoint` names "blocker Sim at 932.4,58.0,1202.5" 13 times. A second puddle lies on the door tile itself. Even a
plan that succeeded would have been refused by `EndOk`. Why the planner answered 18 rather than ending on the ignored Sim is
not read (native).

**Rest of the jam.** 13 of 24 Collins standwaits at that door were MopPuddle Sims behind a MopPuddle holder, all on the same
puddle. That is mopclaim's case (docs/686 §43). The all arms run `mopclaim` but not `mopclaimhh`, so household moppers
pile up. In combo1211f the puddles were downstairs, so only 3 mop routes touched this door.
Lead: tendclip has the same lot-wide privacy read (`CcPortalLock` without a room), not changed because it is proven in game.

## 8. Measured: a standing holder does not close the door to a fresh plan (2026-12-12)

**What was run.** Reruns laneplanclip1211 h and laneholderpush1211 e (`fix/laneplanclip-1211` c2ae98f79,
`fix/leadsB-1211` e7d8b9e51). On the inner door of the two-room layout, the stage set Ana on six spots in turn: the far
and near slot lane ends, the threshold midpoint, the door's own position, and 0.25 m past each end. At each spot it
planned Ben's own route to a goal 2 m past the door with `PlanToPoint`, without walking, once plain and once with
`BlockedByPeople`. Both runs: **1/1 (Succeeded) at every spot, in both modes.**

Runs g/d before them had Ana mopping on the far lane end (on_end=True). Ben's Go Here planned, walked through and arrived
(off arm: would clip 0, reached=True).

**What it means.**
- A Sim standing or mopping in a doorway, on any lane spot, does not make a fresh plan through the door answer
  `FailedBecauseDestinationPortalLocked` (18). This holds with people blocking too.
- The lane-end cell test of docs/686 §7a is not failed by that Sim's footprint alone.
- So the forced repros `laneplanclip-force`, `laneplanclip-phone` (§6) and `laneholderpush-force` (docs/705) cannot stage
  the case. They are retired, and the switches are EXEMPT in `tools/harness/fix-repro-check.ts`.
- The TEST-ONLY aids (`mop:`, `mopauto:`, `probe`, `stage:`, `call`, `go`, `where`) stay in `LanePlanClip.cs` as the
  probe that measured this.

**Where the player's 18 must come from [inferred].** Not the holder's standing footprint. Candidates, most likely first:
1. **A lane claim left by a walk cut inside the door.** Player log line 9292: Michael Felder's walk (cmd 347,
   PutDownHeldObject) ended on the door spot itself (1083.4,34.7,925.6, door at 1083.5,34.7,925.5), 16.9 m short of its
   goal. Then he took the call there. Every plan through that door failed until the player's Go Here (cmd 353) moved
   him; every route after that succeeded. A Sim whose route stops while it traverses the portal may still hold the
   portal's lane, as the door's own state. Our staged holders were teleported (`SetPosition`) and never entered the
   portal on a route, which fits 1/1 everywhere. This is the path the logs point to. Not read in native code.
2. **A replan after a stand-and-wait** that reads a stale lane (docs/686 §7, §7c).
3. **The door's own lock state.** In the combo soaks, 29 of the 40 laneplanclip "kept" lines with a lane holder are
   "a door locked to it (the player's lock or its door rule)" (counts below). There, the 18 came with a door that
   refuses the walker.

Our fix does not depend on which path it is. laneplanclip acts on an 18 with a Sim on a lane end and no lock or privacy,
and re-plans ignoring only Sim footprints. If the lock is in the door's lane state rather than the footprint, that re-plan
fails too ("no plan with the holders ignored", counter 9385) and nothing is walked.

**Soak evidence so far.** These are laneplanclip / laneholderpush log lines across the six combo-1211 i/k soaks:
combo1211i-all-ip, -npc-bp, -all-bp and combo1211k-all-ip, -npc-sv, -all-sv. All six were PASS.

The lines are capped at 20 per minute and are lower bounds. The counter totals below are exact: every combo job reads
slots 9380-9399 and 9460-9529 with `reflect_get` at soak end (`combo1211{i,k,l}-jobs.py`, table `GROUPS`), and
`combo1211-sum.py` prints them per arm. The off arms ("would") were not run in those soaks.

| | laneplanclip |
|---|---|
| clip walks | 1 (k-all-ip, Collins upstairs, Rosemarie past Christopher mopping on the door position) |
| kept: door locked to it | 29 |
| kept: out of scope (household without hh, or not human) | 6 |
| kept: walk to a lane holder | 2 |
| kept: privacy | 1 (Judy Bunch's bath) |
| kept: walk would end on a Sim | 1 |
| kept: no plan with the holders ignored | 1 |

| | laneholderpush |
|---|---|
| pushed | 8 |
| kept: with the waiter | 9 |
| kept: NPC behaviour or a queued action outranks | 8 |
| kept: not standing | 3 |
| kept: player's order | 2 |
| kept: household | 1 |

Errors: no error line for either.

Counter totals over the same six soaks (sum of the per-arm reads; per arm in `combo1211-sum.py`):

| laneplanclip slot | total |
|---|---|
| 9380 cases | 41 |
| 9381 clip walks | 1 |
| 9382 off: would clip | 0 |
| 9383 kept: lock or privacy | 30 |
| 9384 kept: exempt (household without hh, not human) | 6 |
| 9385 kept: no plan with the holders ignored | 1 |
| 9386 kept: end on a Sim or crib, or a walk to a holder | 3 |
| 9387 cooling, 9388 walk stopped, 9391 player's orders | 0 |
| 9389 stepped off | 1 |
| 9390 household clip walks | 1 |
| 9392 errors | 0 |

| laneholderpush slot | total |
|---|---|
| 9480 asked | 38 |
| 9481 pushed | 8 |
| 9482 not taken, 9483 off: would | 0 |
| 9484 kept: player's order | 2 |
| 9486 kept: household | 1 |
| 9488 kept: with the waiter | 9 |
| 9489 kept: outranked | 8 |
| 9490 kept: other (not standing) | 3 |
| 9485 privacy, 9487 at its object, 9491 cooling | 0 |
| 9492 asked from the no-idle-point report | 22 |
| 9493 asked from a stand-and-wait | 16 |
| 9494 errors | 0 |

