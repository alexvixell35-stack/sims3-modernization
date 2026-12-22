# 4203: one transform-outfit bake per clothing spin (transformbakeonce)

2026-12-22. Built from decompiled code, not yet run in game. Switch `transformbakeonce` (tuning `kTransformBakeOnce`, ON by
default, performance and logic improvement), file `mods/ts3fixes/src/TransformBakeOnce.cs`, counters 38820-38823, repro
`transformbakeonce-force`, queue `tools/harness/queues/force-transformbakeonce-1222.json`. Extends the docs/596 note.

## Cause [verified, decompiled Sim]

- A Sim with a transformation buff (`BuffManager.TransformBuffInst`: Greenified, Orangified, Purplified, Redified, Yellified,
  FeelingBlue / FeelingRed, InnerBeauty, FlightOfFelicity, stasis) has its outfit baked by
  `BuffTransformationInstance.GenerateTransformOutfit`: a `SimBuilder` build, `CacheOutfit`, and the release of the old
  Supernatural outfit.
- `Sim.GetCategoryAndIndexToUse` bakes whenever the asked category has an outfit. A spin by reason,
  `Sim.SwitchToOutfitWithSpin(reason)`, then bakes up to 3 times for one change:
  1. its own `GetCategoryAndIndexToUse` (the index is thrown away);
  2. the `GetCategoryAndIndexToUse` of the 5-argument overload;
  3. `SwitchOutfitHelper.Init(sim, category, index)` (the helper that does the spin).
- Only bake 3 is shown. Bake 1 even runs when the overload's trait, age or career test then refuses the change, so the worn
  Supernatural outfit is released and rebaked from a category the Sim never changes into (the docs/502 key hazard, lead A2).
- Triggers: route-time changes (GoingOutside, GoingOffLot, GoingToOutsideRoom), bed, shower, weather.

## Fix

- While a Sim runs either overload, the bake inside its `GetCategoryAndIndexToUse` is skipped. The category and index EA picks
  do not depend on the bake.
- The helper's `Init(sim, category, index)` clears the mark first, so bake 3 is EA's. Every other caller of
  `GetCategoryAndIndexToUse` (`SwitchOutfitHelper.Init` by reason or by reason and category, outfit swaps, load) is untouched.
- Per Sim: another Sim's spin, also one that runs while this one sleeps, is never affected. Overrides of
  `GenerateTransformOutfit` (FlightOfFelicity, StasisChamber) keep EA's behaviour.
- Differences from EA: two SimBuilder bakes less per transformed spin; a refused change no longer rebakes the transform outfit
  (the Sim keeps the one it wears). The Insane/Lunacy random category can still re-roll between EA's calls (docs/596).
- Not done (lead): skipping the bake of `Init` by reason when it then finds no change (`mNoChange`).

## Hooks

`BuffTransformationInstance.GenerateTransformOutfit`, `Sim.GetCategoryAndIndexToUse`, `Sim.SwitchToOutfitWithSpin(reason)`,
`Sim.SwitchToOutfitWithSpin(reason, category, bool, bool, bool)`, `SwitchOutfitHelper.Init(Sim, OutfitCategories, int)`
(stacked on OutfitMissing's hook); swapped only when on at load, all with stubs (swap-stack-audit rows).

## Counters

| slot | meaning |
|---|---|
| 38820 | bake skipped (NPC) |
| 38821 | bake skipped (household or selected Sim) |
| 38822 | errors |
| 38823 | would: the extra bake ran with the runtime switch off |

## Repro (forced)

`transformbakeonce-force`: an NPC gets EA's Greenified buff and is marked as inside a spin by reason (the mark the overload
hooks set); EA's own `GetCategoryAndIndexToUse(Force, Everyday)` runs synchronously (no spin). Off: BROKEN (would 38823 up).
On: FIXED (fixed 38820 up). Errors 0. The buff is removed in cleanup. The overload hooks themselves show in natural play
(any transformed Sim walking outside).
