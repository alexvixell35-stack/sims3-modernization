# 1040 Moodlet grid stuck on v0.3.5: buffgridtick stale rebuild (2026-12-19)

Import of public PR #1178 (alexvixell35-stack, fix/buffgrid-stale-1218) onto release/0.3.6. Built, NOT RUN in game (contributor says the same).

## What
- Player report on v0.3.5: moodlet tooltip with only "+Mood: 10" and time left "-", a Sim reset refreshes it. Reading of EA code (contributor, decompiled, not repeated here): the cell shows a `BuffInstance` the selected Sim no longer has; the panel was not rebuilt after the buff changed.
- `buffgridtick` (BuffGridTick.cs, counters 9283-9285): `ChangedHook` folds a change onto the queued task only if that task was queued under `kBgtStaleUs` (250 ms, real time, `SrcNowUs`). An older live task is dropped, the grid is rebuilt at once, `kBgtFailed` counts it, `sBgtLastError` names the reason. `Run` reads the model as `IHudModel` (the path `SimInfo.OnBuffsChanged` uses).
- `kBuffGridTick` and `kBuffGridReuse` defaulted OFF in the first PR 1178 import; the ON flip below is in rc4 (both ON, as the game-tested package buffgridon-1219e had them; Rodney: Tick ON after the forced test PASS). `kBuffGridInPlace` stays ON. UI only: no save, teleport or fake, so no household exemption applies.

## Pre-mortem
- The stale-task bound may not be the player's trigger (no repro exists). Then the panel still sticks with the switch ON; shipping with both OFF removes the exposure, at the cost of the 4-7 ms per buff change that the UI A/B runs (#1078, #1079) measured.
- A 250 ms bound under a long frame drops a live task and rebuilds twice; harmless, only a counter.
- An old package with the XML default True keeps the switch on: the game reads the package tuning over the code default, so the XML edit in build-fixes.ts is the one that counts.

## Static review
- `Run` returns on `sInfo == null`, so a task dropped by `ChangedHook` does nothing when it runs later. `sRunning` still passes the inner call through.
- `SrcNowUs` wraps after about 71 min; `unchecked(now - queued) < 250000` is wrap-safe for the 250 ms window.
- No new counter slot, no new switch name; `buffgridtick` and `buffgridreuse` stay in proven-fixes.txt, listed as excluded (UI perf, not an EA gameplay fix).

## ON flip (taken in the final rc4 on Rodney's word, game test bgf-forced PASS 12-19)
`kBuffGridTick` and `kBuffGridReuse` default true (Instantiator.cs, tuning XML in build-fixes.ts), `buffgridtick`/`buffgridreuse` active lines in proven-fixes.txt. Read-back: the repro `ui-buffgridtick-othersim` demands `switch True, ready True` in `BuffGridTickCheck grid`. Take only with a PASS of queue buffgrid-on-1219-steam; a real FAIL keeps both OFF and the follow-up fix below goes first.

