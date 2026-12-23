# 694. petlock: puppies and kittens stranded upstairs keep planning trips that fail locked

Status: built 2026-12-02, default off (`petlock`, `petlockhh`, `petlocklog`, tuning `kPetLockHours` 24). Counters 5240-5249
(`kCounterSlots` 5250). Proof: measured in Sunset Valley route-storm runs s1000a / s1001a (off) and s1002b (on); one on arm.

## 1. What docs/693 §5.3 saw

In every Sunset Valley storm arm, with or without our fixes, the locked-portal route fails sit on 1-5 NPC pets, mostly
puppies and kittens, which plan trips to community lots for hours and fail every plan with
`FailedBecauseDestinationPortalLocked` (15-700 a run).

## 2. Cause [measured s1001a / s1002b, decompiled 1.67]

- **The pets are upstairs at home.** `petlocklog` logs each locked trip with the pet's level and room: 5 of 5 stuck pets
  (Morgan Alto, Rocky Alto, Mackie Landgraab, Misty Goddard, Baby Jolina; all puppies or kittens) stand on level 1 inside
  their home, and every trip to any lot fails locked from there.
- **Stairs refuse them.** `Stairs.IsAllowedThrough` returns `DoorRestriction` for puppies, kittens, horses and wild
  animals (docs/656 §1). `Sim.OnPortalPathPlan` lists only doors in `LockedDoorsDuringPlan`, so the lines show "locked
  doors 0". The target lots have no door that refuses them (0 in every line); some home lots have 2 doors that do, but
  those doors are not on the pet's floor's only way down.
- **Who pushes the trips:** in the storm runs, the route storm's `pets` kind (`RouteStormHandlers.cs`: GoToLot,
  NonCriticalNPCBehavior, autonomous) picks a free pet each wave. A stranded pet fails at once, is free again and gets
  picked again (600-670 pet pushes a run). Outside the storm, EA's own trips do the same: pet `VisitCommunityLot` from
  autonomy and pushed `GoToLot`s.
- **Nothing remembers the failure:** `GoToLot` / `VisitCommunityLot` have no failure memory. `autonomyfailcooldown`
  never counts a failure within 10 sim-min of a locked plan, because a privacy lock clears on its own (AutonomyFailCooldown.cs).
  `objfailmemo` leaves Lot targets to the trip code. `reachcache` gives "unknown" for lot destinations. `wildlotskip` only
  covers wild horses and NPC animals. So every new trip costs 2-3 plans (0.2-1.7 s of route worker each) and fails again.
