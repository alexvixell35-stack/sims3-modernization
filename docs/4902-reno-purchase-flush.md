# 4902. Renovation build/buy exit leaves the purchase state (renopurchaseflush, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `renopurchaseflush` (tuning `kRenoPurchaseFlush`), default ON. Source
`mods/ts3fixes/src/RenoPurchaseFlush.cs`, check `Fixes.RenoPurchaseFlushCheck run|result` (`RenoPurchaseFlushChecks.cs`).

## Bug

- [verified, decompiled `GameObject.OnHandToolPickupBase`, `Household.SetFamilyFunds`] During build/buy every catalog
  placement goes into GameObject's static `sNewPurchases` (flag `JustPurchased`), every moved object into
  `sObjectsPickedUpInBuildBuy`, and every family funds change into `sFundsDeltaInBuildBuy`.
- [verified, `LotManager.ExitBuildBuyMode`] The exit flushes them with `DepreciateNewPurchasesAndSendBoughtEvent`
  (InitialDepreciation, `kBoughtObject` / `kHighTechCollector` / opportunity events for the active household,
  home-value and funds events for the delta), which ends by nulling both lists and zeroing the delta. The call sits
  behind `else if (InteriorDesigner.ActiveRenovation == null)`: during an Interior Designer renovation of a client's lot
  EA skips it on purpose (no depreciation, no "bought" events for the client's objects). Nothing clears the statics in
  that branch; `EnterBuildBuyMode` does not reset them either.
- [verified] The renovation enters buy mode through the normal path (`InteriorDesigner.EnterRenovationMode` sets
  `ActiveRenovation`, then `GameStates.TransitionToBuyMode`), so its placements fill the same statics. A renovation may
  also draw on family funds past its budget (`kAllowPlayerToUseFamilyFundsToGoOverBudget`), which feeds the delta.
- Effect: at the player's next normal build/buy exit the client lot's new objects get `InitialDepreciation` (the client's
  lot loses value), the active household gets bought-object and high-tech-collector events (wishes, opportunity
  interactions) for objects it never bought, and the carried delta is reported as a home-value and funds change. Until then
  every `GameObject.Dispose` anywhere does a `List.Remove` on the stale list.
- Sibling: the Edit Town branch (`SendBoughtEventForEditTownMode`) does not clear them either (normally empty there, since
  `OnHandToolPickupBase` skips Edit Town; the funds delta still accumulates). The fix covers it the same way.

## Fix

A subscriber on EA's own `LotManager.ExitingBuildBuyMode` (raised at the end of `ExitBuildBuyMode`): whatever EA left in
the three statics is dropped without events, the way EA's own flush leaves them (null lists, zero delta). After EA's
normal flush they are already empty and the handler does nothing. No method swap; the handler goes in only when the
switch is on at load and is re-added on every world load.

- No overlap with `renoopdialog` (docs/4802, which swaps `ShowOpportunityDialog.Run` and `Renovation.PushPerformJob`) or
  with the swaps of `LotManager.ExitBuildBuyMode` (AutOffload, EnvBcProbes): this only listens to EA's exit event.
- Player orders: untouched. No EA tuning value changes.
- Unbounded worlds: three static fields; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 43020 | would: switch off at runtime, an exit left the purchase state for the next session |
| 43021 | fixed: dropped |
| 43022 | errors |
| 43023 | objects dropped from the stale purchase list |

## Proof status

Forced repro `renopurchaseflush-force`, queue `tools/harness/queues/force-renopurchaseflush-1222.json`. Each arm opens buy
mode on the home lot, seeds what a renovation session leaves (one lot object in `sNewPurchases`, a -123 funds delta) and
sets InteriorDesigner's private static `sActiveRenovation` to a stand-in Renovation (no lot, so BuildBuyModel's
`InteriorDesignerModel` answers null; the setter is bypassed, so no renovation handler runs). EA's real
`ExitBuildBuyMode` (buy_close) then takes the renovation branch. Off must leave the state (`would` 43020), on must drop it
(`fixed` 43021), errors 0. The stand-in is removed right after the exit and the cleanup drops what the off arm left.
Built from code, not yet run in game.