## Review 2026-12-19 (REA, inferred)
- ChangedOrig now runs on the real hooked SimDisplay (sSelf = this): the original reads this.mHudModel; a fresh dummy object had no such field. A rebuild before the first event is skipped. A SimDisplay of an earlier world kept in sSelf is unverified (EA dispose not read).
- The reports' "never changes" is not fully explained by one lost rebuild: it heals at the next clean change. A queued task that never runs, or a task id reused after a reload, would also fit (inferred). The 250 ms watchdog (TaskAlive is false for a reused or dead id; age check for a live task that never runs) is meant to cover both; the lost-rebuild arm tests only the held task.
- Open: UpdateSimInfo returns silently without a selected Sim and Update counts it as success; the panel check does not compare with the Sim's BuffManager yet.
- ChangedHook now catches our own exceptions (ResetException goes on): it counts kBgtFailed and runs the game original once; a throw from the original itself (sOrigCalled) is rethrown, never run twice. RebuildNow only calls the original on sSelf when it is still SimDisplay.sInstance (EA's Dispose nulls mHudModel).
- No permanently stuck flag was found in v0.3.5 or the new code; a live task that never runs is the only lasting block. Static evidence plus offline tests prove the Sim A/B loss and its fix, not that this caused the player reports.

## Forced rerun 2026-12-19 (bugfix/buffgrid-forced-1219, test-only; shipping behaviour unchanged)
- Why: the first bp-bgt-other run was HOLLOW at its first old-rule arm. Likely (not proven) B already had the moodlet, so re-adding it raised no change event; the job stopped there and rule 0 never ran.
- Repro now: prep/ab/ba/cleanup toggle both Sims (each a sure change); trace logs "event selected" / "event other" per Sim event (`ClearLog` at each ab/ba, so the log holds that step only); the grid line ends "BuffManager True|False" = panel cells vs the selected Sim BuffManager by buff guid (read in the rule 0 arms too: regex ends `BuffManager True`).
- Four windows in one load (queue buffgrid-forced-1219-steam, `reuseSession.onFail: restart`: a failed window reloads and the next one still runs): ui-buffgridtick-othersim (rule 0: A then B, B then A, lost rebuild/watchdog) FIRST, then -v035, -pr1178, -lost-v035.
- Arm ends: rule 0 arms: log must show both events (else HOLLOW: other Sim event never arrived), then panel == SimInfo, cells ok, BuffManager True, else FAIL. Old-rule arms: log both events (else HOLLOW), then "matches False" = the bug reproduced = PASS of the repro; "matches True" = HOLLOW (SimInfo refreshed lazily or no shared frame). Lost arm: rule 0 True (watchdog); rule 2 False else HOLLOW.
- Pre-mortem: (1) B's event reaches the hook in another frame than A's (async raise): old arm HOLLOW, no verdict on the bug. (2) The 80/120-char window in the log regex misses events when natural buff events interleave: HOLLOW false alarm, rerun. (3) Household has one Sim: "no second Sim" text, arm FAILs on the first mustMatch. (4) ClearLog runs on the game thread from reflect_call while hooks append: test-only, a lost line only causes HOLLOW. (5) A pass proves the A/B loss and rule 0 fix, NOT that this caused the player report ("never changes"; the nameless tooltip fits a stale grid or a grid of another Sim, see handoff).
- Static review (diff vs this doc): the only shipped-code edit is the `if (Trace)` line in `BuffGridTickCore.Changed` (Trace false in play: no behaviour change) and the test-only `ClearLog`; `BgtToggle`, modes and BuffManager compare are reached only through reflect_call. Household/selected-Sim exemption: the toggles add/remove Inspired on the selected Sim and one household Sim in the harness test save only (test tooling, no teleport/fake/save-format path).

## Rounds rule 2026-12-20 (bugfix/buffgrid-rounds-1220; option for v0.3.6, built, NOT RUN)
- Why: the rc4b EA smoke saw one watchdog run with `failed 1` on a clean load (f9dbb491f only widened the smoke rule). Root cause [inferred, docs/51 §872]: rule 0's 250 ms real-time bound trips when a long frame or load stall delays a live `Run`, not only when it is held.
- Rule 0 now bounds lateness by watchdog steps (`StaleSteps = 3`, `BuffGridTickCore.cs`): `WatchSteps` resets when a rebuild is queued, `WatchStep(gen)` trips on the 3rd step, `Changed` folds onto the queued task while `WatchSteps < StaleSteps`. Rule 1 keeps the 250 ms check, rule 2 unchanged. Switch names and defaults unchanged (`kBuffGridTick`, `kBuffGridReuse` ON as in rc4).
- `Gen`: each watchdog watches only its own rebuild (`QueueWatch` captures `c.Gen` into `Watch(gen)`), so an old watchdog still looping when a newer rebuild is queued stops without counting (else two steps per round, trip after ~1.5 rounds).
- Texts: "queued rebuild did not run in 3 task rounds; run by the watchdog" / "queued rebuild did not run in 3 task rounds; rebuilt at once".
- Offline: `node tools/selftest/buffgridtick/run.ts` 68 checks 0 FAIL (case a, late Run after 2 rounds + 12 s real time folds with failed 0, fails on the old code); mutants on BuffGridTickCore.cs 8 killed 0 survived.
- Build `ts3fixes.package.buffgrid-rounds-1220-ea169-late` sha256 4bf2a81c13d8 (the queued one; same code as `-ea169` 449741d0 plus the test-only `BuffGridTickCheck late` mode: change Inspired, busy-wait 400 ms in the same frame, change again, report `failed +N`; rounds rule +0, old 250 ms rule +1). Refs: assemblies-ea169, refs-resolve-check 0 against it. Queue `v036-ea-buffgrid-rounds-1220`: job 1 the v036 smoke (`failed 0` again), job 2 repro `ui-buffgridtick-late` (3x late, each `failed +0`, then grid matches, failed 0, BuffManager True). UI only: no household exemption applies.
- Pre-mortem: (1) a task map so large one rotation exceeds the walk budget across 3 steps: a live Run still counts as failed, harmless (one rebuild, a counter). (2) A held Run now waits 3 rounds instead of 250 ms before the watchdog rebuilds: at 30+ rounds/s under 0.1 s.
