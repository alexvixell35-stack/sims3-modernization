# 2526: an unusable broom no longer hides the cars (`broompickusable`)

2026-12-21. Built from decompiled code. NOT RUN in game. Switch `broompickusable` (tuning `kBroomPickUsable`), default ON because it restores EA's intended behavior. Counters 13330-13332 (13333-13339 spare). Code: `mods/ts3fixes/src/BroomPickUsable.cs`, check `BroomPickUsableChecks.cs`.

## Cause

- [verified, decompiled `Sim.GetBroomOrMostExpensiveUsableVehicle`] When the list holds any `MagicBroom`, the method keeps only the brooms. It then tests each one: boats, bikes (`bAllowBikes` false also rejects brooms), UFOs, and `CanUseVehicleRightNow(item, testOwnerLot: true, ...)` (age, owner lot, `PendingUse`, `InteractionsDisabled`). It returns the most expensive one that passes.
- If no broom passes, the answer is null. The cars and bikes in the same list are never tested.
- [verified] Callers: `GetOwnedAndUsableVehicle` (the inventory list) and `GetMostExpensiveUsableParkedVehicle` (parking spaces, bike racks and `BroomStand.ReservedBroom`). A null answer makes `GetVehicle` call a taxi.
- Cases that leave no usable broom: a child's training broom (`ChildMagicBroom`, child age only) for a teen or adult; a broom another Sim just took (`PendingUse`); any broom on a no-bikes ask (carrying a child, group trips, travel), where `bAllowBikes` is false and every broom fails.

Effect [inferred from code]: a household with a car on the driveway and a training broom on a broom stand sends its adults out by taxi. A Sim with a broom and a car in the inventory who carries a toddler also takes a taxi.

## Fix

- A swap of `GetBroomOrMostExpensiveUsableVehicle`: run EA's method; when it answers null and the list held at least one broom and at least one other vehicle, run EA's method again on the list without the brooms (order kept).
- A usable broom still wins first, as EA meant. The second pass is EA's own pick: the most expensive usable vehicle, with EA's tests and EA's `PendingUse` marking.
- It never redirects a player order: the order is still a trip; the Sim drives its own vehicle instead of taking a taxi.
- It applies to all Sims. The hook goes in only when the switch is on at load.

## Proof status

Forced repro `broompickusable-force`, queue `tools/harness/queues/force-broompickusable-1221.json` (Baseline-BP-Spring).
Built 2026-12-21 from code, not yet run in game. The agent step `broompickusable_force` gives an NPC adult's lot EA's
hidden broom and a usable van, then runs EA's pick with no bikes allowed. Off: no vehicle (a taxi), counter 14100 (would)
+1. On: the van, 13330 (fixed) +1, 13332 (errors) stays 0. `BroomPickUsableCheck("result")` logs the counter line.
Natural check: "Visit Community Lot" from a lot with a child's broom and a car, car or taxi.

## Overlap

- Not the same bug as `vehpick` (#922, docs/984 §3), which fixes the preferred-vehicle branch of `GetOwnedAndUsableVehicle`; the two hooks are on different methods and chain cleanly.
- simler90's core mod calls EA's method unchanged. NRaas SimEx has its own copy of the method, which this hook does not reach.
