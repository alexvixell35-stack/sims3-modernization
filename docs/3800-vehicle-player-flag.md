# 3800. Car and boat player-object flag after a household switch (vehplayerflag, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `vehplayerflag` (tuning `kVehPlayerFlag`), default ON: it keeps EA's own
rule for the flag at all times. Source `mods/ts3fixes/src/VehPlayerFlag.cs`, result line `Fixes.VehPlayerFlagResult result`.

## What EA does

- [verified, decompiled `Car`, `Boat`] `OnSimAddedToCar` / `OnSimAddedToBoat` call `Route.SetIsPlayerObject(id, true)` when
  the boarding Sim `IsInActiveHousehold` and `PlayerSimCount() == 1` (the first active-household rider).
- [verified, decompiled `Car`, `BoatMultipleOccupancy`, `BoatSingleOccupancy`, `BoatTaxi`] `ReleaseSim` reads
  `PlayerSimCount()` before the release and clears the flag only if that count was non-zero and is zero after.
- [verified] `PlayerSimCount()` counts riders with `IsInActiveHousehold`, which is `PlumbBob.SelectedActor.Household ==
  Household`, false for everyone while no Sim is selected.
- [verified, decompiled `Bicycle`, `MagicBroom`] they set the flag on boarding and clear it on every release.

So the flag goes stale in two ways:
1. A household switch (or a release while no Sim is selected: travel, Edit Town, the selected Sim dies) while household
   Sims ride a car or boat: at release both counts are 0, the flag stays on for good (until an active-household Sim boards
   and leaves that vehicle again).
2. The other way round, Sims of the new active household already riding never get the flag.

## What the flag is

- [verified, Ghidra on TS3W 1.67] `RouteManager_SetIsPlayerObject` (0x74E2D0) looks up the object's Steering component
  (descriptor "Steering", component id stored at 0x11E9138) and writes one byte at +0x38. Its neighbours write the same
  component: `SetFadePriority` +0x34, `SetCarSpeed` +0xC0, `SetSteeringOption` +0x100.
- [inferred] No reader of +0x38 was found in the Steering component's own vtable methods or in the RouteManager natives; the
  flag belongs with the per-vehicle steering and fade settings EA gives player vehicles. The fix does not depend on what
  the native does with it: it only ever writes the value EA's own script would write for the current riders.

## Fix

- After every car or boat `ReleaseSim`: a vehicle whose flag EA set (a shadow kept where EA sets it) and that has no rider
  of the household that counts as active is cleared with EA's `Route.SetIsPlayerObject(id, false)`.
- After a real household switch (`PlumbBob.CheckForChangeInActiveHousehold`, old and new household differ): every car or
  boat in the world gets EA's boarding value for the new household (on if one of its riders belongs to it); ridden
  bicycles and brooms likewise.
- No rider, route, seat or vehicle changes; no player order is touched.
- Not changed: `IsInActiveHousehold` vs `IsSelectable` (an NPC roommate riding still counts as player, as EA has it);
  fade priority, which EA also computes only at boarding (`UpdateFadePriority`), is left to EA.

## Counters

| Slot | Meaning |
|------|---------|
| 36400 | would: a stale flag seen with the runtime switch off (EA's flag kept) |
| 36401 | fixed: stale flag cleared after a release |
| 36402 | errors |
| 36403 | fixed: car or boat flag set to EA's value at a household switch |
| 36404 | bicycles and brooms synced at a household switch |

## Proof status

Forced repro `vehplayerflag-force`, queue `tools/harness/queues/force-vehplayerflag-1222.json`. The agent step
`vehplayerflag_force` uses EA's `AddToVehiclePassenger` (NPC, then the selected Sim) on a parked owned car,
`PlumbBob.SelectActor(null)`, EA's `ReleaseSim` of the selected Sim, then selects that Sim again; off must count would
36400, on fixed 36401, errors 0. The household-switch half is not forced (no household switch in the harness save); 36403
and 36404 show it in normal play. Built from code, not yet run in game.

Unbounded worlds: the switch resync walks the world's vehicles once per household switch; the release check is per vehicle.

## Another save in the same session

The noted flags are emptied when the world is left. Before, a vehicle of a save loaded afterwards could count as already set and was skipped at a household switch. Read in the code, not tried in the game.
