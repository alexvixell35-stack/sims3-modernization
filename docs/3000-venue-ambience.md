# 3000. Bar crowd ambience: loops in a closed venue, a bar scan on every room change (venueambclosed, venueambskip, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VenueAmbience.cs`, check
`Fixes.VenueAmbienceCheck <venueambclosed|venueambskip> run|result` (`VenueAmbienceChecks.cs`), forced repros
`venueambclosed-force` and `venueambskip-force` (queues `tools/harness/queues/force-venueambclosed-1222.json`,
`force-venueambskip-1222.json`, agent step `venueamb_force`). Both switches default ON.

**Gameplay change, stated plainly:**
- `venueambclosed`: after a bar, lounge or dance club closes, the crowd murmur no longer starts up again while the last
  patrons walk out. Open venues sound exactly as before.
- `venueambskip`: none. Sims walking from room to room at home or in a closed venue no longer make the game search the
  lot for bars; what the player hears is the same as in EA's code.

## What EA's code does

- [verified, decompiled `Sims3.Gameplay.Controllers.VenueAmbienceManager`] Every lot gets a manager at startup
  (`Lot` startup). `Sim.RoomChanged` calls `RemoveSimFromRoom(previous room)` and `AddSimToRoom(sim)` on each room or
  lot change of every Sim. A `RoomAmbience` counts the Sims of one room and plays the venue's crowd loop when the count
  meets a threshold; `GetVenueAmbience` gives loops for dive bars, cocktail lounges and dance clubs only.
- [verified, shipped ITUN `Sims3.Gameplay.Controllers.VenueAmbienceManager`] the shipped tuning overrides the code
  defaults (`dummy_gpe_loop_*`): thresholds low 3, mid 6, high 8; loops `bar_amb_dive_lo/med/high`,
  `bar_amb_lounge_lo/med/high`, `bar_amb_dance_lo/med/high`. These are real, audible loops.
- [verified] `AddSim` counts and plays only while `mLot.IsOpenVenue()`. `RemoveSim` has no such test: before the
  decrement it stops the loop at count == low, starts the low loop at count == mid and the mid loop at count == high.
- [verified, `Bartending.Close`, `VenueFlowUtility.Close`] at closing time EA calls `StopSounds()`: every loop stops
  (handle 0), every count stays. `StartSounds()` (on opening, `OnOpen`) clears the rooms and counts again.
- [verified] `AddSimToRoom` -> `GetRoomAmbience`: with no entry for the room it runs `SimIsInValidRoom`
  (`mLot.GetObjects<IBarAdvanced>()`, a native lot object query and an array) and, with a bar on the Sim's level,
  `mLot.GetObjects<IPortalConnectionObject>()`, `World.GetRoomId` per portal opening and maybe `mLot.GetObjects<Sim>()`,
  to make a count-0 entry. On a home, `IsOpenVenue()` is always false (`IsCommunityLot` first), so the query never
  leads to a count or a loop, yet it repeats on every door crossing of every Sim, town-wide.

## venueambclosed (bug)

In play: a dive bar closes with 8 patrons in its main room. `StopSounds` silences it. The first patron out meets count 8
-> EA starts the mid crowd loop; at 6 it switches to the low loop; at 3 it stops. For a while the closed, emptying bar
plays crowd murmur.

Fix: a swap of `RoomAmbience.RemoveSim`. When the lot is not an open venue, no loop is playing and EA would start one
(count == mid or high, and not == low, which EA tests first), only the count is lowered (as EA lowers it) and nothing
starts. A loop that still plays goes through EA's steps unchanged: during a bachelor party's extended hours
`IsOpenVenue` is true anyway, and any loop EA left playing is stepped down by EA's own code. Open venues: EA's body.

Not changed: a Sim who entered while closed is not counted but still lowers the count when leaving (EA). That only
makes a closed venue's counts low; `StartSounds` rebuilds them on opening and no loop starts while closed, so nothing
audible remains. Default ON: EA bug, the closed state is what `Close` asks for.

