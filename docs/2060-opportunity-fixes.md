# 2060: two Sims with the same item-collecting opportunity share one required-items record (oppshareditems)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). Built, not run in game.

Switch (default on, `oppshareditemshh` twin on, EA bug so household Sims too): `oppshareditems`. Code: `mods/ts3fixes/src/OppFix1215.cs`, rules in
`OppFix1215Core.cs`, self-check `tools/selftest/oppfix1215`, status op `OppFix1215Check`. No counters, nothing saved.

1. **oppshareditems** [verified]. An accepted `Opportunity` keeps `mSharedData`, the static opportunity's `OpportunitySharedData` (set in `Opportunity.PersistPostLoad`, the constructor and `Clone`). `OpportunityManager.SetupTargetItemsRequired` rolls `mTargetInteractionNumberItemsRequired` into the shared `RequiredItem` objects, `Opportunity.NumValidTurnInItemsInInventory` caches `mNumItemsCollected` there, and `SetTargetInteractionNumberItemsRequired` (import) writes the saved counts back. Two Sims with the same item-collecting opportunity overwrite each other's required count and progress, and so does the static data itself. Hooks give the opportunity its own shallow copy of the `OpportunitySharedData` with its own `RequiredItem` copies before `SetupTargetItemsRequired`, before the import write, and after `PersistPostLoad` (a load shares again). What reads the shared object by reference (grep over the decompile): nothing keys on it; `Phone` / `ChallengeDelegateFunctions` read fields, `Sim.cs` tests it for null, the item test delegates get the opportunity's own `RequiredItem` through `Pair<Opportunity, RequiredItem>`, subclasses' `Clone` pass `mSharedData` on. The `RequiredItem` list lives on `SharedData`, so the copy has to include the shared object anyway; copying all of it (not only the list) keeps every reader consistent.

## Proof
Forced repro `oppshareditems-force`, queue `tools/harness/queues/force-pr1138-1221.json`. The agent step `oppshareditems_force` clones one
item-collecting opportunity twice and runs EA's `SetTargetInteractionNumberItemsRequired` (3, then 5) with the switch off, then on.
Counters 23920-23923: would (switch off, EA's shared data kept), own data given (NPC), own data given (household Sim), errors.
`OppFix1215Check("result")` writes one line to ts3native.log. Built from code, not yet run in game.
