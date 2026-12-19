# 2217: cars that only travelled count as new (travelnewcar)

Status: built 2026-12-19 from decompiled code, default off, not yet run in game (travel A/B pending).

## 1. Report

After a trip to France and back the selected Sim has fresh "New Car Smell" (red car, minutes left) and a "new stuff"
looking moodlet, though nothing was bought.

## 2. Cause (car) [verified, decompiled]

- A trip packs the travellers and the household inventories: `GameStates.SwitchWorlds` -> `Bin.ExportHouseholdForTravel`.
- On the other side every packed object is created again: `InWorldState` (only while `GameStates.IsTravelling`) ->
  `GameStates.ImportTravellingHousehold` -> `Bin.ImportSim` / `Bin.ImportHouseholdInventories`; on the return
  `PostTravelingFixUp` does the same. The flag is cleared only after that (`PostTravelingFixUp`, `OnArrivalAtVacationWorld`).
- `CarOwnable.OnCreation` sets `TimeOfPurchase = SimClock.CurrentTime()`. `CarOwnable` exports nothing of its own
  (`ImportContent` only creates the chirp sound), so the purchase time is lost on every trip.
- `CarOwnable.IsNewCar` = purchase within `BuffNewCarSmell.DaysOfNewCarSmell` (4 days). `OnCarEntered` then adds New Car
  Smell (paused, unpaused while driving, `SittingInVehicle`), and `OnHandToolPlacement` adds the "New Car" topic. A car parked
  on the home lot does not travel and keeps its time; a car in a Sim's or the family inventory gets "new" twice per trip.

## 3. Fix

`travelnewcar` (non-household travellers) and `travelnewcarhh` (household, selected and unknown-scope Sims too), default off,
`TravelNewCar.cs`. `BuffManager.StoreBuffsForTravel` (already hooked by `BfxStoreHook`, docs/2041; it runs for each traveller
before the household is packed) records the age of each car in the traveller's and the family inventory, by car type in
packing order. A hook on `CarOwnable.OnCreation` gives a car created while `GameStates.IsTravelling` the oldest age of its
type back (`TimeOfPurchase = now - age`). A car bought before the trip keeps its remaining new-car days; a real purchase
(never during the travel import) and a car without a record stay EA's. No save, load or export hook. Records older than one
sim hour belong to an earlier trip and are dropped at the next record.

Counters 12050 recorded, 12051 restored, 12052 created during travel with no record, 12053 errors (block 12050-12099).
Check: `reflect_call Ts3Fixes.Fixes.TravelNewCarCheck` (household cars, how many count as new, Sims with New Car Smell and
New Stuff, counters). Repro: `travel-newcar` (tools/harness/repros.json).

## 4. New Stuff (lead, not fixed)

New Stuff (`SimUpdate`, `BuffNames.NewStuff`) counts objects on the home lot that carry a `ComeAndSeeComponent` of type
`AddedFromCatalog`, added only by `GameObject.OnHandToolPickup` with a created pickup type (and `Pool`). Travel does not pack
lot contents (`ExportHousehold(..., includeLotContents: false)`), and the component exports its remaining time with the
object, so no travel path that grants it was found in script. If it shows up in the A/B count, the native hand-tool
placement of a travelled object (pickup type "created") is the next place to look.

## 5. Not the cause

Our v0.3.5 switches that touch travel buffs only remove or skip: `travelbuffsideeffects` (+hh) skips Power Nap and Botinitus
removal side effects inside `StoreBuffsForTravel`; `inventorybuffsweep` (+hh) releases paused inventory buffs when the item is
gone; the buffgrid switches only draw the panel. None adds New Car Smell or New Stuff.
