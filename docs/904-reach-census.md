# 904. F1 reach answer, step 1: who asks for unreachable targets and who fails (2026-12-04)

Brief B3 of docs/901 §6 (family F1, docs/901 §5). Question: which EA callers plan routes to targets a Sim cannot reach, and
can one shared key (Sim rights and species, target room, door generation) predict those failures well enough to skip the
doomed plans? Gate for step 2 (a fix switch): above 80 % of the failures predicted, 0 wrong predictions for household Sims.

Proof status: census switch built, read-only, run once in game (s1331, §4): 0 errors; prediction 12 % with 8 household-wrong predictions, so the gate fails and step 2 is not built (§5).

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
`Lot.OnPortalPathPlan` plus `IsAllowedThrough` (DoorRestriction bit). Nothing is changed; counters 5440-5459;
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

## 5. Decision and build plan for step 2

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
