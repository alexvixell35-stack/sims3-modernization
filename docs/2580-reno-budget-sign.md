# 2580. Architect renovation over-budget test sign (renobudgetsign, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `renobudgetsign` (tuning `kRenoBudgetSign`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/RenoBudgetSign.cs`, rule `RenoBudgetSignCore.cs`, offline
self-check `tools/selftest/renobudgetsign`, agent check `Fixes.RenoBudgetSignCheck`.

## What EA does

- [verified, decompiled `InteriorDesigner.Renovation`] `FireModelUpdated` runs after every balance change and calls
  `CouldChangeBalance(-item.Value)` for each item of the shared family inventory. An item that fails is reserved
  (`SetInUse`, greyed out), one that passes again is released.
- [verified] `CouldChangeBalance(delta)`: true when `mBalance + delta >= 0`; else, when
  `kAllowPlayerToUseFamilyFundsToGoOverBudget` (True in code and shipped tuning), true when
  `FamilyFunds + (delta - mBalance) >= 0`.
- [verified] every other place in the class adds the balance: `AvailableFunds` and the build/buy funds query
  (`World_FamilyFundsQueryAvailableEventHandler`) return `mBalance + FamilyFunds`; `ChangeBalance` charges the family the
  overrun `mBalance + delta`.
- So with budget left B and an owned item worth V > B, EA needs funds >= V + B, where its own catalog rule and charge path
  need V - B. Example: B 1,000, painting 1,500, funds 2,000: greyed out, though the catalog would let the player buy a new
  1,500 item. With the budget already overspent (B < 0) the test is too lenient instead.

## Fix

A swap of `Renovation.CouldChangeBalance` (method-body swap with an original stub). With the switch on, the result is EA's
own sum: `mBalance + delta >= 0`, or (family funds allowed) `mBalance + FamilyFunds + delta >= 0`, the same rule as
`AvailableFunds`. EA's values are read at use; no tuning value changes; the family-funds gate stays.

- Scope: the Architect (interior designer) active career's renovation money UI, every household. Nothing is teleported,
  faked or saved differently.
- The hook goes in only when the switch is on at load.
- Counters 13600 items let through that EA greyed out, 13601 items greyed out that EA let through, 13602 errors.

## Proof status and forced repro (not run yet)

Reflection on a live `Renovation` (or an uninitialised instance): set `mBalance` 1000 with a Sim whose family funds are
2000 and call `CouldChangeBalance(-1500)`: off false, on true (counter 13600). Then `mBalance` -200, funds 0,
delta -100: off true, on false (counter 13601). In play: take an Architect gig, spend most of the budget, and look at a
family-inventory item worth more than the rest of the budget.

## Overlap

None in the repo (switches, docs, leads); `designercookmetric` touches another member of the class.
