# 904. F1 reach answer, step 1: who asks for unreachable targets and who fails (2026-12-04)

Brief B3 of docs/901 §6 (family F1, docs/901 §5). Question: which EA callers plan routes to targets a Sim cannot reach, and
can one shared key (Sim rights and species, target room, door generation) predict those failures well enough to skip the
doomed plans? Gate for step 2 (a fix switch): above 80 % of the failures predicted, 0 wrong predictions for household Sims.

Proof status: census v1 (s1331, §4): prediction 12 %, 8 household-wrong, gate failed. Census v2 (§6: no target-room
fallback, radial destinations, lot destinations left unknown, the route's own interaction) in three runs: household
252 of 280 locked fails predicted (90 %), **0 wrong** in 2,000+ answered household plans: **the household gate passes**;
NPC coverage stays low (10 of 28 in the storm). Step 2 built (§7): `reachskip` / `reachskiphh`, default off; one off/on
pair in game (s1382): 155 plans skipped, 0 wrong, 0 errors. §8: the faster retry is explained and fixed: a skipped plan
handed EA no locked doors, so EA's walk to the door was skipped. Fixed (1204f): s1385 measured 3.36 attempts per doomed
pair against EA's 3.74, and balloon lines per minute about equal (+3 %). One pair: not yet proven.

## 1. Who fails: the lead queue (docs/901 §4.1, `lead-queue.ts --family door-privacy|facility|lot-entry`)

1,154 logs (731 fixes-on, 182 default, 241 player). Top open keys, events on / default / player:

| family | key (caller, target) | events | runs | shape |
|---|---|---|---|---|
| door-privacy | ServingContainer_CleanUp Plate, DestinationPortalLocked | 759 / 224 / 168 | 161 / 35 / 39 | route goes to a sink / dishwasher, not the plate |
| door-privacy | SocialInteractionA Sim, DestinationPortalLocked | 634 / 107 / 150 | 81 / 17 / 15 | target Sim in a locked or private room |
| door-privacy | ServingContainer_CleanUp Bowl | 149 / 51 / 33 | 72 / 21 / 15 | as Plate |
| door-privacy | TakeShower ShowerLoft | 128 / 31 / 3 | 54 / 14 / 2 | privacy lock (another Sim showers) |
| door-privacy | SocialInteractionB Sim | 100 / 14 / 15 | 38 / 11 / 8 | as A |
| door-privacy | Clean ToiletExpensive (routefail) | 95 / 21 / 11 | 47 / 5 / 4 | privacy lock |
| door-privacy | Check SinkPedestalLounge (routefail) | 76 / 19 / 9 | 39 / 4 / 4 | privacy lock |
| door-privacy | TakeBath, ComeAndSee, PillowFight, PlayCatch, BedSleep (3 beds), Scare, Watch KeyBoard, ParticipateInBirthdayCelebration, EatHeldFood, PlayComputerGames, WorkOut (3 stereos), GrabAServing, Vomit, GoHome, PlayTag, TakeCellPhonePhoto | 7-116 each | | |
| facility | Clean ToiletExpensive NoPathToDestination / NoDestinationSpecified / result 18 | 76 + 140 + 71 | | |
| facility | UseDishwasher NoDestinationSpecified / result 10 | 301 + 263 | | no destination: not a reach question |
| facility | Sit SwingSet NoPath, Sleep Altar NoPath, Vomit AllInOneBathroom result 16 | 13-119 | | |
| lot-entry | GoToLotForTrickOrTreating result 16 / 10, EmergencyExit VelvetRopes result 16 / 10 | 38, 17, 9, 5 | | lot / rope entry |

The rest of `facility` and `lot-entry` are held interactions, sync waits and "blocked by" seat or Sim keys (F3 / F5),
not reach.

## 2. Why: what EA tests before the route (decompiled with ilspycmd, grep over the class files)

EA has one reach test for autonomy: `Autonomy.CheckAvailabilityOnLot` asks `Sim.IsAllowedInRoom(lot, iop.Target.RoomId)`,
a per-Sim flood (`Sim.RecalculateAllowedRooms`) through portals whose `IsAllowedThrough(from, to, sim)` is `None`, skipping
`Lot.IsRoomRestricted` rooms, cached per lot by `Lot.GetObjectCacheVersion<IPortalConnectionObject>()`. Interactions with
`IIgnoreIsAllowedInRoomCheck` or the tuning flag `AllowEvenIfNotAllowedInRoomAutonomous` skip it;
`IUseTargetForAutonomousIsAllowedInRoomCheck` (SocialInteractionB) asks the reverse (may the target Sim enter the actor's
room). None of the 23 classes below tests reach itself (no `IsAllowedInRoom` in their own files except Sim.cs's socials).

| caller | route call (from the class file) | what EA tests | class |
|---|---|---|---|
| ServingContainer_CleanUp | RouteToSink / RouteToDishwasher / RouteToSlot | plate's room only; the sink or dishwasher room never | no reach test (route destination is not the target) |
| EatHeldFood, GrabAServing | RouteToSurfaceSlot / RouteToObjectRadius to a table | held object's room = the Sim's own | no reach test (destination is not the target) |
| SocialInteractionA, PillowFight, Scare, PlayCatch, PlayTag, TakeCellPhonePhoto, ComeAndSee, ParticipateInBirthdayCelebration | radial range around the target Sim (PlanToPointRadialRange / RouteToDynamicObjectRadius) | target Sim's room at pick time (B: the reverse direction) | test ignores locks (target moves into a private room after the pick; B checks the other direction) |
| TakeShower, TakeBath, BedSleep, UseToilet, Clean toilet, Check sink, Vomit | RouteToSlotAndCheckInUse / RouteToSlotListAndCheckInUse | target room via IsAllowedInRoom, which knows door locks but not the planner's privacy lock (PrivacySituation.OnPortalPathPlan, priority dependent) | test ignores locks (privacy race) |
| WorkOut, PlayComputerGames, Watch KeyBoard | RouteToAthleticObject / RouteToSlot | target room | test ignores locks (privacy, lock changed after pick) |
| GoHome (AgeUpNpcSituation), GoToLotForTrickOrTreating, RingDoorbell | RouteToLot / RouteToFrontDoor | none at lot level | no reach test |
| pets on upper floors (docs/694) | GoToLot / VisitCommunityLot | none: stairs refuse puppies, kittens, horses, wild animals (`StaircaseSpiral.IsAllowedThrough`) | test ignores species |
| every caller above | | autonomyfailcooldown never counts a locked plan; NoPathMemo is NPC water / boat only | retries with no memo |

The planner's own lock oracle is `Lot.OnPortalPathPlan(sim, portalObject, from, to, false)`: it runs `Sim.OnPortalPathPlan`
(door, firefighter pole, box stall, horse jump, elevator doors, diving board, tomb mummy, proprietor) and every
`PrivacySituation` with the Sim's current interaction. `CommonDoor.IsAllowedThrough` reads: hidden rooms, service type,
stray not greeted, one-way room, horse vs barn door, fire on lot, `IgnoreDoorLocks`, lock type (Anybody, Nobody,
SelectedActor = this Sim, SelectedHousehold, VIP room, gender doors).

## 3. One shared key

Today five switches each keep their own memo of "this Sim cannot get there":

| switch | key | invalidation | scope |
|---|---|---|---|
| `reachcache` / `reachcachehh` (docs/688) | per Sim flood: lot, start room, interaction; destination rooms of the route | lot portal cache version, 5 s; pair memo 1 sim-hour | NPC / household |
| `NoPathMemo` / `npmhousehold` (docs/643, native, combo only) | follower, agent class, route options, destination set, start within 1 m | static world version (lot routing, LotGraph, water), footprints | NPC water / boat; hh variant |
| `autonomyfailcooldown` (docs 1360-1375) | Sim, interaction definition, target object | a success, window / length in sim-minutes | autonomous only; never locked plans |
| `petlock` / `petlockhh` (docs/694) | pet; lot, level, room, age; lot portal cache version | pet moves, ages, portals change, 24 h | NPC / household pets |

The shared key (one answer, many askers):

    reach(lot, door generation, rights, start room) -> set of rooms reached
    predicted fail = every target room (route destination rooms, else the interaction target's room) is indoors, placed
                     and not in that set

- **door generation** = `Lot.GetObjectCacheVersion<IPortalConnectionObject>()`: EA bumps it on every lock change
  (`CommonDoor.SetLockTypeAndOwner`), privacy start / end and build / buy refresh. The native `doorgen` / DoorMemoX
  generation (docs/585) mirrors it for the route worker.
- **rights** = what `IsAllowedThrough` and `OnPortalPathPlan` read of the Sim: Sim id when the lot has a SelectedActor or
  VIP door, else (household, age, species, gender, service type, stray greeted, IgnoreDoorLocks) plus the privacy level of
  the current interaction. A per-Sim entry is always correct; sharing between Sims of one rights class is an optimisation.
- **species** is part of rights: stairs and doors refuse toddlers, horses, wild animals, puppies and kittens through
  `IsAllowedThrough`, which the shared flood asks for every portal (reachcache asked doors only).
- **target room**: the destination rooms when the route has point or slot destinations, else the target's room.

What folds into it: reachcache's flood becomes the key's flood (plus `IsAllowedThrough` on every portal); petlock's
"spot" row becomes a key entry (pet's room, age class, door generation) with a lot-level target; autonomyfailcooldown and
reachcache's autonomy pair memo ask the key before scoring instead of after two failures; NoPathMemo stays separate (it
memoises whole no-path plans on the static world version, a different failure).

## 4. Census (`reachcensus`, ReachCensus.cs, read-only)

What it does: for every `Route.Plan` / `Replan` of a Sim on the sim thread (the RouteBackoff.cs hooks, through
ReachCache.cs `RcBefore` / `RcAfter`), ask the §3 key before the plan and compare with EA's result after it, per caller
(`RflIa`: interaction and target type) and scope. Target rooms: the route's point / slot destination rooms; when those are
unknown, the interaction target's room ("target room" fallback). Flood: every portal object through
`Lot.OnPortalPathPlan` plus `IsAllowedThrough` (DoorRestriction bit). Nothing is changed; counters 97910-97929;
`reflect_call Ts3Fixes.Fixes.ReachCensusCheck result` prints the caller table.

### 4.1 Run [measured]

s1331: Bridgeport, route storm seed 156 (40 pushes every 30 s), 12 min live, current upstream asi (ci-47036744316) at its
shipped ini, ts3fixes at upstream defaults + `reachcensus`, table read after 10.5 min. Bin pair restored, 0 census errors.
(s1330, the first try, died 70 s into live mode in `Sims3SettingsSetter.asi+0x4E313`, a third-party crash already in 56
earlier run logs from 2026-11-11 on, before this code existed; void, rerun once.)

| | count |
|---|---:|
| plans seen | 8,065 |
| key answered (not unknown) | 4,129 (749 of them from the target-room fallback) |
| failed plans | 340 |
| of them DestinationPortalLocked | 25 |
| predicted | 12 |
| right (predicted, failed) | 4 (3 DestinationPortalLocked) |
| **WRONG (predicted, plan succeeded)** | **8, all household** |
| EA locked fails not predicted | 22 (15 key unknown, 7 key said reachable) |
| floods / cache hits | 3,466 / 663 |

Per caller (fails > 0, the F1-relevant rows; full table in the run's census file):

| scope, caller | plans | key answers (target room) | predicted | fails / locked / no path | right (locked) | WRONG | missed locked: unknown / reach |
|---|---:|---:|---:|---|---|---:|---|
| npc GoToLot target Lot | 210 | 25 (0) | 0 | 24 / 15 / 0 | 0 | 0 | 15 / 0 |
| hh UseToilet ToiletExpensive | 113 | 113 (20) | 8 | 15 / 0 / 2 | 0 | **8** | 0 / 0 |
| hh none (Replan with no current interaction) | 190 | 147 (0) | 0 | 12 / 7 / 4 | 0 | 0 | 0 / 7 |
| hh ServingContainer_CleanUp Plate | 101 | 101 (1) | 3 | 4 / 3 / 1 | 3 (3) | 0 | 0 / 0 |
| hh SocialInteractionB Sim | 40 | 40 (17) | 0 | 7 / 0 / 7 | 0 | 0 | 0 / 0 |
| npc LookOutWindow | 2 | 1 (0) | 1 | 1 / 0 / 0 | 1 (0) | 0 | 0 / 0 |
| npc VisitLot / GoHere / VisitCommunityLot / GoToVirtualHome | 1,141 | 209 (0) | 0 | 141 / 0 / 0 | 0 | 0 | 0 / 0 |
| npc ViewObjects Wildflower, DisposeOutside, others | | | 0 | 58 + 2 no path | 0 | 0 | |

### 4.2 Reading

- **Prediction 12 % (3 of 25 locked fails), 8 wrong household predictions: the gate (> 80 %, 0 household wrong) fails.**
- All 8 WRONG are the target-room fallback on `UseToilet`: the bathroom is privacy-locked for the waiting Sim, but EA's
  `UberToilet` then routes to the **adjacent room** to wait (`RouteToAdjacentRoom`), a plan that succeeds. The target's
  room is not the route's goal; the fallback is wrong by design for every "wait outside" caller. Without the fallback the
  key made 4 predictions, all right (3 locked), 0 wrong: exact, but it sees almost nothing.
- The locked fails the key misses are of two shapes: NPC `GoToLot` to a lot (lot destination, no room: 15) and household
  `Replan`s with no current interaction (7): the privacy answer of `OnPortalPathPlan` depends on the interaction, and a
  replan between interactions is asked with none, so the key says "reachable" while the planner (which still carries the
  route's own context) says locked.
- In this storm the F1 volume is small: 25 locked fails in 8,065 plans (0.3 %); NPC fails are lot / terrain trips with no
  lock at all (VisitLot, GoHere, ViewObjects Wildflower no path), which a reach key does not touch. This matches docs/688
  (NPC locked waste negligible, household locked about 54 / h).

## 5. Decision and build plan for step 2 (written after s1331; done in §6-§7)

Step 2 (a fix switch + `hh` variant that skips doomed plans) is **not built**: prediction is far below 80 % and the
target-room fallback made household-wrong predictions. What a later step needs before the gate can pass:

1. Drop the target-room fallback. Use only route destinations, and add the two shapes that miss: radial destinations
   (`RadialRangeDestination` around a Sim: the centre's room) and lot destinations (`GoToLot`, `VisitCommunityLot`: the
   lot's front-door room, as petlock's spot rows do). About 1 h, one census run.
2. Ask the key with the route's interaction, not `sim.CurrentInteraction`, for replans between interactions (the route
   handle's owning interaction from the plan hooks), or leave such replans unknown. About 30 min.
3. A natural-play household run (docs/688's forced `reachcache-locked-bath` lot) as the second census: the storm has too
   few household locked fails (25 in 12 min) to reach the gate either way.
4. Only then fold reachcache's flood into the key (§3) and point petlock and autonomyfailcooldown at it.

Player orders are never filtered (the census counts them apart: 3 orders among the predicted, all CleanUp, all right);
a player-set door lock is read, never bypassed.

## 6. Census v2 (2026-12-04): the §5 plan, measured

Changes in `ReachCensus.cs` (still read-only):

- **No target-room fallback.** Only the route's own destinations count.
- **Radial destinations**: the centre and 8 directions at the mid and max radius. A disc that reaches into another room
  counts that room too, so a "wait outside the door" radial is never refused. A radial with no max radius (or over 30 m)
  is unknown.
- **Lot destinations stay unknown.** The first try (s1380) used the lot's inside point (`World.LotGetPtInside`): 37 of its
  41 lot answers were WRONG (household `GoHome` 4, NPC `GoToGarden` 33). The planner ends anywhere routable on the lot
  (yard, porch), so a lot has no room to test.
- **The route's interaction**: current, else the transition interaction (what EA's `PrivacySituation.OnPortalPathPlan`
  reads), else the one the same route handle was last planned with. With no live interaction the flood is not cached.
  In all three runs the route memo was never needed (0 answers): the "none" replans of s1331 are gone from the household
  rows. The likely cause was the flood cache, keyed on `CurrentInteraction` only, which reused an answer from another moment.
- A missed locked fail the key called reachable is asked again after the plan (one capped line).

### 6.1 Runs [measured]

All runs: current upstream asi (ci-47036744316) at its shipped ini, upstream defaults + `reachcensus`. Bin pair restored
after each run. No crash, 0 census errors.

- **s1380**: Sunset Valley, Bunch house, natural play with no storm (9 min, low Bladder / Hygiene), then the docs/688
  forced lock (the doors of the 4 toilet rooms locked to Nobody, 8 min). Lot destinations were still answered here; the
  rows below leave them out.
- **s1381**: the s1331 storm (Bridgeport, seed 156, 12 min), lot destinations unknown.
- **s1382 arm cen**: the s1380 setup again with the final build.

| run | plans | locked fails | of them household | household predicted (right) | household WRONG | all predicted right (locked) | all WRONG (without lot answers) |
|---|---:|---:|---:|---:|---:|---:|---:|
| s1380 | 6,909 | 166 | 129 | 124 (124) | 0 (4 lot answers, now unknown) | 128 | 0 (37 lot answers) |
| s1381 storm | 7,892 | 28 | 10 | 10 (10) | 0 | 72 (10) | 0 |
| s1382 cen | 7,036 | 183 | 141 | 118 (118) | 0 | 122 (122) | 0 |
| **sum** | 21,837 | 377 | 280 | **252 (90 %)** | **0** | 322 | 0 |

Per caller (fails > 0 or predictions; household first):

| scope, caller | locked fails (3 runs) | predicted = right | WRONG | missed: unknown / key said reachable |
|---|---:|---:|---:|---|
| hh ServingContainer_CleanUp (Plate, Bowl, BowlLarge, PlateChild, PlateServing) | 239 | 239 | 0 | 0 / 0 |
| hh WashDishes SinkCounterKitchen | 12 | 12 | 0 | 0 / 0 |
| hh TakeShower ShowerLoft / ShowerBasic | 4 | 1 | 0 | 0 / 3 |
| hh PlayCatchInteraction / PlayCatchSocialInteraction | 17 | 0 | 0 | 13 / 4 |
| hh CheckForMonsters, TakeBath, Play DollHouse, UseToilet, birthday | 8 | 0 | 0 | 6 / 2 |
| npc GoHome / GoToLot (lot destinations) | 79 | 0 | 0 | 79 / 0 |
| npc LayDownHere Sim | 8 | 8 | 0 | 0 / 0 |
| npc GoHere Terrain (storm) | 0 (63 other fails) | 62 (other fail types) | 0 | - |

- The household gate (above 80 %, 0 wrong) **passes**: 252 of 280 (90 %). Household WRONG is 0 in every run.
- NPC locked fails are lot trips (`GoHome`, `GoToLot` to a lot where every way in is locked). A room key cannot answer
  those, so NPC coverage stays low: 10 of 28 locked fails in the storm.
- `GoHere Terrain` (storm pushes): 62 predictions, every one a failed plan, but EA's fail type was not
  DestinationPortalLocked. A skip answers DestinationPortalLocked, so for NPCs the fail type would differ. That is one more
  reason `reachskip` (NPC) stays off until its own run.
- What a skip saves: EA's doomed plans took 34 ms each on average in s1382 cen (4,193 ms over 122 plans) and 29 ms in
  s1380.

## 7. Step 2: `reachskip` / `reachskiphh` (default off)

`ReachCensus.cs` `RskAct`, through the same `Route.Plan` / `Replan` hooks (`RouteBackoff.cs` → `ReachCache.cs`
`RcBefore`). No new swap. A plan the §6 key refuses is not run: the route gets EA's own `DestinationPortalLocked` result
at once (`FailFast`, as reachcache does). The interaction fails and the Sim picks something else, exactly as after EA's
failed plan. `DoRouteFail` is left alone, so the RouteFail balloon shows as in EA. Never skipped:

- a direct player order (priority UserDirected or higher);
- a route with no live interaction (a replan between interactions);
- a lot destination or any unknown answer.

Nothing opens a door: a player-set lock and privacy are read through EA's own callbacks and never changed. There are no
teleports. `reachskip` covers NPCs and `reachskiphh` covers household and selected Sims. Both are default off, and
`reachskip` is not proven (§6).

Counters 5700-5704: skipped / skipped household / refused but a player order (planned) / refused but no live interaction
(planned) / refused, scope off. Check: `ReachCensusCheck result` (with `reachcensus` on, skipped plans get their own
column). Repro: `reachskip-force` (queue `force-pr889-1221`).
Forced proof (2026-12-21): repro `reachskip-force`, queue `tools/harness/queues/force-pr889-1221.json`. The toilet-room doors
are locked, and a household Sim plans EA's own route to a toilet, once with the skip off and once with it on (SIMULATED:
`ReachCensusCheck force`; a Sim with nothing to do gets EA's autonomous toilet order for that one plan; nobody walks). Off logs
`reachskip result (switch off): would 5704=N`; on logs `fixed 5700=N (household 5701=N)` and `errors 97921=0`.
The earlier form waited for autonomy and gave no result in r24-sv01 (2026-12-24): the key refused no plan in 75 s.
This form is built from code and has not run in game yet.

### 7.1 Off / on [measured]

s1382: Sunset Valley, Bunch house. Each arm is a separate load: 9 min natural play, then 8 min with the toilet-room doors
locked to Nobody. Arm cen = `reachcensus`; arm skip = `reachcensus reachskip reachskiphh`.

| arm | plans | skipped (household) | refused but planned: orders / no live ia | EA locked fails (plans still run) | WRONG (plans still run) | errors | ts3native exception lines |
|---|---:|---:|---|---:|---:|---:|---:|
| cen (off) | 7,036 | - | - | 183 | 0 | 0 | 76 |
| skip (on) | 6,806 | 155 (152) | 19 / 3 | 67 | 0 | 0 | 76 (same as off) |

- The on arm skipped 155 doomed plans (84 + 33 + 30 of them ServingContainer_CleanUp Plate / Bowl / PlateChild). At the
  off arm's 34 ms per doomed plan, that is about 5.3 s of plan time in 17 min.
- No crash, no new exception lines, 0 errors. The census still checked every refusal it did not act on (orders) against
  EA: 0 wrong.

### 7.2 Reading

- **Exact**: 0 wrong in 377 locked fails over three runs. The skip arm ran clean.
- **Gain small, NOT PROVEN as a net win.** In the on arm the same Sims came back to the same plates sooner (predicted
  CleanUp plans 166 against 118 in the off arm, separate loads). An instant fail lets autonomy pick the doomed pair again
  sooner. The RouteFail balloon still plays, so the loop stays at EA's pace for the reaction. The cure is §3's "autonomy
  asks the key before scoring" (reachcache's pair memo pointed at the key). That would also remove the extra balloons.
  Until then, `reachskiphh` saves plan time but may show more balloons a minute in a household with a locked room.
- Next: point reachcache's autonomy pair memo and `autonomyfailcooldown` at the key (§5.4), then a second off/on pair
  with balloon counts (`routefaillog`). `reachskip` (NPC) needs its own storm A/B: lot trips are not covered, and GoHere's
  fail type differs.

## 8. Retry rate after a skip (2026-12-04)

**Bug [verified, decompiled + runs].** EA's failure behaviour for a `DestinationPortalLocked` plan
(`SimRoutingComponent.DoRouteFailureBehavior`) reads `LockedDoorsDuringPlan`. `Sim.OnPortalPathPlan` fills that list
during a real plan. EA then walks the Sim to the nearest locked door of the goal room and plays the failure there
(`DoRouteFailForDoor`: a radial plan to the door's slots, `DoSingleRoute`, `PlayRouteFailureIfAppropriate(door)`). A
skipped plan never ran the callback, so the list was empty. The Sim failed on the spot and autonomy picked the same
doomed pair again at once.

Measured with routefaillog lines: the locked lines of household Sims, grouped by (Sim, interaction, goal) = one doomed
pair. All runs: Bunch house, natural play, then forced locks. Each arm is a separate load.

| run, arm | build | locked routefail lines | doomed pairs | attempts per pair (max) |
|---|---|---:|---:|---|
| s1382 off | 1204d | 141 | 43 | 3.28 (13) |
| s1382 on | 1204d, skip only | 206 | 57 | 3.61 (19) |
| s1383 off | 1204e | 7 | 5 | 1.40 (2): few doomed pairs in this load |
| s1383 on | 1204e, skip + pair memo | 270 | 44 | **6.14 (32)**: Judy Bunch, the same 4 plates 30-32 times each, every one a 0 ms skip |

- **The pair memo alone (1204e) did not help.** reachcache's autonomy pair memo, pointed at the key, recorded 175 pairs
  and left 359 autonomy offers out. The doomed CleanUp plates still came back: those retries are not autonomy offers
  scored through `CalculateScoreAndAddToCandidates` for the same (Sim, target, definition). The memo stays (it cuts real
  offers), but it is not the cure.
- **Fix (1204f, `RskDoors`)**: on a skip, the same callback EA's planner uses (`Lot.OnPortalPathPlan` plus `IsAllowedThrough`)
  is asked for every door of the goal rooms from a room the Sim reaches. The doors it locks become `LockedDoorsDuringPlan`.
  EA's own failure behaviour then runs as after its real plan: the walk to the door, the balloon there, and
  `CheckPlayRouteFailFrequency`. Counters 5708 (skips with doors) and 5709 (skips with none: EA's plain balloon).
- `autonomyfailcooldown`: no change needed. A skip's result goes through the same `RflPlan` → `sAfcPlanFail` path as EA's
  failed plan, so it already counts skips as route failures (NPCs). Its household rule (never refuse household Sims) is
  kept.

**s1385** (1204f, off/on, the same setup, about 19 min per arm) [measured]:

| arm | locked routefail lines (per min) | doomed pairs | attempts per pair (max) | skipped (household) | skips handed doors | WRONG | errors |
|---|---|---:|---|---:|---:|---:|---:|
| off (`reachcensus`) | 146 (7.7) | 39 | 3.74 (42) | - | - | 0 | 0 |
| on (+ `reachskip reachskiphh`) | 151 (7.9) | 45 | **3.36 (16)** | 127 (121) | 127 of 127 | 0 | 0 |

- **Retry fixed:** attempts per doomed pair are below EA (3.36 against 3.74; the worst pair 16 against 42). Every skip
  found its locked door, so EA's walk to the door ran each time. The pair memo left 132 autonomy offers out.
- **Balloon lines per minute about equal** (+3 %, 5 lines, with 6 more doomed pairs in this load). That is within the
  noise of separate loads, but it is not strictly at or below off. A same-load A/B/A would settle it.
- **Plan time saved:** 127 skips at the off arm's 36 ms per doomed plan (3,689 ms over 103) ≈ 4.5 s in 19 min.
- **Proof status:** `reachskiphh` is exact (0 wrong over 6 runs) and the retry criterion is met per pair. One pair only:
  promising, NOT PROVEN until a second pair or an A/B/A confirms the per-minute numbers.

### 8.1 `reachskip` (NPC) storm A/B: s1384 [measured]

Bridgeport, seed 156, 12 min per arm, build 1204e. Off = `reachcensus`; on = `reachcensus reachskip`.

| arm | plans | NPC locked fails | skipped | WRONG | errors | doomed pairs / attempts per pair (household lines) |
|---|---:|---:|---:|---:|---:|---|
| off | 7,057 | 2 | - | 0 | 0 | 8 / 1.00 |
| on | 7,035 | 9 | 1 | 0 | 0 | 16 / 1.06 |

`reachskip` acts almost never in storms: NPC locked fails are lot trips the key leaves unknown. It is harmless (0 wrong,
0 errors), but with no measurable gain it stays off and NOT PROVEN as a fix.

### 8.2 Siblings (`tools/static/fake-locked-plan.semgrep.yml`)

Rule: a `DestinationPortalLocked` result made without a plan, in a method that never fills `LockedDoorsDuringPlan`. Run
over `mods/` and the full local decompile (all EA script assemblies):

- **EA code: 0 hits.** EA never fakes the result.
- **Ours: 2 hits**, both the `RcBefore` FailFast sites in `RouteBackoff.cs` (Plan and Replan). reachskip now fills the
  doors in `RskDoors`, which the rule cannot see across methods. **reachcache** (`reachcache` / `reachcachehh`, docs/688)
  acts through the same sites and also sets `DoRouteFail = false`: no walk, no balloon, the same fail-on-the-spot shape.
  Lead: it is a separate default-off switch, and its pair memo and "balloon saved" goal are documented choices of
  docs/688. When the shared key replaces reachcache's flood (§5.4), its FailFast should take `RskDoors` and keep EA's
  failure behaviour.
- The other `DoRouteFail = false` sites in ts3fixes (about 25) are probe or fallback routes our fixes plan themselves, not
  answers to EA's plan, so they do not have this shape.
