# 938. Autonomy: the manager task dies on one exception, one throwing pair empties a search; cost probe

2026-12-04. Static (decompiled 1.67 scripts, grep-pointed reads only), the existing run data (1,179 phase logs, ~98k
stall-watch script stacks, the docs/970 script-error buckets over 1,195 runs) and one in-game A/B (§4). Switches in
`mods/ts3fixes/src/AutGuard.cs` (+ `AutGuardCore.cs`, self-check `tools/selftest/autguard`), counters 6060-6099, all default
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

## 2. Two EA bugs in the search's error handling [verified]

1. **The manager task ends on the first non-reset exception.** `AutonomyManager.Simulate` is one threaded script task:
   `while (true) { one queued Autonomy -> TryFindBestAction(); one reaction; Sleep(0) }`. Its only `try` catches
   `ResetException` and sits outside the loop. `ScriptProxy.Simulate` hands any other exception to
   `ScriptErrorWindow.DisplayScriptError`, which returns `false` in the shipped game, so the proxy resets and rethrows: the
   task is over. `AutonomyManager.Add` keeps queueing into two linked lists nobody drains; every Sim left in them keeps
   `InAutonomyManagerQueue = true`. [inferred: the native side does not restart the task; the "my Sims stopped doing
   anything on their own until I reloaded" reports fit.]
2. **One throwing pair ends the whole search outside the local commodity maps.** Only
   `Autonomy.ScoreInteractionsForCommodity` catches a pair's exception (it then removes the pair from that map). The meta
   phase (`ScoreInteractionsForMetaObject`, the GoHome / StayHome / GoOutToYard trio), situation pairs, solo pairs, the pick
   (`AssignProbabilitiesAndChooseInteraction` -> `CreateInstance`) and the push have no handler, so the exception leaves
   `RunAutonomy` with the local candidates already scored: the Sim picks nothing, `ClearScoring` never runs (its candidate
   list keeps every scored pair and target until its next search), the search type stays `Autonomy`, and (1) ends the task.
   A pair that throws every time does so on every search.

## 3. Switches

| Switch | Scope | What it does |
|---|---|---|
| `autmgrguard` | every Sim; acts only on an exception | `Autonomy.TryFindBestAction` (only caller: the manager loop) catches a non-reset exception, logs it once (40 lines a session), runs EA's `ClearScoring` and `ClearSearchType(Autonomy)`, returns as a search that found nothing. `ResetException` is never caught. |
| `autpairguard` | NPCs (`IsPlayerSim` false) | In the shared pair hook (`ArmPairHook`, `CalculateScoreAndAddToCandidates`): a pair's exception is caught; (actor, pair) goes into a throw memo (by reference, cap 2048; when full, entries whose actor or target is gone are pruned first); later calls by that actor return at once. Every other Sim keeps scoring the pair and the lot's map keeps it: EA's local catch, which removes the pair from the lot's map for every Sim after one Sim's test threw (often actor-specific state), no longer runs for guarded actors. Entries with a destroyed target are dropped; wiped at world quit. Out of scope the exception goes on to EA's handling unchanged (whole-lot removal in the local loop, an aborted search elsewhere). |
| `autpairguardhh` | household and selected Sims too | the same; their candidate set differs from EA's only by pairs that would have thrown |
| `autprof` | read only | per manager search: sim-thread us and pairs offered by class (player / NPC), searches that yielded counted apart; every 4th pair timed per definition type; EA's caught local throws (`RemoveInteractionForObject` inside a manager search); the pick per search by definition type and class. `Fixes.AutProfReport("dump" / "reset")`. |

Forced check: repro `autguard-check` (`Fixes.AutGuardCheck("run")`): an NPC scores a pair of our own throwing definition,
scores it again (skipped), a second NPC is checked not to be memoized for it (kept), then the search hook runs with one injected throw. Off: `verdict: BROKEN`; on: `verdict: FIXED`.

Not built, and why: per-pair reorders inside `CheckAvailability` (the expensive parts, `IsAllowedInRoom` and the venue
tuning, are already memoized by `autroommemo` / `venuememo`; the rest are a few field reads), caching the meta object list
(docs/97 R2: < 1 ms/s). The probe's cost table (§4) decides whether another exact cut is worth it.

## 4. Proof status

Built from code + log evidence, **not yet run in game**. Done: Roslyn build of ts3fixes, offline self-check
`tools/selftest/autguard` PASS, fix-repro-check / swap-stack-audit / proven-fixes / interaction-sweep-report self-checks and
pr-preflight clean. Queued, not run: spool job `s1630-autguard` (Sunset Valley, `autprof` on in both arms, arms off/on ABBA,
5 min each, `AutProfReport` dump per firing, then `autguard-check`). What it must show: `autguard-check` BROKEN off / FIXED
on; ms per search and pairs per search within noise between arms; household pick histograms the same (TVD near 0, no
chi-square difference); EA local catches (6065) and the cost table per definition type for the next cut.

Forced repros (2026-12-21): `autmgrguard-force`, `autpairguard-force` (NPC and household Sim, covers `autpairguardhh`),
`taskloopguard-force` (a throwing item on EA's own FinalizerTask loop; the off arm ends the task, a restore step puts a new one on
the old queue) and `taskloopsim-force` (a second SimUpdate for an NPC with one injected throw). Queue
`tools/harness/queues/force-pr905-1221.json`, one job each: off arm `verdict: BROKEN` with a would counter, on arm `verdict: FIXED`.
Counters: would 26050-26052 / 26054-26055, household caught 26053, fixed 6060 / 6061 / 6093-6097, errors 6066; each check's
`result` writes `<switch> result (switch on|off): ...` to the log. Built from code, not yet run in game.

## 5. Siblings

Rule `task-loop-reset-only` (`tools/static/ea-loop-logic.semgrep.yml`): a `try { ... while (true) ... } catch (ResetException)`
with no other handler. Run on the local decompile (`semgrep --no-git-ignore`, 9,696 files): 16 hits; on `mods/`: 0 (our own
loops are fine). None of these has a ScriptError in the 1,195 runs (docs/970). The service ones are guarded in §6:

| Hit | Serves | Impact if one item throws [inferred] |
|---|---|---|
| `AutonomyManager.Simulate` | every Sim's autonomy | guarded by `autmgrguard` |
| `RoleManagerTask.Simulate` | every role (bartenders, bouncers, servers, vendors) | roles stop being filled for the session; `taskloopguard` |
| `TrafficManager.UpdateTrafficTask.Simulate` | ambient cars and food trucks | traffic stops; `taskloopguard` |
| `IceCreamTruckManager` task | ice-cream truck | truck stops; `taskloopguard` |
| `SimUpdate.Simulate` | one Sim's update | that Sim's update stops; `taskloopsim` |
| `ReferenceWatchdog`, `FinalizerTask` (SimIFace) | object clean-up | the rest of that disposal batch leaks; the watchdog is idle in release builds; `taskloopguard` |
| `Gameflow`, `Camera`, `BirdCage`, `MarineLifeBase`, `MinorPet`, UI `FeedbackBalloonManager`, `MapTagController` (2), `TooltipManager` | one object or the UI | local; low |

Bug shape 2 (a per-item loop without a handler where a sibling loop has one) was checked only for the autonomy scorers
(§2.2); the pair hook covers all six unguarded callers.

## 6. Task-loop guards (`taskloopguard`, `taskloopsim`; TaskLoopGuard.cs, counters 6093-6099)

Each guarded loop has no code before its `while (true)` [verified], so running `Simulate` again is simply the loop's next
pass. The hook runs the game's `Simulate`. On a non-reset exception it logs a `taskloopguard:` line, sleeps 1, 2, 4 ... 60
sim-minutes and runs it again. After 10 caught exceptions on one task (`AutGuardCore.TaskLoopSleepMinutes`) it gives up and
rethrows, which is EA's end of the task, so a loop that throws on every pass costs at most 10 restarts. `ResetException` is
never caught. Off: EA's path.

| Switch | Loops |
|---|---|
| `taskloopguard` | `RoleManagerTask`, `TrafficManager.UpdateTrafficTask`, `IceCreamTruckManager.UpdateIceCreamTruckTask`, `FinalizerTask`, `ReferenceWatchdog`, UI `FeedbackBalloonManager`, `MapTagController`, `TooltipManager` |
| `taskloopsim` | each Sim's `SimUpdate`; it gives up at once when the Sim is destroyed |

Limits:
- A task restored from a save resumes in EA's original code (the load remap, docs/242), so the guard covers it only once it
  runs fresh. [inferred] `RoleManagerTask` and `SimUpdate` are persistable, so in a loaded save they are covered only after
  a restart. Traffic and ice-cream tasks are `Persistable(false)`; the SimIFace and UI tasks start with the session.
- A restart re-runs the loop from the top. Items after a poisoned one get their turn again, but a poisoned item that throws
  on every pass still blocks the items behind it, until the guard gives up.

Left out: `MapTagController+MapTagVisibilityUpdate` (private nested type; its loop also ends on its own), `Gameflow` (the
game-state machine; too risky to re-enter), `Camera`, and the per-object loops of `BirdCage`, `MarineLifeBase` and `MinorPet`
(local, and ScriptProxy resets the object).

Proof: built and offline self-check only (restart policy in `tools/selftest/autguard`), **not yet run in game**.
