# 12373: orders of the home lot in an owned second home

Status: built 2026-12-23 from EA's code, **not yet run in game**. Two switches, both ON. No tuning value changes, no number of our own.

A second home is a residential lot nobody lives in that is on the family's list of properties (the test of docs/12370). EA's newer code treats it as home (`Lot.CanSimTreatAsHome`: sleeping, fridge), older orders compare the lot with `LotHome` and refuse. **EA refuses the orders below there today; that they should work is our reading.**

| Switch | Slots (would / fixed / errors) | What it does |
|---|---|---|
| `secondhomeorders` | 118731-118733 | The orders of the table work for a Sim of the owning family the player can choose. |
| `secondhomesleep` | 118734-118736 | A tired member of the family who is in the own second home goes to a free bed there by free will, also without owning one there. |

## Orders

| Row | Based on |
|---|---|
| bed: set and reset owner | EA lets the family sleep there (`BedSleep.CanSleep`) |
| door: lock and unlock | EA does the same on the own resort |
| metal, gem and potion case (4), terrariums (2), insect cabinet, glass cover | EA's clothing pedestal asks for the property |
| scrap a painting, scrap and sell a sculpture | EA lets them paint and sell there |
| laundry (washer, dryer, line, hamper, clothes) | our judgement |
| alarm clock set and unset | our judgement |
| pet in or out, let a pet through | our judgement |
| nectar rack (4) | our judgement |
| bookshelf: open, add the family's books | our judgement |

Left out: owner of a charging station (own claim and scoring), WooHoo invitation, snack bowl, hay bale, small pet, pet meal, sleeping spot, stray, pumpkin, dragon.

## How

EA's own test is asked first. Only if it says no, and the thing stands in the actor's own second home, it is asked again while the family's home lot reads as that lot. Everything else EA asks (in use, full, his grey text) stays EA's. The test has no pause, so no other Sim sees the changed home, and it is put back in a `finally`. Elsewhere the cost is a few field reads after a no.

- **Beds.** `Sim.Bed` stays with the bed at home; the second bed knows its owner by its own field. EA's `ClaimOwnership` works per lot, so both can stand side by side. Partner sharing is as at home. Who leaves the family (divorce, moving out) loses the bed through EA's own listener, also after a load (`Bed.OnStartup`). `Bed.Dispose` would take the home bed too: repaired. A family that moves in keeps its beds.
- **Alarm.** EA's callback unsets every clock that is not on the home lot. Clocks in the second home ring and tomorrow's alarm is set.
- **Lock with names.** EA listens to the household of the lot only; the owning family is listened to as well.
- **Laundry.** Fresh clothes are noted at home too, as EA does for a laundromat.
- **Sale.** `SellProperty` and `ConvertToResort` first clear this family's bed owners, clocks and locks on that lot. A lock of somebody else stays. Moving in goes another way and clears nothing.
- **Sleep.** `BedSleepScoringFunction` gives every other bed 0 while the own bed is at home. For the order Sleep on a bed of the lot the Sim is on, it is asked as if he had no bed: EA's shipped 0.9 for a free bed instead of 0. A bed with a side of somebody else than him and his partner stays 0. Who is tired is EA's test. Naps and relaxing are unchanged, unless he owns a bed there.

Both switches ask the installed body first, so simler90's versions of the bed score and the laundry test keep working.

## Limits

- Undressing drops no clothes pile there (`SpawnClothingPile` asks for home), so there is only laundry that is carried in or lies there.
- A villa sold while another world is loaded keeps its locks and owners.
- The pet lock stays refused on owned lots (`Lot.IsOwned`), as EA has it.
- With `secondhomeorders` off again, a bed owner set earlier stays in EA's field; deleting that bed then clears the bed at home, as in EA's code.
- Nothing new goes into a save: owners, clocks, alarms and locks are EA's fields.

## Test

Queue `secondorders-1223`: `secondhomeorders-rows-force`, `-bed-force`, `-alarm-force`, `-lock-force`, `-sale-force`, `secondhomesleep-force`. A lot is made to look like the second home for one call. Rows ask each order on a thing anywhere in the world that offers it at home, with a house that is not theirs, a community lot and a Sim of another family as controls; the report names rows nothing in the world can show.

Save (2026-12-26): the hooks of this file keep no list enumerator while an alarm clock rings, so a save made meanwhile can write the ring that waits.
