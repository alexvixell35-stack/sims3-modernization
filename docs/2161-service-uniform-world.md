# 2161: service Sims without a uniform in Egypt, China and France (`svcuniformworld`)

Status (2026-12-19): built from code, default off, not yet run in game. Player report: the repairman does not show up in uniform in China.

## 1. Bug (decompiled `Sims3.Gameplay.Services.ServiceNPCSpecifications`)

- `ParseServiceNpcSpecifications` (run by the gameplay initializers at world start; `CollapseServices` drops it at shutdown) fills one `Uniforms` dictionary per NPC row: key -1 (`WorldName.Undefined`) holds the default outfits, then Egypt, France, China and FutureWorld.
- `SetLocaleSpecificOutfitMap` skips an Egypt, China or France row only when exactly one of its two outfit names is set (an XOR). A row with both names empty is stored as `{"", ""}`.
- `TryGetUniform` falls back to `Uniforms[-1]` only when the world key is missing. With the empty entry it reads an empty name and returns false, so `Service` gives the Sim no uniform and they keep their everyday clothes.
- In the shipped `ServiceNPCSpecifications` table these rows have default outfits and no Egypt, China or France outfits: Burglar, PizzaDelivery, Repairman, SocialWorkerChildProtection and the five Resort* rows. The Maid has none for France only. The Bartender has none for France either, but EA special-cases its vacation product version in `TryGetUniform`, so it is left alone.

## 2. Fix (`SvcUniformWorld.cs`, `SvcUniformWorldCore.cs`)

- Tuning `kSvcUniformWorld`, switch `svcuniformworld`, default off. No `hh` variant: only the outfit picked when a service Sim spawns changes.
- Data only, no method swap. At every world load finished (after the initializers parsed the table), with the switch on, each spec's Egypt, China and France entries with both names empty are removed (`SuwCore.Drop`), so EA's own `Uniforms[-1]` fallback applies. The Bartender is skipped; a spec without both default outfits is left alone (`SuwCore.HasDefault`).
- The table is read by reflection (`sServiceSpecifications`, the `Uniforms` field of the spec struct; the dictionary is a reference, so it is changed in place). Everything is checked before the first removal: on any surprise (field missing, table not parsed, an entry that is not `{male, female}`) nothing changes and one line goes to the applied log.
- Not changed: save data, Sims already spawned (they keep their outfit until they are dressed again), FutureWorld rows, half-filled rows.

## 3. Counters

11050 world entries removed, 11051 specs changed, 11052 surprises (nothing changed), 11053 errors. Reservation `fixes-11050` (11050-11099, 11054-11099 spare), `kCounterSlots` 11054.

## 4. Proof

- Offline: `node tools/selftest/svcuniformworld/run.ts` (rule checks, wiring by source text, six hand mutants all killed).
- In game (pending): in China (or Egypt, France), with the switch on, call a repairman; `svcuniformworld_removed` above 0 at load and the repairman arrives in the default repair uniform; switch off, everyday clothes.

## 5. Siblings

- `GetRobotUniform` reads the FutureWorld key (255197482), which is always stored; an empty name there falls back to a random robot outfit, so robots are fine.
- `TryGetUniform` in a FutureWorld world has the same shape (an empty FutureWorld row blocks the default), but there EA forces product version EP11 for the outfit key, so the default outfit would be looked up under the wrong pack; left as EA's, listed as a lead only.
