# 12370: the owned second home, and private WooHoo at the base camp

Status: built 2026-12-23 from EA's code, **not yet run in game**. Four switches, all ON. No tuning value changes, no number of our own.

A second home is a lot bought with the phone or computer in the home world: an Island Paradise villa, or any empty house of the home town. It has no household and is nobody's `LotHome`. EA's newer code knows it (`Lot.CanSimTreatAsHome`, `RealEstateManager.FindProperty`), older code asks `lot.Household` or `sim.LotHome`. Our test for "theirs" is EA's property manager: a residential lot nobody lives in that is on the family's list. A lot sold again is off the list. An NPC family's second home counts for that family in the same way, except in `secondkitchen`, where EA's own stove test knows only the played family.

| Switch | Slots | What it does |
|---|---|---|
| `basecampprivate` | 118611-118613 | `CelebrityManager.WoohooDisgraceChecks` asks only for a community lot. WooHoo in a bed at the Sim's own base camp, in a resort tower room they are checked in to, or in a VIP room they have rented sends no "WooHoo in public". A bed owned only by strangers, a shower at the camp, the resort's pool and every other community lot stay public. The part about WooHoo between two kinds of Sims is unchanged. |
| `secondkitchen` | 118614-118616 | Microwave and food processor use the stove's question (`Lot.GetSharedFridgeInventory(sim)`). The rest of EA's test runs unchanged. |
| `villaboat` | 118617-118619 | `BoatOwnable.Park` puts the boat at a free mooring post of the driver's own second home. With no free post it goes into the inventory as before. Cars and boats bought for the second home can be used by the family. |
| `secondhomeowner` | 118620-118622 | Four orders take things bought for the second home as the family's: put in inventory, pick up the stereo, put away the fire pit, switch the electronic gate. |

A VIP room is the part of the resort that can be reached from outside only through the doors this party has rented; the walk over doors, stairs and elevators is EA's own (`Sim.RecalculateAllowedRooms`). A tower guest who has no tower assigned yet counts in every tower, because EA assigns the first one used.

Bought there: `BuyModeState` makes the lot it is open on `LotManager.ActiveLot`, and `GameObject.OnCreation` sets that lot as owner lot in buy mode. So a car bought for the villa has the villa as owner lot, and both `CanBeUsedBy` and `Sim.CanUseVehicleRightNow` compare it with `LotHome`. Bicycles, brooms and strollers have their own test and are not changed.

`BoatOwnable.Park` was already hooked by `boatparkgone` (docs/257). The new part is in that hook; the released body is kept as `ParkHook_v036`.

## Callers of `GameObject.SimIsInOwnerHousehold`

The shared method answers as before for everybody except the four marked orders.

| Caller | What it decides | Here |
|---|---|---|
| `PutInInventory` | put in inventory | **changed** |
| `Stereo.PickUpStereo` | pick up the stereo | **changed** |
| `FirePit.PutAway` | put away the fire pit | **changed** |
| `ElectronicGate.ToggleGate` | open or close the gate | **changed** |
| `PetGuardSitutation` (3) | what a dog guards, and against whom | left: it decides who is chased away |
| `BakeSaleTable` (11), `ServingContainer` | who sells and who buys, who tends the table | left: business, a wrong answer moves money |
| `LemonadeStand`, `FVShoppingRegister` (2) | the same for two store objects | left, same reason |
| `HotTubBase` (2) | who gets the boombox back | left: not needed for the order |
| `KittyBag` | who may take the kitten out | left |
| `Subway`, `Guitar` | a guitar taken along after playing | left |

Theft, burglars, repossession, bills and the sale of a lot do not ask this method and are not touched.

## Not built

- Fire in the second home: `fireownedlot` of #1885 (docs/12150) already gives the message and the insurance.
- Fish that nobody feeds there: belongs to #1366, which works on the same test.
