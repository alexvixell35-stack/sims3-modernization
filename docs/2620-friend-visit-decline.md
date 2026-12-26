# 2620. A refused after-school visit leaves the household greeted on the friend's lot (friendvisitdecline, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `friendvisitdecline` (tuning `kFriendVisitDecline`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/FriendVisitDecline.cs`, check `Fixes.FriendVisitDeclineCheck run|result`.

## EA's defect

- [verified, decompiled `School.FriendsAfterSchool`] The method runs from the school-bus pickup (`PickUpYoungsters`, for the
  active household's children only). In about `VisitSomeonesHouseChance` of the days when a classmate shares the bus lot,
  the visit branch picks a classmate and calls `createdSim.GreetSimOnLot(friend.LotHome)`. Only after that does it show
  the "VisitFriendsHouse" accept/cancel dialog. On Cancel it returns and the greeting stays.
- [verified, decompiled `Sim.GreetSimOnLot`, `Household`] `GreetSimOnLot` calls `Household.AddGreetedLotToHousehold`.
  That adds the lot to `mGreetedLots`, which is household-wide and saved. `IsGreetedOnLot` reads that list for a normal
  household. EA removes the lot when the household's last member leaves it (the ungreet path in `Sim`), or on a move.
  After a refused visit the child never goes there, so nothing removes it.
- Effect in play [inferred from code]: every member of the household counts as greeted at the friend's home. They walk in
  without the doorbell, and the camera can see inside (`Camera` uses `GreetedLots`). This lasts until someone visits and
  leaves. (`AddLearnRichInformation` only reaches members who are on that lot, which is nobody here, so there is no
  information leak.)

## Fix

A swap of `School.FriendsAfterSchool`:
1. Before EA's body runs, the household's greeted lots are copied.
2. After it, if `SimToVisit` is still null (the player refused, or another branch ran), every lot that meets all of these
   is taken back:
   - the call added it;
   - it is the home of one of the school's `Coworkers` (the only lot EA's visit branch greets);
   - no household member stands on it.
3. Taking it back uses EA's own `Sim.RemoveSimGreetedOnLot` (the pair of `GreetSimOnLot`), then
   `RecalculateAllowedRooms`, as `GreetSimOnLot` did.

An accepted visit keeps EA's greeting. The dialog answer is the player's order, and it is followed as EA follows it.
Scope: the active household (EA bug fix, docs/1024). Nothing is saved beyond what EA saves.

## Documented only

The visit branch picks a friend over any classmate with `SchoolTuning.BringSomeoneHomeFriendChance`.
`VisitSomeonesHouseFriendChance` is never read anywhere in the tree. Both ship as 75, so stock tuning behaves the same
either way. A fix would need a copy of EA's method, so it is not built.

## Counters

| Slot | Meaning |
|------|---------|
| 13800 | greeting taken back after a refused visit |
| 13801 | kept: a household member is on that lot |
| 13802 | errors (EA's state kept) |
| 14440 | would: a refused visit left the classmate's lot greeted (switch off) |

## Proof status

Built from code, not yet run in game. Forced repro `friendvisitdecline-force`, queue
`tools/harness/queues/force-friendvisitdecline-1221.json`: agent step `friendvisitdecline_force` puts a classmate beside a
school child, forces EA's visit branch for one call, and `auto_dialog` answers No. Off: the classmate's home stays greeted,
`friendvisitdecline_would` (14440) counts. On: the greeting is taken back, `friendvisitdecline_fixed` (13800) counts,
`friendvisitdecline_errors` (13802) stays 0. `FriendVisitDeclineCheck run` still checks the pure rows.

Overlap: the converted ilpatches `school-friends-after-school-*` change the same method (an NRE and a branch). They do not
cover the greeting.
