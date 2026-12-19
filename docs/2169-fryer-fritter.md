# 2169: Vegas deep fryer: one ice cream fritter rewrites every other fryer's plate (fryerfritter)

Status (2026-12-19): static + decompiled (ilspycmd-checked), built, **not run in game**. Switches `fryerfritter` / `fryerfritterhh`, both default off. Code: `mods/ts3fixes/src/FryerFritter.cs`, rule `FryerFritterCore.cs`, self-check `tools/selftest/fryerfritter`.

## 1. The EA bug

- `DeepFryerVegas.OnStartup` adds six global `EventTracker` listeners (no Sim, no target), one of them `OnFritterGotIceCream` for the custom event 287454023.
- `IceCreamMaker+MakeDeepFriedIceCreamFritter.Run` sends that event from its animation event (target: the deep fryer closest to the ice cream maker). Before that it puts the cook on the use list of the plate it carries (the fryer's `mFoodContainer`).
- `OnFritterGotIceCream` has no `e.TargetObject == this` test (`OnDeepFry` and every `IceCreamMaker` handler have one). So it runs on every deep fryer loaded in the world: each one destroys the food on its last plate and creates a Fried Ice Cream Fritter there. `mFoodContainer` is never cleared after serving, so that plate can be on another lot, in a Sim's hands or half eaten.
- A fryer that never served has `mFoodContainer == null`: the cast throws, and `EventTracker.ProcessEvent` silently drops that fryer's listener for the session. Later fritters cooked at that fryer never get their ice cream.
- Also seen, not changed: the six listeners and the two `World` event handlers are never removed in `Dispose` / `Destroy` (a deleted fryer keeps listening until the world unloads). `OnGetIceCreamFlavor` also has no target test, so every fryer takes the flavor of the last cone made anywhere.

## 2. Fix

The handler runs EA's body only on the fryer whose plate has the cook on its use list (the plate being filled). Fryers with another plate or no plate are left alone; the listener stays (`ListenerAction.Keep`, EA's answer for a handled event). The event's target is not used: it is the fryer closest to the ice cream maker, not always the one that cooked. If the event names no Sim, or anything throws, EA's handler runs as is.

The Store type is looked up by name (`B13StoreType`), so the package loads when `DeepFryerVegas` is absent; the patch is then skipped and logged.

`fryerfritterhh`: a fryer on the active household's lot is left alone only with both switches on.

With one fryer in the world the result is EA's.

## 3. Counters (fixes-11250, reserved by hand)

| slot | meaning |
|---|---|
| 11250 | other fryers left alone |
| 11251 | the same seen with the switch off (EA would rewrite that plate or throw) |
| 11252 | errors (EA ran) |
| 11253 | EA as is: the event named no Sim |

## 4. Repro (not run)

Two Vegas deep fryers loaded (one on the home lot, one on a community lot, or two on one lot) and an ice cream maker within range of one of them. Fry something at fryer A and serve it. At fryer B, start Deep Fried Ice Cream Fritter, so the cook takes the plate to the ice cream maker. Off: A's served plate turns into a fritter and 11251 counts. On (with `fryerfritterhh` for the home lot): A's plate keeps its food, 11250 counts, B's plate becomes the fritter. Also a fryer that never served: off, its fritters made later never get the ice cream; on, they do.

## 5. Mod overlap

None known. Not copied from NRaas, simler90 or any third-party mod.
