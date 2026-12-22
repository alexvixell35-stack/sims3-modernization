# 5702: cooking tests repeat the same lot scans on every call (canmakefacts, cleanupwasher)

Status: built from code, default ON, **not yet run in game**. Switches `canmakefacts` (tuning `kCanMakeFacts`, counters 47830-47834) and `cleanupwasher` (tuning `kCleanUpWasher`, counters 47840-47843); slots 47830-47849 assigned by hand. Branch `fix/cookperf`, file `CookPerf.cs`.

## 1. canmakefacts [verified, decompiled]

- `Food.CanMake` (10 args) computes, on every call: the closest fridge (`GlobalFunctions.GetClosestObject<Fridge>`), `FoodProcessor.LotHasUsableFoodProcessor`, and `LotHasUsableCounter` / `Stove` / `Microwave` / `Grill` (one filtered `List` each). It passes them to the 13-arg overload, which reads them only under `checkForStovesCountersEtc`.
- Callers: the `SpecificTest` of every per-recipe definition (`Fridge_Have`, `Stove_Have`, `Microwave_Have`, `Grill_Have`, `FoodProcessor`, `TeppanyakiGrill`, `WoodFireOven`, `FutureFoodSynthesizer`). A fridge pie with ~40 recipes does ~240 lot scans and ~200 list allocations per click. The synthesizer and the store ovens pass `checkForStovesCountersEtc` false and still pay all of them.
- Not autonomy-hot: the autonomous food test has no chosen recipe and skips `CanMake`. It is a per-click and per-queue-start cost.

Fix: a swap of the 10-arg `CanMake`.
- `checkForStovesCountersEtc` false: the 13-arg overload is called with no scans (exactly EA's answer: it never reads them then).
- Otherwise the four lot facts are computed once per lot per sim tick, and the fridge / food processor fact once per Sim per tick (and only when no usable counter makes it moot). This is the pattern EA's own `Fridge_Have.AddInteractions` and `MiniFridge` use once per menu.

## 2. cleanupwasher [verified, decompiled]

`ServingContainer.ServingContainer_CleanUp.Definition.Test` runs for every dirty or spoiled dish, for every Sim, in every autonomy pass. After `CanCleanUpOrRecycleTest` it builds three filtered lists (`Dishwasher`, `Sink`, `FutureFoodSynthesizer`, `Lot.GetObjects<T>(Predicate)`) only to test `Count == 0`.

Fix: a swap of that `Test`. "The lot has a usable washer" (EA's three predicates) is computed once per lot per sim tick with an any-match walk and no `List`. With a washer the hook returns EA's other two tests (`CanCleanUpOrRecycleTest`, then `IsServiceableBySim`) in EA's order; without one it runs EA's own body, which also sets EA's greyed-out tooltip.

## 3. Where results differ from EA

Inside one sim tick the answers are EA's. An object added, broken, charred or freed during the same tick shows from the next tick (a staleness of under one tick). No EA tuning value changes.

## 4. Forced repros

`canmakefacts-force` and `cleanupwasher-force` (agent step `cookperf_force`), queues `tools/harness/queues/force-canmakefacts-1222.json` and `force-cleanupwasher-1222.json`. Each makes 20 calls in one tick (EA's `Food.CanMake` for the active Sim; EA's Clean Up test on a test serving) and checks that every answer is the same. Off: EA's scans on every call (would 20, memo 0, `verdict: BROKEN`). On: one fill and memo answers for the rest (`verdict: FIXED`). Errors 0. The time saved is not measured.

## 5. Not built from the same lead

`ServingContainer_CleanUp.DoCleanUp` runs the closest-dish search twice per pick-up step (loop top and the stage test in `UpdateLoop`). Removing it needs a swap of the yielding `DoCleanUp` body (saved-stack risk) for one search per dish during an active clean-up: not worth it. Siblings with the same "filtered list only for Count" shape in this area: `Food.cs` fridge `Length <= 0` and the `CommonMakeTest` fridge arrays of Stove / Grill / Microwave (arrays only, low); `Toilet.cs` / `Bathtub.cs` (arrays only). Follow-ups, not changed here.

Default ON (2026-12-22): performance with the same answers inside a tick (user rule for performance changes; the difference is stated above).
