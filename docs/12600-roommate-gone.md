# 12600. Dismissing roommates when one of them no longer exists (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2257b). Source `mods/ts3fixes/src/RoommateGone.cs`, check in `RoommateGoneChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counter |
|---|---|---|
| `roommategone` | on | 120827 would (switch off) |
| | | 120828 ids dropped |
| | | 120829 errors |

## Cause

`RoommateManager.KickExistingRoommates` (:621) runs `while (mRoommates.Count > 0)`. It looks up the first id and takes it off the list only when that Sim is found. An id that belongs to nobody stays first, so the loop never ends and the game hangs.

How such an id stays behind: the manager hears about a roommate who leaves the household through `HouseholdSimsChanged`. `Household.Remove` (:3054) sends that event only when the Sim has a body in the world. A roommate who is removed and disposed without one stays on the list. Nothing cleans the list afterwards, not even loading (`FixUp`).

Who runs into it: `StopAcceptingRoommates(true)` is called by the phone's roommate service, by moving house on the phone and the computer, and when the household comes home from university (`GameStates` :1479).

As long as the id is listed, `CanMove` also stays false and the lost roommate still counts towards the limit and the rent.

How often a roommate is removed without a body in normal play was not measured.

simler90's core (public build 242) has the same loop **[verified]**. The converted patch list (`docs/data/ilpatch-convert.csv`) has a row for it, but no spec of it is in `mods/ilpatch/specs/`.

## Fix

`StopAcceptingRoommates`: before EA's code dismisses everybody, ids that belong to nobody are taken off the list. Existing roommates are dismissed by EA's own code as before.

`roommateswitch` (docs/2131) hooks the loop itself and leaves lists with only missing roommates to EA. This hook is one step earlier, so the two do not touch each other.

## Result (solo-2257b, Bridgeport, simler90's core)

| | off | on |
|---|---|---|
| a real roommate with a body is dismissed | yes | yes |
| a roommate without a body is disposed: id still listed | yes | yes |
| after dismissing all: ids left | 1 | 0 |
| the loop's condition would never end | yes | no |
| errors | 0 | 0 |

With the switch off EA's loop was not run, because it would hang the game: the check read its condition instead. The roommate without a body was put on the list by the test. Not tested: the phone, moving house, or coming home from university.
