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
- Counters 13600 items let through that EA greyed out, 13601 items greyed out that EA let through, 13602 errors,
  14490 would (switch off, EA's answer differs from the fixed one).

## Proof status and forced repro (not run yet)

Forced repro `renobudgetsign-force`, queue `tools/harness/queues/force-renobudgetsign-1221.json`. The agent step
`renobudgetsign_force` builds a test-only `Renovation` with 1000 budget left and asks EA's `CouldChangeBalance` about an
item that budget plus the family funds just cover. Off: false and `renobudgetsign_would` (14490) counts. On: true and
`renobudgetsign_fixed` (13600) counts. Errors (13602) stay 0. Built from code, not yet run in game.
In play: take an Architect gig, spend most of the budget, and look at a family-inventory item worth more than the rest.

## Overlap

`designerfunds` (docs/2047, `MoneyFix1214.cs`, released and on by default) hooks the same `CouldChangeBalance` and already
corrects this case. With it on, EA's wrong answer never shows: runs r22-h and r86-low26c read True and `would` 0 in the off
arm. The forced repro therefore turns `designerfunds` off in both arms and on again at the end.

The two rules differ once the budget is overspent. `ChangeBalance` has then already taken the overspend from the family funds
(`mDebitToFamilyFunds`); `designerfunds` counts it once, the rule here counts it twice. Example: balance -500, debit -500,
funds 550, item 100: the family can pay, `designerfunds` and EA say yes, the rule here says no.
