# 3906: collectiblesdedup, adventure collectible gather without the O(n^2) Contains

2026-12-22. Built from the decompiled code, not yet run in game. Switch `collectiblesdedup` (tuning `kCollectiblesDedup`), **default ON** (performance; the same list in the same order as EA). Counters 37040-37047 (block `fixes-37040`).

(Doc 3905 was planned for `subwaytestcheap` and is not used: deferred, see the 12-22 report.)

## 1. Cost [verified, decompiled]

`Opportunity.CollectiblesForOpp` takes, for each required item of the opportunity, the world's metals, gems, rocks or insect jigs (`Queries.GetObjects`) and adds each one after `List.Contains` over everything gathered so far: O(n^2) in the world's collectibles, then EA's `IsObjectValidForAnAdventureCollectibleMaptag` filter. `MapTagManager` calls it for every opportunity of the active Sim at each map-tag reset (household switch, lot change, travel) and on opportunity add / remove. With a few hundred spawned rocks, gems and insects that is about 10^5 compares per opportunity on the sim thread, a hitch at map-tag reset.

## 2. Fix

A swap of `CollectiblesForOpp` gathers with a `Dictionary` membership set (first occurrence kept, query order kept; `GameObject` has reference equality, which is what `List.Contains` used) and then runs EA's filter unchanged. Buffers are per call (no shared state, safe if map-tag code re-enters). Off the sim thread and with the runtime switch off, EA's method runs.

## 3. Counters and checks

- 37040 would, 37041 fixed (lists built by the hook), 37042 errors, 37043 objects gathered, 37044 check mismatches, 37045-37047 spare.
- `CollectiblesCheck run|force|result`: `force` times EA's Contains loop against the set on the world's collectibles (same list), then calls `CollectiblesForOpp` 20 times for every opportunity of the active household and compares each answer with EA's body written out (mismatches must be 0).
- Forced repro `collectiblesdedup-force`, queue `tools/harness/queues/force-collectiblesdedup-1222.json`. Off: `verdict: BROKEN`. On: `verdict: FIXED`, 0 mismatches.

Unbounded worlds: cost now linear in the world's collectibles; nothing kept between calls.
