# 938. Autonomy: one throwing pair empties a search; cost probe

2026-12-04, corrected 2026-12-27 (§2). Static (decompiled 1.67 scripts, grep-pointed reads only), the existing run data (1,179
phase logs, ~98k stall-watch script stacks, the docs/970 script-error buckets over 1,195 runs) and forced tests in game. Switches in
`mods/ts3fixes/src/AutGuard.cs` (+ `AutGuardCore.cs`, self-check `tools/selftest/autguard`), counters 6061-6092, all default
off. Builds on docs/59 (call graph), docs/75 and docs/97 (where scoring time goes) and the memos already built from them
(`autroommemo`, `venuememo`, `hoursmemo`, `autonomyfailcooldown`, `objfailmemo`, `reachcache`). Those are not redone here.

Tags: [verified] = read in the decompiled code; [measured] = counted in run data; [inferred] = reasoning, not checked live.

## 1. What the existing data says

- **Autonomy is a steady cost, not a hitch source.** 117 of 98,044 stall-watch script stacks (0.12%) have an autonomy frame,
  and 51 of those are `Autonomy.FindAllScoringFunctions` at startup (reflection over every type), 15 meta tuning load
  [measured]. Inside play the few autonomy stall stacks sit in the meta venue path (`Lot.GetMetaAutonomyVenueType` 9,
  `GetTuning` 8), already covered by `venuememo`. This repeats docs/97 §1 with 20x more data.
- **No autonomy exception reaches ErrorTrap in our runs.** None of the 11 docs/970 buckets is in the scoring path
  [measured]. Throws that EA's local loop catches are silent, so the data cannot say how often they happen: §3 `autprof`
  counts them.
- **Per-Sim ms and cost per definition type are not in any log.** The managed sample sets docs/75 and docs/277 used are not
  on this machine (one 900-sample file). §3 adds the probe; §4 has its numbers.

## 2. The EA bug in the search's error handling

**One throwing pair ends the whole search outside the local commodity maps.** [verified] Only
`Autonomy.ScoreInteractionsForCommodity` catches a pair's exception (it then removes the pair from that map). The meta
phase (`ScoreInteractionsForMetaObject`, the GoHome / StayHome / GoOutToYard trio), situation pairs, solo pairs, the pick
(`AssignProbabilitiesAndChooseInteraction` -> `CreateInstance`) and the push have no handler, so the exception leaves
`RunAutonomy` with the local candidates already scored: the Sim picks nothing. A pair that throws every time does so on every
search.

**The other Sims are not affected.** `AutonomyManager.Simulate` runs every Sim's search in one task, and its only handler catches
`ResetException` outside the loop. An earlier version of this document said that any other exception ends that task for the
session. That is wrong: the game runs the task again on the next tick. [measured 2026-12-27, no NRaas ErrorTrap and no core mod
loaded, no guard] One exception was thrown inside the game's own manager search:

| Task | After the exception |
|---|---|
| `AutonomyManager` | 237 more searches in the next 20 seconds |
| `SimUpdate` (one Sim) | its loop went on |
| `TrafficManager.UpdateTrafficTask` | its loop went on |

A plain `Sims3.SimIFace.Task` does the same (`FinalizerTask`, 2026-12-26). So a task loop without a handler for other exceptions
needs no guard. The guards for these loops that this branch had (`autmgrguard`, `taskloopguard`, `taskloopsim`) are removed.

## 3. Switches

| Switch | Scope | What it does |
|---|---|---|
| `autpairguard` | NPCs (`IsPlayerSim` false) | In the shared pair hook (`ArmPairHook`, `CalculateScoreAndAddToCandidates`): a pair's exception is caught; (actor, pair) goes into a throw memo (by reference, cap 2048; when full, entries whose actor or target is gone are pruned first); later calls by that actor return at once. Every other Sim keeps scoring the pair and the lot's map keeps it: EA's local catch, which removes the pair from the lot's map for every Sim after one Sim's test threw (often actor-specific state), no longer runs for guarded actors. Entries with a destroyed target are dropped; wiped at world quit. Out of scope the exception goes on to EA's handling unchanged (whole-lot removal in the local loop, an aborted search elsewhere). |
| `autpairguardhh` | household and selected Sims too | the same; their candidate set differs from EA's only by pairs that would have thrown |
| `autprof` | read only | per manager search: sim-thread us and pairs offered by class (player / NPC), searches that yielded counted apart; every 4th pair timed per definition type; EA's caught local throws (`RemoveInteractionForObject` inside a manager search); the pick per search by definition type and class. `Fixes.AutProfReport("dump" / "reset")`. |

Forced check: repro `autpairguard-force` (`Fixes.AutGuardCheck("pair")` and `"pairhh"`): an NPC, then a household Sim, scores a
pair of our own throwing definition twice. Off: the exception leaves the search. On: it is caught, the second call is skipped,
and another Sim still keeps the pair.

Not built, and why: per-pair reorders inside `CheckAvailability` (the expensive parts, `IsAllowedInRoom` and the venue
tuning, are already memoized by `autroommemo` / `venuememo`; the rest are a few field reads), caching the meta object list
(docs/97 R2: < 1 ms/s). The probe's cost table (§4) decides whether another exact cut is worth it.

## 4. Proof status

`autpairguard-force` passed in game on 2026-12-26 (Sunset Valley, rewind between tests): off `verdict: BROKEN`, on `verdict: FIXED`,
for the NPC and for the household Sim, no errors. No throwing pair was seen in the 1,195 runs of docs/970, so the switches stay off:
they are for games with a broken interaction mod.

`autprof` has not been run in game.
