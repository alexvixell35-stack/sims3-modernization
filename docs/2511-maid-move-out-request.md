# 2511. A maid request stays on the old lot after a move (maidmoveoutreq, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `maidmoveoutreq` (tuning `kMaidMoveOutReq`), default ON (it restores
EA's intended behavior). Source `mods/ts3fixes/src/MaidMoveOutReq.cs`, check `Fixes.MaidMoveOutReqCheck run|sweep|result`
(`MaidMoveOutReqChecks.cs`). Counters 13250-13253 (13254-13259 spare).

## Cause [verified, decompiled]

- Service requests are kept per lot in `Service.mLotsRequested` (keyed by LotId). The maid's `kIsRecurrent` is True,
  so her request is never used up; `Maid.NeedsAssignment` and `Service.CanSimBeAssignedToLot` do not look at
  `lot.Household`.
- EA's move-out step `Services.ClearServicesForLot` is called only by `MovingSituation.CleanUpLotForMoveOut`, Edit
  Town lot type changes and character import. `Lot.MoveOut` itself calls only `Service.OnMoveOut` (butlers).
- These moves skip it: `RealEstateManager.MoveHomeLot` ("Move to this Lot", the phone), StoryProgression
  `MoveToLargerHouse`, `MoveToSmallerHouse`, `EmigrateHousehold`, `MergeHouseholds`, and `Household.MoveOut`.
- In game: the household loses its maid at the new home; a pool maid comes to the empty old lot every day and cleans
  it for hours; a family that later moves in gets a maid it never hired and pays for each visit. The butler is not
  affected (not recurrent, his request is used up).

## Fix

- A hook on `Lot.MoveOut(Household)`. After EA's body, when a household left and the lot is now empty (no household,
  no virtual residents, not a property of the active household, which players may hire services for, no Rodents
  move-in scenario), EA's `Services.ClearServicesForLot` runs: the same step as EA's MovingSituation move-out.
- Edit Town moves and rotates a lot by moving its household out and back in. There the clear waits: lot and household
  are recorded, and a hook on `Lot.MoveIn(Household, bool)` clears the requests only when a different household moves
  in (before EA's move-in, so scenario requests made by the move-in stay).
- Saves that already hold a maid request on an empty lot: a world-load sweep drops the maid's request there.
- Service requests only: no Sim is moved and no player order is touched. Hooks and the sweep go in only when the
  switch is on at load.
- Not part of the fix (a design call): carrying the maid request to the new home inside `MoveHomeLot`.

## Forced repro (not run yet)

1. `Maid.Instance.MakeServiceRequest(home, true, Invalid)`, then
   `household.RealEstateManager.MoveHomeLot(sim, home, other, false)` (or StoryProgression MoveToLargerHouse on a
   rotation household).
2. `MaidMoveOutReqCheck run`: off arm 1 maid request on an empty lot (BROKEN); on arm 0 and counter 13250 = 1.
3. Off arm: jump to the next day at 10:00, a MaidSituation starts on the empty lot. On arm: none.
4. Save case: off-arm save from step 2, load with the switch on: 13252 = 1.

Committed proof: repro `maidmoveoutreq-force`, queue `tools/harness/queues/force-maidmoveoutreq-1221.json`.
The agent step `maidmoveoutreq_force` books the maid on an NPC household lot, runs EA's `Lot.MoveOut`, reads the
request, then moves the household back in. Counters: would 14260 (switch off, request kept), fixed 13250 (13251
move-in, 13252 load), errors 13253. Built from code, not yet run in game.

## Notes

- `maidactiveonly` (#1115) holds visits for non-active households; it hides the empty-lot case only while on and does
  not cover a new household moving in. NRaas Overwatch clears invalid burglar, social worker and time traveler
  requests, not the maid's (behaviour note only, no code used).
- `CloudedBorn.cs` also swaps `Lot.MoveIn` / `Lot.MoveOut`; the swaps chain.
- Per-lot work at move-out; the load sweep walks only the maid's request table.
