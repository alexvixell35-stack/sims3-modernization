# 3021: prefvenuememo, one venue-reason answer per tuning in UpdatePreferredVenuesForSim

2026-12-22. Built from the decompiled code, not yet run in game. Switch `prefvenuememo` (tuning `kPrefVenueMemo`), **default ON** (exact: the same preferred venues as EA). Counters 31770-31779.

## 1. Cost

`MetaAutonomyManager.UpdatePreferredVenuesForSim(Sim)` runs on every trait added or removed (`TraitManager`), every skill added or removed (`SkillManager.InternalAddElement` / `RemoveElement`), a career start (`CareerManager`), `Sim.OnStartup` and festival season changes (`SeasonalLotMarker`, for every Sim). Each call walks every public meta object (community lots, rabbit holes, the home, work and gardening objects) and asks `Sim.HasReasonToGoToVenue(IMetaObject)`: EA's dive-lot rule for a dive lot, then `GetTuning(type)` and `HasReasonToGoToVenue(MetaAutonomyTuning)`, which loops the Sim's traits (`PairedListDictionary.ContainsKey`, linear), skills (`List.Contains`) and career. The tuning answer depends only on the Sim and the tuning, and many venues share one tuning (every lot or rabbit hole of one venue type).

## 2. Fix (exact)

A swap of `UpdatePreferredVenuesForSim`: inside one call the tuning answer is computed once per `MetaAutonomyTuning` (reference key) and reused for every venue of that tuning. Dive lots still run EA's `IMetaObject` overload per lot, because the dive rule reads the lot. `GetTuning` is called once per venue as in EA (it goes through `venuememo`'s memo when that is on). Venues are added and removed with EA's dictionary calls, in EA's order. `HasReasonToGoToVenue` reads traits, skills, occupation and motives and writes nothing, so the answers are EA's. On any exception the hook runs EA's method (same answers or EA's own exception). With the runtime switch off, and off the sim thread, EA's method runs.

Gameplay change: none (same preferred venues); less work per trait or skill change.

## 3. Not built: one deferred rebuild during Sim set-up

The lead's part (b) would skip the calls while a Sim is being set up and run one at the end. EA has no bracket for "being set up": the calls come from separate entry points (trait and skill adds, career start, `Sim.OnStartup`), and the readers (`MetaAutonomyTuning` venue score and intensity through `PreferredVenues.ContainsKey`) run in the Sim's autonomy whenever it runs, so a reader can see the list between a skipped call and the final one. Not proven safe, not built.

## 4. Counters and checks

- 31770 would (calls given to EA's method, runtime switch off), 31771 fixed (calls by the memo), 31772 errors, 31773 tuning answers reused, 31774 check mismatches, 31775-31779 spare.
- `PrefVenueMemoCheck run|result` (read-only): the memo's answers against EA's per-venue answer for every live Sim.
- Forced repro `prefvenuememo-force` (queue `tools/harness/queues/force-prefvenuememo-1222.json`): EA's method for 30 Sims, each Sim's preferred venues compared with EA's own per-venue answer. Off: EA's walks (would). On: memo walks (fixed), 0 differences, check SAME.
