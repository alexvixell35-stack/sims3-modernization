# 895. Blocked targets from the 12-09 player log: Tend Garden repeats and boxed-in plants

2026-12-09 / 12-10. Source: player log 1209c (one 79-min Icolopolis session, ts3native 0.36.308, experimental switch set),
read with the decompiled C# (ilspycmd), our own code and, for §2b, Ghidra / REA on TS3W 1.67. `tendskip` is built from code
and not yet run in game; `tendclip` is proven in one forced repro (§2, run `clipr1210a`). Both default off.

## 1. Tend Garden plans again and again to a plant it cannot reach (`tendskip`, `tendskiphh`)

**Symptom** [verified, log 1209c]: George's Tend Garden planned to one frostable plant 5 times, each `NoPathToDestination`
with `blocker LightingFloorFairyLampNatural` and the same goal; three of them in one run, two of those with the Sim standing
on the same spot.

**Root (EA)** [verified, decompiled]: `Plant.TendGarden<T>.Run` loops over its wrapped chores (harvest, weed, water, optimum
fertilize, emotion charge) on its one target. `TryWrappedInteraction` clears the Sim's exit reasons and runs the next chore
whenever `IsChainingPermitted(previousSuccess)` holds, and that test lets `RouteFailed` through. Every chore starts with
`Plant.DoPlantRouteAndCheckInUse` (one radial plan to the plant's soil, valid room = the plant's room, `DoRoute`), so a
plant that needs three chores is planned three times, each failure with the route-fail walk and balloon. Only after the
last chore does the run add the plant to `IgnorePlants` and push itself onto the nearest other plant. EA's single-chore
chains (`WaterPlant`, `WeedPlant`, ...) add the target to `IgnorePlants` right after one failed route: dropping a plant after
one failed route is EA's intent; the wrapped loop misses it.

**Fix** (`TendSkip.cs`, `TendSkipCore.cs`): `Plant.DoPlantRouteAndCheckInUse` is swapped. When the route of a Sim whose
current interaction is a Tend Garden fails for good (after our `DoRoute` rules: `blockeduse`, `reachuse` and the rest had
their turn) and the Sim has `RouteFailed`, the run (interaction instance) and the object are remembered. A later route of
the same run to the same object answers at once the way EA's failed route does (`RouteFailed`, false): no plan, no
route-fail walk. The run then finishes its chore list on that plant with no further plans and continues to the next plant,
exactly as EA's loop does after the last failed chore. A route that reaches the object, another run or another object
forgets the record (up to 4 objects per Sim and run, the oldest dropped first; table capped at 256 Sims).

- No redirect: the player's pick is tried first with EA's full answer; the next plant is the one EA's loop would pick.
- No tuning; no clip, no snap, no wait.
- Scope: `tendskip` = Sims the player does not control (Tend Garden is pushed on other Sims by socials,
  `SocialCallback`), `tendskiphh` = household and selected Sims, only with `tendskip` on. Off = compare mode ("would").
