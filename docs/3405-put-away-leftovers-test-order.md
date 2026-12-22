# 3405. Put Away Leftovers queries the lot before its cheap checks (lotscanorder)

2026-12-22. Built from the decompiled code, not run in game yet. Switch `lotscanorder` (tuning `kLotScanOrder`), default ON. Counters 34050-34052 (block 34050-34059). Code: `mods/ts3fixes/src/LotScanOrder.cs`. Lead: perf, "whole-lot scans before cheap tests".

## 1. Cause [verified, decompiled]

Autonomy and the pie menu run `ServingContainer.PutAwayLeftovers.Definition.Test` for every plate and platter on the lot. The test is a chain of checks that all must pass, in this order:

1. The plate is not on a picnic blanket or a bake-sale table.
2. There is a fridge on the plate's lot: `LotCurrent.GetObjects<Fridge>()`, a query of the lot's objects that allocates an array.
3. A cake must be started or spoiled.
4. `IsServiceableBySim`.
5. `CanContainerBePutAway`: not in use, cooking done, food left, not spoiled, and served for cakes.

None of the checks writes state, and EA sets no tooltip in this test. Because the lot query comes second, every empty plate and finished platter pays for it on every pass, and those are the common case after a meal.

## 2. Fix

A swap of `Definition.Test`, installed only when the switch is on at load. The hook runs checks 1, 3, 4 and 5 first. When one of them fails, it answers false, which is EA's answer. When all pass, EA's body runs unchanged, including the fridge query. The result is the same in every case; only the query is skipped.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34050 | would: fridge queries a cheap check would skip, runtime switch off |
| 34051 | fridge queries skipped |
| 34052 | errors (EA's body ran) |

## 4. Repro

`lotscanorder-force` (queue `force-lotscanorder-1222`), agent step `lotscanorder_force`. The step makes a group meal with 0 servings next to the active Sim and runs the test for that Sim through a delegate on EA's method. Then it destroys the meal. The test answers false in both arms.

- Off arm: would +1, `verdict: BROKEN`.
- On arm: fixed +1, `verdict: FIXED`.

## 5. Other sites of the lead, not changed

| Site | Why not changed |
|---|---|
| `ServingContainer_CleanUp`, `Hamper.DoLaundry` | They test `IsServiceableBySim` after the lot scan. It fails only for a service Sim on duty, and the scan stops at the first non-empty query, since a dishwasher or sink is on nearly every lot. Moving it gains nothing measurable. |
| `PetFood`, pet food source | The cat/dog test already runs first. |
| `ToyBoxToy`, `WashingMachine` | The only later test is `IsServiceableBySim`, as above. |
| `StuffedAnimal` | The scan is already last. |

## 6. Overlap

`fridgeskip` (docs/895) swaps `Fridge.RouteToOpen` and `putawaydestroy` (FoodData.cs) changes Run, not the test. No other switch swaps this test. NRaas and simler90 were not checked.