## venueambskip (exact for the sound)

A swap of `VenueAmbienceManager.AddSimToRoom`: on a lot that is not an open venue (with a Sim and a lot; EA's own null
faults are left to EA) it returns at once. EA's call there either finds an existing entry (then `AddSim` returns at
once) or makes a count-0 entry after the queries above. Why the sound is the same:

- `AddSim` neither counts nor plays on such a lot, so no loop and no count changes in either case.
- A count-0 entry and no entry act alike later: the next `AddSim` makes both 1 (a fresh entry is made), the next
  `RemoveSim` drops both (EA's 0 is not a threshold, the entry goes at -1).
- Every opening of a bar, lounge or club runs `StartSounds`, which clears all entries and counts again; the swap only
  skips calls made while the lot is not open.
- The entry also holds where its loop plays (`mSoundPos`): the first portal opening of the room (deterministic), or,
  for a room with no door, arch, stair or other portal, the spot of a Sim in it. Only in that doorless case, and only
  for a lot that became a bar in Build/Buy or Edit Town while a Sim stood in that room and before its next opening, can
  the anchor point differ. Nothing else does.

Default ON: the result equals EA's; the gain is one native lot query (more on lots with a bar) per room change of every
Sim on every home and closed venue. Not changed: open community lots of other types (a park, a gym) still run EA's
query, because there the counts are kept and a later retype to a bar would use them.

## Counters

| slot | meaning |
|---|---|
| 31600 | venueambclosed would: closed venue, no loop playing, EA starts one (runtime switch off) |
| 31601 | venueambclosed fixed: start skipped, count lowered |
| 31602 | venueambclosed errors |
| 31603 | spare |
| 31604 | venueambskip would: EA's path on a lot that is not an open venue (runtime switch off) |
| 31605 | venueambskip fixed: skipped |
| 31606 | venueambskip errors |
| 31607-31639 | spare |

## Forced repros

- `venueambclosed-force`: clock to 9 am (bars closed), a nightlife lot that is not open; two `RoomAmbience` objects in
  the state `StopSounds` leaves (handle 0, count = EA's tuned mid and high threshold); EA's `RemoveSim` on each, then
  dispose. Off: 2 loops started, would 31600, BROKEN. On: none, both counts lowered by 1, fixed 31601, FIXED.
- `venueambskip-force`: an indoor Sim on a lot that is not an open venue (household Sim at home first); 2000 calls of the
  manager's `AddSimToRoom`; sound state (loops playing, Sims counted) read before and after. Off: EA's path 2000 times,
  state unchanged, BROKEN (= slow). On: skipped 2000 times, state unchanged (EA's own result), FIXED. Both lines give the
  time of the 2000 calls.

## Sibling sweep (per-event object scans)

Rule `tools/static/event-scan-siblings.astgrep.yml` (ast-grep: an object query inside a method named like an interaction
`Test`, a room-change handler or an event callback). 80 hits over the decompile and mods/. Triage:
- Room change: `VenueAmbienceManager` is the only room-change scan of this kind. `LightGameObject.AutoLightsOff`
  (called from `Sim.RoomChanged`) scans the lot's lights even when nothing can switch; already fixed in the core build
  (ilpatch `s12b-auto-lights-off-skips-light-scan-when-nothing-to-switch`). `AutoLightsOn` and
  `Sim.RecalculateAllowedRooms` use the scan's answer.
- World-wide scans in `Test` (`Sim.NPCUseHoverTrain`, `Sim.GoForWalkWithDog`, `Subway` x4, `Urnstone`): covered by
  docs/598 (`hovertraintest` built there).
- Lot scans in autonomy `Test`s, left as leads (not exact without a tooltip or order change): `ServingContainer` clean-up
  test (three lot appliance scans before `IsServiceableBySim`), `PutAwayLeftovers` (fridge scan before the cheap target
  tests), `Sim` pet food source test, `PetFood`, `Hamper`, `WashingMachine`, `StuffedAnimal`, `ToyBoxToy`.
