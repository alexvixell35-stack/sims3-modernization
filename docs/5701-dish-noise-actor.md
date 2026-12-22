# 5701: a Heavy Sleeper's dishwasher run makes no noise (dishnoiseactor)

Status: built from code, default ON, **not yet run in game**. Switch `dishnoiseactor`, tuning `kDishNoiseActor`. Counters 47810-47812 (slots 47810-47819 assigned by hand). Branch `fix/dishnoiseactor`.

## 1. EA code [verified, decompiled]

- `Dishwasher.StartDishwasher(s)` and `DebugForceRunDishwasher(s)` call `CreateDiswasherNoiseBroadcaster(s)` with the Sim who loads the dishwasher.
- `CreateDiswasherNoiseBroadcaster` makes the noise `ReactionBroadcaster` (normal or loud params by `WasherVolume`, callback `ReactToDisturbance.NoiseBroadcastCallback`) only if the washer is not silent, not upgraded silent, **and the loader has neither the Heavy Sleeper trait nor the Turbo Sleep buff**.
- The loader is awake. `NoiseBroadcastCallback` already skips each reacting Sim that is a Heavy Sleeper or has Turbo Sleep. The actor test is the per-Sim test put on the wrong Sim.

In play: when a Heavy Sleeper loads the dishwasher at night the light sleepers are never woken; when anyone else loads it they are. The run also gives no awake "noise" thought and no pet bark trigger (`IsBarkable` stays true but the broadcaster is missing).

Sibling sweep: `grep -B4 'new ReactionBroadcaster'` with HeavySleeper / TurboSleep over the whole decompiled tree gives one hit, this one.

## 2. Fix

One swap of `Dishwasher.CreateDiswasherNoiseBroadcaster` (installed only when the switch is on at load). When the washer is not silent and only the loader's sleep trait or buff stops EA, the hook makes the broadcaster with EA's own line (same params, same callback). The volume and silent-upgrade tests stay; every other call runs EA's body. No EA tuning value changes.

Counters: 47810 would (runtime switch off), 47811 made, 47812 errors. Check: `DishNoiseActorCheck run|result`.

## 3. Where results differ from EA

A dishwasher loaded by a Heavy Sleeper or a Turbo Sleep Sim now disturbs light sleepers and gives the noise thought, as it does for every other loader. Heavy Sleeper and Turbo Sleep Sims who hear it are still not woken (EA's callback).

## 4. Forced repro

`dishnoiseactor-force` (agent step `dishnoiseactor_force`), queue `tools/harness/queues/force-dishnoiseactor-1222.json`: buy a dishwasher, give the active Sim EA's Turbo Sleep buff (Heavy Sleeper if refused), EA's `DebugForceRunDishwasher` with that Sim, read the broadcaster field, end the cycle with EA's `DishwasherFinishedCallback`. Off: no broadcaster (`verdict: BROKEN`, would up). On: broadcaster made (`verdict: FIXED`, made up). Errors 0.

## 5. Other cooking leads checked with this one (not built)

- Restaurant meal motive fill for vampire children and teens (`RestaurantInteraction.IncrementHunger` reads `VampireThirst` with no age test and writes by the payer's age): the bug is real [verified], but the method lives on the generic `RestaurantInteraction<TInteraction>` (closed as `EatHere` and `GetDrinks`). The project has no proven body swap on a generic type's method (savedstacks' remap also skips generic types, docs/1021), and EA's end-of-meal `SetMax` already fills the right motive unless the meal is cancelled in its cancellable window. Not built: crash risk of an untested swap kind for a low-impact fix.
- `Food.RouteToFreeSurface` `continue` without setting the loop flag: dead code. `RouteToSurface` already returns false when the counter is in use, and there is no yield between that test and the second `InUse` read, so the `continue` branch cannot run.

Default ON (2026-12-22): EA's evident intent (the sleep tests belong to the Sims who hear the noise).