- How the pets got upstairs was not traced (EA's placement on load or reset, or a carry). EA's `BringPuppyOrKittenInside`
  only checks the level when a human carries the pet.

## 3. Fix (PetLock.cs)

- **Record** (the GoToLot / VisitCommunityLot hooks in Fixes.cs; RflPlan notes the plans): an owned pet's trip returned
  false, one of its plans failed `DestinationPortalLocked`, and the pet still stands on the lot it started from. No door
  of that lot or of the target lot may refuse the pet (EA's `CommonDoor.IsAllowedThrough`), except for a puppy or kitten
  on an upper level, where the stairs refuse it before any door matters. The row holds the pet, its lot, level, room and
  age, the lot's portal cache version (`GetObjectCacheVersion<IPortalConnectionObject>`, which EA bumps on every lock
  change, privacy change and build / buy refresh), and the target lots that failed.
- **Refuse:** a later trip of that pet to a lot in the row, or to any lot once 2 lots failed from that spot, ends at once.
  Run returns false, the same result EA's failed plans give, just without the plans. Autonomy leaves those lot pairs out
  (`ArmPairHook`, Autonomy search only). The row drops when the pet moves, ages up, the lot's portals change, or
  `kPetLockHours` pass.
- Not touched: doors, locks, stairs, routes, motives, what autonomy offers on the pet's own lot. Nothing is teleported or
  saved. A player's order (UserDirected or higher) is never refused. Strays, wild horses and NPC animals (no home lot)
  are left to strayleave / wildlotskip.
- Scope: `petlock` = NPC pets, `petlockhh` = household and selected pets, `petlocklog` = record, count and log, no refusal.
- Check: `PetLockCheck`.

## 4. Measurement (Sunset Valley, s960 setup: native ci-46647389636, heap 512, 30 min route storm seed 156, camsafe on)

| run | build | stuck pets (all upstairs) | pet locked fails (census) | stuck-pet trips planned and failed | trips refused, no plan | NPC route fails (human) | human locked | script errors |
|---|---|---|---:|---:|---:|---:|---:|---:|
| s1000a | off (`petlocklog`, recorder v1 found 0) | Mittens Wan | 39 | all | 0 | 286 (227) | 0 | 0 |
| s1001a | off (`petlocklog`) | Morgan Alto | 20 | all (13 logged plans) | 0 | 332 (282) | 0 | 0 |
| s1002b | **on** (`petlock`) | Mackie Landgraab, Rocky Alto, Misty Goddard, Baby Jolina | 18 | 29 | **98** | 230 (190) | 0 | 0 |

Per pet (s1002b): Mackie Landgraab 15 recorded / 44 refused, Rocky Alto 5 / 27, Misty Goddard 4 / 21, Baby Jolina 2 / 4.
On average 3.4 trips were refused for every trip that still planned (77 % of the stranded pets' trips need no plan). 12
rows dropped and were recorded again, after portal-version bumps (privacy) on the home lot. Errors 0. "Bin pair
restored" in every arm.

Readings:
- The off/on gap in the census total depends on how many pets are stranded in each run (1 vs 4), which varies by run as
  in docs/693 §5.3. Per stranded pet, census locked fails drop from 20-39 (off) to 4-8 (on; Mackie Landgraab is not in the last snapshot).
- Human NPC route fails stay inside the SV range of unrelated arms (167-392). Human locked fails are 0 in every arm.
  Storm totals: 179-180 waves, 572-667 pet pushes.
- The refusal fires only for stranded pets: 0 "not recorded (door lock)" lines in the on arm, and every row is a puppy or
  kitten on level 1.

## 5. Open

- The pets stay stranded upstairs. Bringing them down (EA's carry, or a placement downstairs) would change what EA does
  with them and is not part of this fix.
- Only one on arm.

## 6. GoHome memo and stairs on level 0 (2026-12-03)

[measured s1121, Sunset Valley combo set with petfloor (#827) on] With petfloor on, the NPC puppies and kittens that used
to be stranded upstairs roam. 3 puppies and 1 kitten then looped GoHome from a corner of Central Park ringed by outdoor
stairs: 87 failed GoHome plans (30 / 28 / 27 / 2), each try one DestinationPortalLocked (result 18) plus 3-5
NoPathToDestination (result 16, 8-12 ms, 4-8 portals asked, all locked, the same first locked portal for all three pets =
the stairs around them). EA re-pushes GoHome every few sim-minutes, and petlonghome refused ("pet seen", or "spot it
cannot leave" for the home porch). How they got there is in docs/887 §6: a Sim carries them in and puts them down.

Change, behind the existing switches (`petlock` NPC, `petlockhh` household): GoHome.Run (GoHomeHook) is a tracked trip
like GoToLot and VisitCommunityLot (same row, same refusal, same player-order exemption). It runs after petlonghome, so an
unseen pet that petlonghome can place is placed first; success = the pet ends on its home lot. A puppy or kitten whose
locked plan names `Stairs` as the blocker is recorded on level 0 too, whatever the lot's doors say (before, only an
upper-level spot skipped the door rule).

Measured: s1202 (on, with petfloor's put-down and mailbox changes) had 4 failed GoHome plans in 30 min, and the memo
recorded nothing (no repeated locked GoHome). s1201 (off) had 5, s1121 had 87. The Central Park loop did not recur in
either 2026-12-03 rerun, so the memo itself is **not proven in game yet**. Build-checked only.

## Another save in the same session

The rows are emptied when the world is left. Before, an earlier save loaded afterwards could keep a pet from its trips until the clock had reached the old end of the row. Read in the code, not tried in the game.
