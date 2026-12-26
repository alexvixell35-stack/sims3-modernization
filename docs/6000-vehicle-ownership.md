# 6000. Two vehicle ownership fixes (joinboatlot, resvehdead, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VehOwnership.cs`, checks in `VehOwnershipChecks.cs`. Default ON. No EA tuning value
changes, no Sim is moved and no player order is touched. Applies to all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `joinboatlot` | `kJoinBoatLot` | 49600 / 49601 / 49602 |
| `resvehdead` | `kResVehDead` | 49603 / 49604 / 49605 |

Slots 49600-49619 are this block; the rest are spare.

## joinboatlot

[verified, decompiled] `Household.Add` calls `SetInventorysLot(LotHome)` and gives the joining Sim's reserved vehicle the
new home lot as owner lot. It does not do so for the reserved boat. EA's sibling `Sim.OnHomeLotChanged` does both, and
nothing on the `Add` path calls it.

So a boat that is away when its Sim marries in or moves in keeps the old home as owner lot. Once the reservation ends,
`Sim.CanUseVehicleRightNow` (`testOwnerLot`) refuses the boat to the Sim and to the new household.

Fix: after EA's `Add`, the boat step of `OnHomeLotChanged`, with the same tests.

## resvehdead

[verified, decompiled] `Sim.GetReservedBoat` drops a destroyed boat. `GetReservedVehicle` returns the field as it is.
- `CarOwnable`, `Bicycle` and `MagicBroom` clear the reservation in `Dispose` only for the first match in the owner lot's
  household. Other vehicles (taxis, limos) clear nobody's.
- A Sim outside that household keeps the destroyed vehicle, and the object stays in the save.
- `Sim`'s lot-change code calls `Park` on it when the Sim arrives home [inferred effect], and `SetReservedVehicle` tests it
  before it takes another vehicle.

`GetReservedVehicle` is a bare field getter that the game inlines at its callers, so the fix is at the source. After
`Vehicle.Dispose`, every Sim that still reserves that vehicle drops it through EA's `SetReservedVehicle(null)`. One pass at
world load drops destroyed vehicles already in a save. The cost is one pass over the world's Sims per destroyed vehicle.

## Checked and not built

"Pack furniture leaves the preferred vehicle pointing at the old car" is not a bug. Cars and boats on a lot are packed
(`CarOwnable` and `BoatOwnable` override `PackForMovingOverride` to true), but `IOwnableVehicle` includes
`GameObject.IDoNotDuplicateOnClone`, and `GameObject.Copy` returns the object itself for that. The vehicle moves with its
own ObjectId, so the preferred link stays valid.

Sibling sweep: the other places that re-home a Sim's vehicles are `Sim.OnHomeLotChanged` (both) and `HouseholdContents`
(the reserved vehicle, for travel).

## Proof status

Not run in game yet. Forced repros, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | Setup | Trigger |
|---|---|---|
| `joinboatlot-force` | an NPC of a household of two or more with a home lot, and a speed boat made for the test, owned by another lot and reserved by the Sim | the Sim leaves the household and is added back (EA's Household.Add) |
| `resvehdead-force` | an NPC with no reserved vehicle reserves a limo made for the test, owned by nobody | the limo is destroyed |

Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0, switch read back. `undo` restores what the test changed.

Repro built, not yet run in game.
