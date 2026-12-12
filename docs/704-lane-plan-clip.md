# 704. A Sim on the phone on a door's lane end: `laneplanclip` / `laneplancliphh`

2026-12-11, branch `fix/laneplanclip-1211` (on `test/combo-1211`), default off, **built from code, not yet run in game**.
Source: player log 2026-12-11 (v0.3.4, France, home lot, issue 1). Code: `mods/ts3fixes/src/LanePlanClip.cs`,
`LanePlanClipCore.cs`, the rule call in `BlockedUse.cs` (`BuRouteHook.RouteLanePlan`), the companion in `LaneIdle.cs` /
`LaneIdleCore.cs` (§3). Counters 9380-9396 (`docs/registry.md`). Self-checks `tools/selftest/laneplanclip`,
`tools/selftest/laneidle`. Repro `laneplanclip-force`.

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
tendclip had the same lot-wide privacy read; fixed 12-11 with the same helper (docs/895 §2c).

## 9. doorstopstep: a walk that stops in the doorway (2026-12-12, built from code, default off, NOT RUN)

**Case [verified, player log line 9292].** Michael Felder's walk (cmd 347, PutDownHeldObject) ended on the door spot
itself (1083.4,34.7,925.6; DoorSingleFranceLouver at 1083.5,34.7,925.5, rooms 0/6), 16.9 m short of its goal. He then
took a phone call where he stood. Every plan through that door failed 18 until the player's Go Here (cmd 353) moved him.
A teleported holder does not close a door to a fresh plan (docs/686 §7a, measured 12-12), so the walk that stopped inside
the portal is the likely source [inferred, ledger §678].

**What EA does [verified, decompiled].**
- `PhoneCell.RouteToPhone` (cell and smart phones) is `return true`. `Phone.AnswerCall` and `PlaceCall` call it first.
- `Phone.Answer.Run` never asks whether the spot is fit to stand on.
- `Phone.Call.MoveToSafePositionBeforeCall` and the chat loop ask `Call.CanStayInCurrentLocation`. That reads the native
  `Route.IsOkToIdleAtCurrentLocation` (radius 0.5 m), which does not read portal lanes; when it answers no, EA wanders
  2-5 m in the room.
- `Sim.LoopIdle` stays put.

**Existing fixes checked.** None acts before the stationary use:
- laneidlenudge, laneholderpush and laneplanclip answer an 18 that another Sim's plan has already met.
- standwait* acts in a stand-and-wait.
- doorgenholdswap, exitwaitclip / exitpushclip and the door-host fixes (doorshare, door memo) do not read a Sim standing
  in a portal.

**Fix (`DoorStopStep.cs`, rules `DoorStopStepCore.cs`, counters 9680-9691).**
- **Mark.** In `BuRouteHook.RouteEnded`, before its exit-reason test, a walk that answered false marks its Sim when both
  hold:
  - the Sim stands within 0.5 m of the segment between a door lane's two ends, on that floor;
  - the Sim is at least 0.5 m from its goal.
- **Step.** The step runs at the Sim's own `PhoneCell.RouteToPhone`, before the phone comes out (the one swap, made only
  when the switch is on at load), or at its next `Sim.LoopIdle`, after laneidlenudge's step and not at an object's slot.
  The Sim must still be on that spot and in the portal. It then walks to the first free spot just beyond the lane's ends:
  - the nearer end first: 0.8 m, 1.0 m, 1.0 m ±0.45 m aside, then 1.25 m out;
  - 0.75 m from every lane end, no Sim within 0.5 m, no crib;
  - planned within the door's two rooms, a walk of 2 m at most.
- **Kept.** Moved, stale (60 sim-min), walking, privacy, synced to another Sim, not standing, 5 sim-min cooldown.
  Household and selected Sims step only with `doorstopstephh`.
- **A player's order** (the call) still runs, after the step. It is counted apart (9688).
- **Never** a teleport, a cancel or a redirect.
- **Switches.** Off at load: no swap and no mark. On at load and set off later: compare mode ("would step", 9683).

**Where it differs from EA.** A caller or idler stands about 1 m further from the door, out of its lane. Michael's call
would have started beside the door, and the door would have stayed open.

**Checks.**
- Selftest `tools/selftest/doorstopstep`: 25 of 25 hand mutants caught.
- Forced repro `doorstopstep-force`, UNVERIFIED. It uses the laneplanclip-force layout:
  - Ben's Go Here through the inner door, cancelled by a TEST-ONLY polling task the moment he is inside the portal;
  - then a player-directed CallChat.
  - Off arm: "would step", and Ben calls in the portal. On arm: stepped at a phone use (household, player's order), and
    Ben is out of the portal.
  - The run is HOLLOW when the cancel lets him finish the door (`where:` not marked).