- Installed only when `kTendSkip` is on at load (`ApplyTuned`); proof packages: `build-fixes.ts --on kTendSkip,kTendSkipHh`.
- Counters 8420-8424 (8425-8429 spare): skipped / would / exempt / remembered / errors. Line `tendskip:` (first 100).
- Self-check `tools/selftest/tendskip` (rule), `TendSkipCheck run|result` (in game).
- Repro `tendskip-check`: a 2x2 room closed by four walls (`build_layout`), `garden_plant` (new agent step) puts a weedy,
  dry plant inside and one outside, the selected Sim is ordered to Tend Garden on the boxed plant. Case check: the plant
  route has no fallback but the radial plan itself (min 0.7 m, any distance, the plant's room only), the closed room has
  no door, so every chore's plan fails; `blockeduse` only snaps to routing slots and `reachuse` needs no wall between.
  Off: `would` >= 1; on: `skipped` >= 1.

Siblings: `ClearExitReasons` + `RunInteraction` inside one interaction also appear in BarAdvanced, BoxStall and some store
objects (bar, casino tables, sauna); reviewed on the branch this came from (none repeats a failed target). Bookshelf ReadSomething is a
slot route (`RouteToSlot`), one attempt per interaction: covered by `blockeduse` / `blockedusehh`, not by this fix.

## 2. Tend a boxed-in plant by clipping through what boxes it in (`tendclip`, `tendcliphh`)

A player's wish (2026-12-09): "maybe Sims can clip through to tend boxed-in plants". Built within the movement rules:
elsewhere than portals a clip only after the shared 2-3 s grace, no teleport, never through walls, locked doors or Sims.

**Why the existing rules miss it** [verified, our code + decompiled]: `blockeduse` / `blockedusehh` work on routing-slot
destinations only (`BuIsSlotRoute`); `Plant.DoPlantRoute` plans a `RadialRangeDestination` (ring from 0.7 m round the soil,
the plant's room), so it never comes there. `reachuse`'s plant kind walks only a normal plan to the nearest point within
reach; a plant closed in on every side by objects has no such point.

**Fix** (`TendSkip.cs`, rules `TendClipCore` in `TendSkipCore.cs`), in the same swap of `Plant.DoPlantRouteAndCheckInUse`
(every plant chore routes through it: Tend Garden's wrapped chores and the single Harvest / Weed / Water / Fertilize /
Charge, so those siblings get the same path):
1. The ring is planned as `DoPlantRoute` plans it; a plan that succeeds is walked as EA walks it.
2. A failed plan: the Sim stands the shared grace (`HhGraceMs`, `kClipGraceMinutes` 2.5 = 2-3 s), then the same plan again.
3. Still failed: the plan again with only the objects that block it ignored (`Route.AddObjectToIgnoreForRoute`, the pattern
   of `socialjigclip`): the planner's named blocker, else the object within 1.6 m of the plant nearest the line from the
   Sim to the plant; one more per failed replan, at most 3. Never a Sim, a door / stairs / any portal, a crib, the plant or
   its soil. No `PassThroughObjects`, so walls, locked doors and Sims still block. Walked only when its end lies on EA's
   tending ring (within 1.6 m of the plant, its level), on no Sim and in no crib.
4. Otherwise EA's failed route (its route-fail walk, `RouteFailed`), and `tendskip`'s memo as before.
- With `reachuse` on, `tendclip` runs first; `reachuse` still gets the failed plan of step 4 (lead: let `reachuse`'s
  normal-plan walk go before the clip).
- Scope: `tendclip` = Sims the player does not control, `tendcliphh` = household and selected Sims, only with `tendclip`;
  humans only, not riding. Off = compare mode: a failed plant route counts as "would". Installed when `kTendSkip` or
  `kTendClip` is on at load; proof packages `build-fixes.ts --on kTendClip,kTendClipHh`.
- Counters 8630-8637 (8638-8639 spare): cases / grace walks / clip walks / kept / would / exempt / clip walk stopped /
  errors; lines `tendclip:`; `TendSkipCheck run|result` reports both rules. Self-check `tools/selftest/tendskip`.
- Repro `tendclip-check` (`tools/harness/repros.json`): a 1 x 2 closet (`build_layout`: walls, a door, no roof) with
  `garden_plant`'s weedy plant on its far tile; a fridge is made beside the closet's door and set 0.4 m outside the door's
  wall line, back to the door (`put_in_front from_wall/outside/back/readd`), so it covers the door's outer lane end. Case
  check: EA's only plan is `Plant.DoPlantRoute`'s ring (from 0.7 m, max radius -1, the plant's room) with no fallback;
  every ring place lies inside the closet and the only way in is the covered door, so the plan fails
  `FailedBecauseDestinationPortalLocked` (18) with no lock (§2a). Gates: the layout passed, a route into the plant's tile
  fails. Off arm: `would` >= 1, `clip=0`, the plant keeps its weeds; on arm: `clip` (or `grace`) >= 1, `errors=0`, the plant
  is tended. The 8-lamp `box` option of `garden_plant` did not block in the open (s2699: the ring reached past it).
- **Proven in game** (2026-12-10, run `clipr1210a`, Sunset Valley, package built with `--on kTendClip,kTendClipHh`, the
  selected Sim, so `tendcliphh`): off arm `cases=0 grace=0 clip=0 kept=0 would=1 errors=0`, the plant kept its weeds; on
  arm `cases=1 grace=0 clip=1 kept=0 would=1 errors=0`, line `selected Gale Lamp -> Soil ... (FailedBecauseDestinationPortalLocked
  lane end: 1 door(s) into room 1, blocker 0x0): walks through 1 object(s)`, and the plant had no weeds after. Earlier
  on arms of the same case (s2854, s2871-s2873) read `kept=1, clip=0`: the misses §2a and §2b fix.

### 2a. An occupied lane end reads "destination portal locked" (2026-12-10)

**Evidence (s2854, `tendclip-check`, on arm):** `cases=1, kept=1, clip=0`. The closet's way
in is closed by a fridge on the door's lane end. Tendclip's plan failed `FailedBecauseDestinationPortalLocked` (18) with
blocker 0x0 and stayed 18 after the grace and the blocker search (`kept, no plan with the blockers ignored`).

**Why** (verified bytes, §2b): with no script lock, the native goal step still answers 18 when a portal's lane
end fails the cell test because a footprint covers it. That test skips the route's ignored objects (but see §2b: its answer
is cached), so ignoring the object on the lane end opens the door, but the blocker search looked only near the plant and the planner names no blocker.

**Fix** (no new switch: inside `tendclip` / `tendcliphh`, default off). An 18 is read first
(`CcPortalLock`, rule `TendClipCore.PortalLock`):
- **locked**, EA's answer kept and never clipped: a door into the place's room that refuses this Sim
  (`CommonDoor.IsAllowedThrough`: a player-set lock, a hidden room, one way), a door the plan's own door rule refused
  (`LockedDoorsDuringPlan`), or a privacy situation behind any door of the lot that holds for him (StandWaitLocked's rule);
- **lane end** otherwise: the engine's blocker search first looks within 1.5 m of the doors into the place's room (never a
  Sim, a door or any portal, at most 3 objects, as before).
- Other failed plans try the same door candidates last, when nothing near the plant is left to ignore.
The walk still ends only where the chore is done; walls, doors and locks are never passed. Checks: `tools/selftest/tendskip`
(18 rules). Lines: `(... PortalLocked lane end: N door(s) into room R, ...)`, or `kept, a lock holds for him`.

### 2b. The lane test's answer is cached past the ignore list (2026-12-10)

**Evidence (s2871-s2873, on arm of `tendclip-check`):** still
`cases=1, clip=0, kept=1` with §2a in. Tend failed 18 at the closet door's lane end (`1 door(s) into room 1`), `kept, no plan with
the blockers ignored`: the fridge 0.4 m outside the door's wall line was within 1.5 m of the door, so it was ignored first,
and the plans with it ignored failed the same way.

**Why** [verified, Ghidra decompile and disassembly of TS3W 1.67 through REA; addresses as docs/92, docs/101]:
- The goal step (`Route_GoalStep 0x75C2D0`) asks `LotPlanner_GoalRooms 0x63F490` per goal room with the route's routing
  agent record (its `+0x28` = the route options O). `LotPortalSearch 0x63EC40` hands that record to `PortalEdgeCost
  0x634500` (search `+0x40`), which runs `LotPlan_PortalPointCheck 0x6338A0` on each lane end of a traverse edge; a failure
  costs `1e6`, the search returns -1, and the goal is rejected with `+0x30 = 1`: 18 when it is the first rejected goal.
- `0x6338A0` builds a query (flags `+0x50 = 0x10000`, agent `+0x40`) and asks the cell's A* node (`0x6320D0 ->
  AStarNode_Get 0x664B10`, the routing world's node table Q) for its class (`QuadCell_Class 0x66B600`): pass = class 0, 1
  or 13. The class is computed by `0x66B090 -> 0x6681E0`, which **does** skip a footprint whose owner is in O+0x38 (the
  ignore list: `RoutingAgent_GetOptions 0x8294E0`, contains `0x81C970`), the agent's own footprint, and footprints that do
  not apply to the agent's AGS.
- But `0x66B600` keeps the answer in the node (`+0x20`) keyed only by the query flags (`+0x1C >> 8`): the next query with
  flags `0x10000` gets the stored class without reading the footprints again. Only class 1 and the agent's own footprint
  clear the key. The ignore list is not part of the key.
- The node table is cleared only by `AStarSearch_Reset 0x61E320`: at the entry and every exit of the planner `0x65E0D0`
  (`0x625400` / `0x625420`, inside `Route_PlanLocked`), at a room's first use (`0x63D2F0`) and at lot rebuilds. A plan that
  fails in the goal step never reaches the planner.
- So: EA's failed plan (or the engine's after-grace replan) stores "covered" in the lane-end node; the replan with the
  fridge ignored, run at once with no search in between, reads "covered" again; every further replan too. Sims on a lane
  end are not affected (a Sim footprint is class 1, which is never stored).

**Fix** (inside `tendclip` / `tendcliphh`, default off; no native change). In the engine (`CcPlan`,
`ClipEngine.cs`), before each replan with one more object ignored, when the last plan failed in the goal step
(`TendClipCore.GoalStepFailure`: 10-15 or 18), `CcFlushGoalCache` plans one probe route of the Sim to a 0.5 m ring round
where he stands, in his own room and lot (`PlanToPointRadius`), and drops it, as `Sim.IsPointInLotSafelyRoutable` plans
and drops routes. Its goals are in his room, so the goal step passes and the planner runs, which clears the node table; the
replan then reads the lane end with the fridge ignored. The probe never walks; the lock rules of §2a still decide first,
and a locked door costs `1e6` through `Portal_IsLocked` whatever the cache holds. The kept line now says
`(<result>, N ignored, P probe plan(s))`. Self-check: `tools/selftest/tendskip` (`GoalStepFailure`).

- Not covered: a Sim boxed in so that the probe's own goals are all rejected (no search, no clear): the replan stays as
  before. A native fix (key the class by the ignore list, or skip the stored class when O+0x38 is not empty) would cover
  that too; not built.
- Siblings reviewed: `petrelax` rule 2b replans after a plan that named a lying pet's jig as blocker, which is a search
  result (16), so the scratch was cleared; not affected. `RhEntry627.AltSlot` plans a new route with the entry slots'
  footprints ignored after the entry plan failed; if that failure was an 18 at the rabbit hole's lane end it reads the
  same stale class (lead, not changed).

## 3. Pre-mortem

- The clip walk goes through an object the player placed on purpose to fence a plant off: possible by design (a fence of
  objects, not a wall, door or lock); walls, doors, locks and Sims always block, and the walk ends on EA's tending ring.
- The probe plan (§2b) runs after every goal-step failure in the engine: at most 3 per case (one per ignored object), each a
  short ring plan in the Sim's own room, never walked. A Sim boxed in so that the probe's goals are rejected gets no clear
  (no search): kept as before, no harm.
- A lock read as a lane end: the lock rules (door rule, `LockedDoorsDuringPlan`, privacy) run first; a locked door costs
  `1e6` in the search whatever the cache holds, so a missed lock still fails the replan (kept).
- Grace on every failed plant route of a Tend Garden run: one 2-3 s wait per plant chore that fails; with `tendskip` on, the
  run stops planning to that plant after the first final failure.
- One forced repro only (`clipr1210a`, one closet layout, the selected Sim): NPC scope (`tendclip` without hh), the grace
  path and the reachuse hand-off are not shown in game yet.
- `tendskip` is in this change because `tendclip` shares its swap; it is not run in game and stays off.

## 4. Static review

Diff reviewed against §1-§2b: the swap is installed only from `ApplyTuned` when `kTendSkip` or `kTendClip` is on at load;
every `ShortcutOn` read is gated by its base switch (`tendcliphh` only with `tendclip`, `tendskiphh` only with `tendskip`);
household and selected Sims go through `IsPlayerSim` / `HhSharedCore.Scope` (exempt unless hh); `ResetException` is
rethrown in every catch; ignores are removed on every path out of `CcPlan` (kept, error) and after the walk; the grace
loop is capped (2000 x 10 ms) and ends on an exit reason or a destroyed Sim; the memo is bounded (4 per Sim, 256 Sims); the
blocker loop ends at `kMaxIgnored` (3). The clip engine (`ClipEngine.cs`) is the code that ran in `clipr1210a`, moved out
of the shared file of the branch it came from with no logic change (its other user is not in this change).

## 6. Put Away Leftovers tries one unreachable fridge three times (`fridgeskip`, `fridgeskiphh`)

**Root (EA)** [verified, decompiled]: `ServingContainer.PutAwayLeftovers.Run` tries up to 3 times; each try sets its field
`FridgeUsed` to `GlobalFunctions.GetClosestObject<Fridge>(Actor, ..., objectsToIgnore: null, ...)` and calls
`Fridge.RouteToOpen` (line, plan to the routing slot, walk). The closest fridge is the same each time, so an unreachable
nearest fridge is planned 3 times and a reachable second fridge is never tried; the plate goes on a counter or the floor.
`GetClosestObject` takes an ignore list; EA passes none. The retry itself is meant for `ObjectStateChanged` (EA clears that
reason and goes on).

**Fix** (`FridgeSkip.cs`, memo `TendSkipCore`): `Fridge.RouteToOpen` swapped; only calls from a Put Away Leftovers change.
A failed `RouteToOpen` that is not an `ObjectStateChanged` retry remembers the fridge for that interaction. The next try
that comes to a remembered fridge takes the closest fridge with the remembered ones as EA's ignore list (same lot test as
EA's loop): the Sim leaves the failed fridge's line, `FridgeUsed` is set to the other fridge (the rest of `Run` and
`Cleanup` use it) and the route goes there. With no other fridge the try fails at once (no plan, no walk). Not a redirect
of an order: the order's target is the plate; the fridge is EA's own "closest" pick, now with the failed ones ignored.
- Scope: `fridgeskip` = NPCs, `fridgeskiphh` = household and selected Sims, only with `fridgeskip`. Off = "would".
  Installed only when `kFridgeSkip` is on at load. Counters 8640-8645. Check `FridgeSkipCheck run|result`.
- Repro `fridgeskip-check`: the tendskip room with fridge f inside (no door), fridge g outside and farther; a group meal
  in the open, the player's Put Away. Off: f tried 3 times, the platter stays; on: g used.
- Siblings: `TeppanyakiGrill` / `WoodFireOven.FindAndGetIngredients` call `RouteToOpen` once on the closest fridge, no
  retry: not this shape.


## 10. Lead 1: sarcophagus on a raised Platform: evidence for `blockedusehh`, no EA bug found

[verified, log + decompiled] `Sarcophagus.Sleep` routes with `RouteToSlotAndCheckInUse` (slot `RoutingSlot_0`, `DoRoute`):
the `blockeduse` path. The NPC Morgana got there through `blockeduse` (`clip 2.2 m to slot ..., walked up first`); the
household Sims failed because `blockedusehh` is off in that session. The second goal of each attempt (the Platform's
origin) is not a retry: it is EA's route-fail walk (`SimRoutingComponent.GetRouteFailPath` re-plans the same `Route` to
1-3 m of the blocker, then to the blocker's location). The strand line shows the slot on level -1 room 13, which the
Sim's room graph does not reach (`rooms connected to 0: 0 8 9`); the Platform is an `IPortalConnectionObject` whose
lanes are registered natively (`Route.AddPlatformPortals`, `LaneInfoFlags.NoLanesAvailableFailsRoute`): no script-side
fault to fix; a native portal check would need a game run. So this is field evidence for `blockedusehh` (clip after the
walk-up, not at a portal).

## 11. Lead 3: the Dance order was not lost; our gohere log blamed later walks on it (fixed)

[verified, log 1209c lines 5311-5878] cmd 125 (Dance on DanceFloor3x3): plan 1 succeeded (32.8 m), one replan during the
walk failed (`blocker None`), the next replan succeeded, and the last route ended `0.0 m from goal`. The Sim reached the
dance spot. The "ends 376 m away, 400 s later" lines are later routes (going home) that our gohere tracker reported as
cmd 125's end: `RflCmdEnd` listens to every route end of the Sim and only checked that a command record existed.
`COVERS GOAL` names the dance floor whose own spot the goal is: expected.

Fix (`RouteFailLog.cs`, diagnostics only): a route end while the Sim runs another interaction than the command's drops
the command record and prints nothing.

## 12. Lead 5: socials toward a Sim in a tub: one failed plan, then EA's route-fail walk; evidence for `socialreachhh`

[verified, log lines 4700-4722 + decompiled] The four "attempts" of cmd 112 are one route object: attempt 1 is the
social's plan (`SocialInteraction.SocialRouteA`: two radial rings round the target's position, valid room = the target's
room); attempts 2-4 are `GetRouteFailPath` re-planning the same route near each blocker (CornerBathtub, then BubbleBath,
then the hot tub, which succeeds) for the balloon walk, so the plan counts in our gohere lines include EA's balloon walk.
The plan near the corner tub itself found 0 candidate spots (`candidates 0/0/0`, 14 objects within 2 m): there is no free
standing spot beside the tub in that room, so a "plan to a spot beside the tub" has nothing to plan to. EA allows talking
to a bathing Sim (`Bathtub.TakeBath` is `IGroupTalk`); privacy is not the cause (no `privacyroom` line during the plan,
and the strand says the portals into the room were open). No EA bug; `socialreach` / `socialreachhh` (docs/686 §17: talk
from within 3 m, else walk to the nearest place within 2 m) is the existing answer for household Sims.

Lead (diagnostics): mark gohere plans made by EA's route-fail walk (`DoRouteFail` cleared on the same route) so they are
not counted as the order's attempts.

## 7. Autonomous raking goes back to the same unreachable leaf tile (`rakeskip`, `rakeskiphh`)

**Root (EA)** [verified, decompiled]: `LeafPile.AutonomousRake.Run` pushes a `Rake` on `Rake.GetClosestLeafPuddle` from the
Sim's tile (nearest leaf tile in its room and level). `Rake.Run` places its jig there and routes; a failed placement or
route ends the rake, as does a failed step to the next tile. The next autonomous pick starts from the same spot and takes
the same tile again. Leaf tiles are not objects, so `objfailmemo` does not see them.

**Fix** (`RakeSkip.cs`, memo `TendSkipCore` with scope = the sim hour, key = lot + tile + level): `Rake.Run` swapped to
remember the tile it last aimed at when it ends on a failed placement or route (`RouteFailed` or no exit reason; a cancel
is not remembered; no tile left = a normal end). `AutonomousRake.Run` swapped: when EA's nearest tile is remembered, the
nearest tile that is not (same room and level) is pushed instead, or the run ends as EA's does with no tile. A rake the
player clicks keeps its tile.
- Scope: `rakeskip` = NPCs, `rakeskiphh` = household and selected Sims, only with `rakeskip`. Off = "would". Installed
  only when `kRakeSkip` is on at load. Counters 8646-8651. Check `RakeSkipCheck run|result`.
- No forced repro (fix-repro-check EXEMPT): it needs Seasons autumn leaf tiles; no agent step makes them yet.
- Counters in normal play (2026-12-21): the counter dump names `rakeskip_would` / `_fixed` / `_errors`, and
  `RakeSkipCheck result` logs `rakeskip result (switch on|off): would 8648=n, fixed 8646=n, errors 8651=n, ...`.

## 8. Other multi-step loops reviewed for "same failed target again" (no new fix)

[verified, decompiled] None re-routes to a target that already failed within one run:
- `BarAdvanced` practice bartending (`PracticeAsBartender` loop, `while (!Actor.HasExitReason())`): a failed
  `RouteToSlot` or `RouteToBarAsBartender` adds `RouteFailed`, which ends the loop.
- `BoxStall`: the slot loop removes the failed slot and returns (BoxStall.cs:767); the wander step (:2098) tries up to 3
  random points but routes only once and returns its result.
- Casino tables (`PokerTable`, `BlackjackTable`, `RouletteTable`): one `RouteToObjectRadius` per watch/join, route-fail
  balloon and return on failure.
- `SaunaClassic`: one `RouteToSlotList` / `RouteToUnusedPart` per run, failure returns.

Posture-cast leads from `post/npcloopexit-1209` (`TV.WatchTV.SetupStateMachine` TV.cs:487, `PlayVideoGameSystemOnTV.Run`
TV.cs:1625, `MovieScreen` :767, `WatchAndReactFromSeat.Run` :36), checked for a reachable non-`SittingPosture` seat:
`WatchAndReactFromSeat` is pushed only for Sims already in a `SittingPosture` (`WeddingCeremony`) or onto a `ChairDining`
(`WeddingArch.PushAudienceToSitInFacingSeats`), so its cast holds. For the three TV / movie screen sites the sitting branch
runs from the Sim's current posture with no route; `PoolBarPosture` and `InBalloonPosture` answer 1 for `Sitting` and are
not a `SittingPosture`, so the cast would be null if those interactions can start from such a posture. That depends on the
interactions' ITUN posture preconditions, which are not in the decompiled C# and not extracted here: not confirmed, left as
leads (no change to `posturecastguard`).

## 9. More chores a short clip fixes (`choreclip`, `chorecliphh`)

**Wish**: more chores like the boxed-in plant (§2) and raking that a short clip after the grace would fix.

**Sweep** [verified, decompiled; route kind = what the chore's route asks the planner for]. Rules from §2 apply to every
"clip" row: the shared grace first, at most 3 ignored objects, never Sims, walls, doors / stairs / portals, cribs or a
locked door; the walk must end where the chore is done; the player's target never changes.

| Chore | Route (EA) | Kind | Covered by | Why |
|---|---|---|---|---|
| Tend / water / weed / harvest a plant | `Plant.DoPlantRoute`, ring from 0.7 m | ring | `tendclip` (§2) | already built |
| Rake leaves (player or autonomous) | `LeafPile.Rake.Run`: jig placed on the tile (`FindGoodLocationNearby`, Routable), `RouteToSlot` of the jig | slot of its own jig | `blockeduse` when on; else **`choreclip` (rake)**, then `rakeskip` | clip first, the tile is remembered only when the clip fails too |
| Mop a puddle / burnt tile | `Terrain.Mopping.RouteToPuddle`: ring from 1 m, room, one level; again without the footprint test | ring | `reachuse` (walk up, no clip); **`choreclip` (floor)** | room closed by an object, or a replan on the way |
| Clean up trash / ash pile, newspaper, dishes on the floor, homework | `CarrySystem.PickUp` / `RouteToObjectRadius(CarryRouteToObjectRadius)` | ring | `reachuse` (walk up); **`choreclip` (small)** | as mop |
| Put a toy away (`ToyBoxToy.PutAway`) | `CarrySystem.PickUp` | ring | **`choreclip` (small)** | not one of reachuse's kinds |
| Fire pit chores (light, roast, warm, put out, add wood) | `FirePit.RouteToFireplace`: ring at exactly 1.1 m, footprint test off | bounded ring | **`choreclip` (firepit)** | a pit ringed by seats / decor at 1.1 m has no free place |
| Empty trash can (indoor / outside), mailbox (get mail, bills), toy box, telescope, litter box, pet bowl and feeding station, grill, easel (`RouteToEasel`), chess table, snowman, jump in leaf pile | `RouteToSlot*` | routing slot | `blockeduse` / `blockedusehh` | slot route |
| Clean tub / shower / toilet / sink, unclog, repair (21 classes `RouteToSlotAndCheckInUse`, the rest own `RouteToX` slot helpers) | routing slot | slot | `blockeduse`, `reachuse` chore kind | slot route |
| Repair by alien / servo bot | `RouteToObjectRadialRangeAndCheckInUse` 1-3 m | ring | none | not fit: not a human Sim (servo bot) or a rare NPC visit; 1-3 m ring rarely all blocked |
| Put out a fire | `Fire.PlanRouteToExtinguish`, 0.5-2.5 m then 0-2.5 m | ring | `reachuse` (from 4 m) | not fit: reach from 4 m already; no clip toward a fire |
| Collect rocks / gems / metals, catch bugs, seeds, fish | `RouteToObjectRadialRange` / `RouteToObjectRadius` / `PlanToPointRadialRange` | ring | none | not fit: spawned mostly on the world lot (choreclip and tendclip never act there) and placed by `FindGoodLocation` in the open |
| Watch / view (chess, easel, telescope crowd) | `RouteToObjectRadius` | ring | `viewlenient` | look from where the Sim stands |
| Shovel snow, wash windows, wash a car | none | - | - | no such interaction in the game |
| Knock on the front door | the door's slot | portal | none | never: doors are never ignored or bypassed |
| Outdoor chess / play sets | seats, `RouteToSlot*` | slot | `blockeduse` | slot route |

**Why rings fail at all** [verified, ru-r2, docs/686 §12.7]: EA's chore rings have no outer bound in the target's room, so a
target ringed by furniture in an open room is done from any free place of the room. They fail when no place of the room
can be reached: a closet or bathroom whose way in is closed by an object, a passage closed on the way (the storm logs'
replans: MopPuddle 1,091 of 1,525 near failures), and bounded routes (the fire pit's 1.1 m, the rake's jig).

**Fix** (`ChoreClip.cs`, default off): a step of the DoRoute chain (BlockedUse.cs) after reachuse. A failed plan (first plan
or a replan that ended the walk with no exit reason) of a human Sim whose running interaction is one of the kinds above and
whose route goes to that interaction's target (the rake: to its own jig's slot) gets §2's engine, now shared
(`CcPlan`: `tendclip` uses the same code): the grace, the same plan again, then the plan with only the blocking objects
ignored (the planner's named blocker, else the object within 2.5 m of the place nearest the Sim-place line). The walk is
taken only when it ends within 1.6 m of the target (rake: 0.5 m of its jig's slot), on its level, on no Sim, in no crib.
Otherwise the chain goes on unchanged (viewlenient, socialreach, unstuck, the game's route-fail walk), and the same Sim and
place are not tried again for 30 sim minutes (no grace on every replan). Plants stay tendclip's, fires reachuse's, routing
slots blockeduse's. With `rakeskip` on, a rake clips first and remembers its tile only when the clip did not reach it.
Scope: `choreclip` = Sims the player does not control; `chorecliphh` = household and selected Sims, only with `choreclip`.
Humans only, never on the world lot. The step does nothing unless `kChoreClip` is on at load; off at runtime = compare
mode (counts "would"). Counters 8660-8672 (`kCounterSlots` 8680), `Fixes.ChoreClipCheck`.

**Repros** (`tools/harness/repros.json`, UNVERIFIED): `choreclip-trash-check` and `choreclip-puddle-check`: a closet
1 x 3 (build_layout), a floor lamp on the tile inside its door, a trash pile / puddle on the far tile; off arm `would >= 1`
and the chore stays, on arm `clip >= 1` (small / floor) and the target gone. A lamp that leaves a gap makes the off arm VOID.
No agent step makes leaf tiles or a fire pit ring yet: the rake and fire pit kinds rest on the selftest
(`tools/selftest/tendskip`) and `ChoreClipCheck run`.

**Proof (2026-12-21):** queue `tools/harness/queues/force-pr1030-1221.json` runs both repros with the
`--on kChoreClip,kChoreClipHh` package. Each arm now gates itself: the switch read-back, `ChoreClipCheck result` (it logs
`choreclip result (switch on|off): would 8664=n, fixed 8662=n, errors 8667=n, ...`) and the target count. Off needs
would >= 1 and the target kept; on needs fixed (clip walks) >= 1, errors 0 and the target gone. Counter dump:
`choreclip_would` / `_fixed` / `_errors`. Built from code, not yet run in game.

Built from code, not yet run in game.

### 9a. Rerun in the 1 x 3 closet: the probe works, the search still finds no way in (2026-12-10, clipr1210c)

**Evidence (a1e1f4710):** tendclip (clipr1210a, 1 x 2 closet): `clip=1`, the plant tended. choreclip (1 x 3 closet), both on
arms `kept, no plan with the blockers ignored (FailedBecauseNoPathToDestination, 1 ignored, 1 probe plan(s))`. In the native
log the probe plan succeeded and the replan of EA's route with the fridge ignored then passed the goal step (trash 18 -> 16,
mop 10 -> 16, 4 door asks, none locked) and failed in the search with `blocker Wall` at 1194.3,49.1,1195.6 (trash) and
1466.3,85.9,1228.2 (mop): just outside the closet's side wall, abreast of the target. The search's nearest approach to the
goal was along the outside of the closet; it never got through the door.

**Checked, not the cause** [verified, decompiled]: the ignore list is on the route EA plans: `Terrain.Mopping.RouteToPuddle`
and `RoutingComponent.RouteToObjectRadialRange` (through `SimRoutingComponent.RouteToObjectRadiusAndCheckInUse`, the trash
pickup's 1 m ring) build one `Route` and pass that same object to `DoRoute`, which is the chain's `r`; neither builds a second
route. Each restricts goals to the target's room (`SetValidRooms` / the room argument), as `Plant.DoPlantRoute` does for the
working tendclip, so the room rule is the same. The ignored object is never the door (portals are excluded) nor a slot (the
object id); the line did not name it, so it is inferred to be the fridge (the only ignorable object within 1.5 m of the door
and the one whose removal turned the goal step's answer into a search).

**Open** [inferred]: in all three kept cases (also clipr1210a's 1 x 2 trash) the Sim started behind the closet (go_here to the
mailbox), while tendclip's clip started in front of the door. Either the way round the 1 x 3 closet to its door is shut by
something other than the fridge, or the search does not pass the ignored footprint on that approach. Not fixed blind:

- the kept and clip lines now name each ignored object (class, id, position) and the last plan's blocker kind and position;
- both repros get a front arm: the second Sim (own cooling key) is walked to 2 m in front of the door beside the fridge,
  gated by a plan to 1.3 m out that must succeed (hollow otherwise), then the same chore. Agent: `go_here` takes `near`
  points (`PlaceNear`), `add_puddle`'s order takes `sim`.

If the front arm clips and the back arm does not, the approach is the cause; if both keep with the fridge named, EA's
search does not honour the ignore list past the door on that path and choreclip cannot be fixed narrowly.
