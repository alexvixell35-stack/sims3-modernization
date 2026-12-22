# 4303. Location merchants stack go-to-lot pushes (merchantgolot, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `merchantgolot` (tuning `kMerchantGoLot`), default ON as a logic
improvement. Source `mods/ts3fixes/src/MerchantGoLot.cs`, check `Fixes.MerchantGoLotCheck run|result` (`MerchantGoLotChecks.cs`).

## Cause

- [verified, decompiled `RoleLocationMerchant.SimulateRole`] While a location merchant (consignment, pet-store or
  potion-shop register role) is off its lot, every `RoleManagerTask` pass (30 sim-min) calls
  `InteractionQueue.Add(GoToLotThatSatisfiesMyRole)` and `RoleGivingObject.PushRoleStartingInteraction`.
- [verified, decompiled `InteractionQueue`] `Add` -> `AddInteraction` -> `InsertInteraction` has no duplicate test; only
  `AddAfterCheckingForDuplicates` has one.
- So a trip longer than 30 min, or a merchant stuck off its lot, stacks one more copy per pass. Each extra copy runs after the
  Sim arrives and then fails its Test there. A Sim that stays stuck grows its queue every pass; EA resets a Sim at 200 entries.
- The role-start push is safe: every `PushRoleStartingInteraction` (ShoppingRegister, HobbyShopRegister, BaristaBar, ...)
  uses `AddAfterCheckingForDuplicates`. The sibling roles (Proprietor, CafeteriaWaiter, BaristaBarTender, Bouncer) make only
  that push, so RoleLocationMerchant is the one role with the unguarded Add [verified, decompiled].

## Fix

A wrap of `RoleLocationMerchant.SimulateRole`: when EA's own condition for the Add holds and the merchant's queue already has
a `GoToLotThatSatisfiesMyRole` (EA's `InteractionQueue.HasInteractionOfType`, which includes the running one), the pass skips
the second Add and still makes EA's role-start push. Otherwise EA's body runs as is. Role Sims only; no player order is touched.

Relation to `rolerepush` (docs/994, PR #926, not merged): that switch refuses a role push whose route has failed twice, from
the InteractionQueue insert hook of its own branch. This one stops a second copy of a push that is still queued. The trigger
and hook differ, so this stands alone and the two stack; folding it into rolerepush would tie it to that unmerged branch.

## Counters

| Slot | Meaning |
|------|---------|
| 39430 | second GoToLotThatSatisfiesMyRole Add skipped |
| 39431 | would (runtime switch off) |
| 39432 | errors (EA's body ran) |

## Proof status

Forced repro `merchantgolot-force`, queue `tools/harness/queues/force-merchantgolot-1222.json`. The agent step
`merchantgolot_force` takes an active location-merchant role and places its Sim on another community lot if it stands on its
own. It then calls EA's `SimulateRole(30)` twice, synchronously. Off arm: 2 copies queued and `would` 39431. On arm: 1 copy and
`fixed` 39430. Errors 0. The repro needs a world with such a role; without one it fails as NOCASE. Built from code, not yet run
in game.
