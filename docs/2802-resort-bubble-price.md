# 2802. Resort thought-bubble alarm: skip the expense scan whose price it drops (`resortbubbleprice`)

2026-12-22. Built from decompiled code, offline checks only, NOT RUN in game. Switch `resortbubbleprice`
(tuning `kResortBubblePrice`), **default ON** (exact performance fix: same results as EA). Counters 30120-30122.

## Cause [verified, decompiled Sims3.Gameplay.Controllers.ResortManager]
- The static `ThoughtBubbleCheck` alarm (every 10-30 sim-minutes) calls `ThoughtBubbleFeedbackAlarmCallback` for
  every resort. It returns at once unless `mOwnerLot.IsControllable` (the active household owns the venue).
- For an owned resort it starts with `expenses = GetExpenses()`, sums the staffed objects' `MoonlightingAdjustment`
  and calls `GetPricePerRoom(expenses - moonlighting, maxOccupancy)`. The result is dropped, and nothing else in the
  callback reads `expenses`.
- `GetExpenses()` scans the lot's `IResortScoreObject`s and reads every object's `UpkeepCost` and staffed
  `EmployeeCost`, plus the maintenance wages: 1 of the callback's 7 lot scans, feeding nothing.

## Fix
`ResortBubblePrice.cs` swaps two methods:
- `ThoughtBubbleFeedbackAlarmCallback`, as a wrapper that marks its manager while EA's body runs;
- `ResortManager.GetExpenses()` (the no-argument overload): its first call for the marked manager returns 0 without
  the scan. Every other caller (Refresh, GetProfit, the expense dialog via the list overload) is EA's path.

### Why it is exact
- The value only feeds `GetPricePerRoom`, a pure division whose result EA drops.
- The skipped getters write nothing: `UpkeepCost` (tuning arrays by quality, food type, drink, chlorine, hot tub),
  `EmployeeCost` and `AdjustUpkeepForMoonlightStaffing` / `GetShiftMoonlightedPercent` (reads of the shifts and the
  moonlighting map, whose three keys `ResetMoonlightingData` always writes), `kMaintenanceWages` times
  `mMaintenaceWorkers`.
- [inferred] The only difference would be an exception inside that scan (an object quality outside its tuning array,
  a corrupt save): EA's callback would then end before its bubbles. The same scan runs in every `Refresh` and
  `GetProfit`, so such a save already fails there.
- The staffed `MoonlightingAdjustment` sum stays: it is inline in EA's callback, and skipping it would need a copy of
  the whole callback.

Household rule: nothing about any Sim changes; applies to all Sims.

## Documented only: the missing price bubble
EA meant a "bargain / too expensive" guest bubble: `GetCurrentOccupancy` yields a `PriceFeedback` (Bargain, Fair,
Expensive) and the callback computes the price, but no bubble reads it, and no icon pair for it is named in the code.
Adding one would be new content, not a fix.

## Siblings
A grep over EA's gameplay code for a dropped call to the resort price, expense or occupancy getters finds only
this one site. Lead (not fixed, leads file A3): `ResortStaffedObjectComponent.MoonlightingUpdate` computes the current
shift and drops it (one cheap call).

## Counters and repro
- 30120 GetExpenses scans saved (on), 30121 would save (runtime switch off), 30122 errors.
- Repro `resortbubbleprice-force` (queue `tools/harness/queues/force-resortbubbleprice-1222.json`, save Baseline-IP-Spring):
  setup gives the active household a resort with EA's `PurchaseVenue(lot, forFree: true)` when it owns none (undo
  removes the property). Per arm the agent step `resortbubbleprice_force` calls EA's callback 5 times and checks
  EA's ResortData (expenses, price, occupancy, revenue) is unchanged. Off: `verdict: BROKEN` (would up).
  On: `verdict: FIXED` (saved up). Errors 0.

## Unbounded worlds
One remembered manager while the callback runs; nothing per world is stored.
