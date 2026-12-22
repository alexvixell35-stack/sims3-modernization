# 4202: dispose the SimBuilders EA drops after CacheOutfit (simbuilderdispose)

2026-12-22. Built from decompiled code, not yet run in game. Switch `simbuilderdispose` (tuning `kSimBuilderDispose`, ON by
default, leak fix), file `mods/ts3fixes/src/SimBuilderDispose.cs`, counters 38830-38832, repro `simbuilderdispose-force`,
queue `tools/harness/queues/force-simbuilderdispose-1222.json`.

## Cause [verified, decompiled]

- `SimBuilder` holds a native builder (`ICASUtils.SimBuilderCreate`). It is freed only by `Dispose()` or by `~SimBuilder`,
  which runs `SimBuilderFree` on the GC finalizer thread.
- Three EA methods build an outfit in a local builder, call `CacheOutfit` and drop the builder without `Dispose`:
  - `BuffTransformation.BuffTransformationInstance.GenerateTransformOutfit` (every transform outfit bake; up to 3 per clothing
    spin of a transformed Sim, see the docs/596 note);
  - `OccultBaseClass.CreateUniform` (mummy, imaginary friend and overlay uniforms);
  - `Service.CreateSimDescriptionInternal` (each service NPC made from a uniform).
- EA's other builders (`OutfitUtils`, `SimDescription`, `SimDescriptionCore`, `OccultImaginaryFriend`) call `Dispose` when done,
  so the three are omissions, not design. The cached outfit is a resource key and does not need the builder.

## Fix

- While one of the three runs, a builder whose `CacheOutfit` instance name starts with that method's own prefix
  (`BuffTransformation.GenerateTransformOutfitInternal_`, `OccultManager.CreateOutfit_`, `Service_`) is noted. Long-lived
  builders (CASLogic `mBuilder`, `SimBuilderTask`, SimDescription's fix-data builder) use other names and are never touched.
- Each exit of such a method (also on an exception) disposes every noted builder on the sim thread. `CacheOutfit` is the last
  use of the builder in all three, so this is safe even when another task noted one while this one slept in
  `OutfitUtils.SetOutfit` (all three can yield there, before `CacheOutfit`). Depth and prefix are reset at world quit.
- `Dispose` is EA's own and idempotent. No gameplay change; the outfit results are the same.
- Left to EA (lead): `ResortMaintenance.FindSimForAssignment` and `SetWorkerOutfit` (they sleep between build and cache),
  `ThumbnailHelper` (8 builders, no Dispose), and the GeneticsPet / Genetics / SimDescriptionCore under-count; each needs its
  own check of where the builder ends.

## Hooks

`SimBuilder.CacheOutfit(string, ulong, bool)` (every 1-argument call goes through it; one compare when no scope is open),
`BuffTransformationInstance.GenerateTransformOutfit`, `OccultBaseClass.CreateUniform`, `Service.CreateSimDescriptionInternal`;
swapped only when on at load, all with stubs (swap-stack-audit rows).

## Counters

| slot | meaning |
|---|---|
| 38830 | builders disposed |
| 38831 | errors |
| 38832 | would: a builder left to the finalizer with the runtime switch off |

## Repro (forced)

`simbuilderdispose-force`: EA's own `OccultBaseClass.CreateUniform` with the EP1 adult male mummy uniform (the call
`OccultMummy` makes), counters around that one call, the returned outfit uncached again. Off: BROKEN (would 38832 up). On:
FIXED (fixed 38830 up). Errors 0. Needs World Adventures (EP1) for a valid uniform; without it the arm reads NOBUG.
