# 4405. Autonomy facts recomputed per Test in a pie build (piecachefacts, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `piecachefacts` (tuning `kPieCacheFacts`), default ON (performance, same
answers). Source `mods/ts3fixes/src/PieCacheFacts.cs`, check `Fixes.PieCacheFactsCheck run|result`.

## Cost

- [verified, decompiled `InteractionDefinition<TActor,TTarget,TInteraction>.Test`] every base Test calls
  `actor.Autonomy.UpdateCacheIfNeeded(target)`. Outside an autonomy search (`mUseCachedValues` false, always the case in
  a pie build) that runs the private `Autonomy.CacheValuesToOptimizeTestFunctions(target)`: on fire, baby coming, Neat,
  party guest, grouping situation, scuba, fire near the actor on the target's lot, tomb room, and the selected Sim's
  household list.
- A pie build tests every interaction of the clicked object, so these facts are recomputed once per Test with the same
  actor and target. EA's own searches (`FindBestSocial`, `ScoreInteractionsOnObjects`) compute them once and hold them.

## Fix

Two swaps, installed only when the switch is on at load:

- `GameObject.OnPick` (the synchronous click that builds and shows a pie menu) opens a scope and drops it when the click
  returns. Nested opens share it.
- `Autonomy.CacheValuesToOptimizeTestFunctions(obj)`: inside the scope, a recompute for the same `Autonomy` and the same
  target lot as its last one in that click is skipped; the fields still hold the values just computed. The first one per
  Autonomy, a different lot and every call outside a click run EA's method.

Only the target's lot enters the facts (`IsFireOnLot`), so the key is (Autonomy, lot). Nothing yields inside a pie build,
so the inputs cannot change between Tests except through a Test's own side effects, which EA's Tests do not have for
these facts. The probe checks the held facts against a fresh recompute.

Scope: the pie menu's actor (selectable Sims). Autonomy is untouched. Player-queued interactions are not touched.

## Counters

| Slot | Meaning |
|------|---------|
| 40050 | recompute skipped, NPC actor (pie actors are household Sims, so normally 0) |
| 40051 | recompute skipped, household or selected actor |
| 40052 | errors (the probe also adds facts that differ from a fresh recompute) |
| 40053 | would: switch off, a repeat recompute for the same actor and lot within one pie build |

## Proof status

Forced repro `piecachefacts-force`, queue `tools/harness/queues/force-piecachefacts-1222.json`. The agent calls
`Fixes.PieCacheFactsProbe(active Sim, NPC)`: EA's `GetAllInteractionsForActor` and the pie menu's Test of each pair inside
the click scope, then the nine facts compared with a fresh EA recompute. Off: `would` 40053 rises (BROKEN). On: `fixed`
40051 rises and mismatches are 0 (FIXED). Errors 40052 at 0. Built from code, not yet run in game.
