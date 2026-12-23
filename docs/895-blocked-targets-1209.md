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

